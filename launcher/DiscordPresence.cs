using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MinecraftClient;

internal sealed class DiscordPresence : IDisposable
{
    private const string ApplicationId = "1583146602976251986";
    private const string LogoUrl = "https://cdn.discordapp.com/app-assets/1583146602976251986/1583159666274205726.png";
    private static readonly JsonSerializerOptions ActivityJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly object _lock = new();
    private readonly Action<string> _report;
    private readonly string _pipePrefix;
    private readonly long _launcherStarted = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private PresenceActivity _activity;
    private int _disposed;

    public DiscordPresence(Action<string> report, string pipePrefix = "discord-ipc-")
    {
        _report = report;
        _pipePrefix = pipePrefix;
        _activity = new PresenceActivity("🦅 Im PolskaLauncher", "Bereit für dein Abenteuer", _launcherStarted);
        _ = RunAsync(_stop.Token);
    }

    public void SetGame(string? version, long? started = null, string? server = null)
    {
        lock (_lock)
        {
            _activity = version is null
                ? new PresenceActivity("🦅 Im PolskaLauncher", "Bereit für dein Abenteuer", _launcherStarted)
                : new PresenceActivity("⛏️ Spielt Minecraft",
                    server is null ? $"Version {version}" : $"Version {version} · {server}",
                    started ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (_changed.CurrentCount == 0)
            {
                _changed.Release();
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            _stop.Cancel();
    }

    private async Task RunAsync(CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                try
                {
                    using var pipe = await ConnectAsync(cancellation).ConfigureAwait(false);
                    await RunConnectionAsync(pipe, cancellation).ConfigureAwait(false);
                }
                catch (InvalidDataException exception)
                {
                    Trace.TraceWarning($"Discord Rich Presence: {exception.Message}");
                    _report("Discord hat die Aktivität abgelehnt. Erneuter Versuch …");
                }
                catch (TimeoutException exception)
                {
                    Trace.TraceWarning($"Discord Rich Presence: {exception.Message}");
                    _report("Discord antwortet nicht. Bitte Discord neu starten.");
                }
                catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"Discord Rich Presence: {exception.Message}");
                    _report("Discord nicht verbunden. Erneuter Verbindungsversuch …");
                }
                await Task.Delay(TimeSpan.FromSeconds(5), cancellation).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            _changed.Dispose();
            _stop.Dispose();
        }
    }

    private async Task<NamedPipeClientStream> ConnectAsync(CancellationToken cancellation)
    {
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", _pipePrefix + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(200, cancellation).ConfigureAwait(false);
                return pipe;
            }
            catch (TimeoutException)
            {
                pipe.Dispose();
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }
        throw new IOException("Discord IPC ist nicht erreichbar.");
    }

    private async Task RunConnectionAsync(NamedPipeClientStream pipe, CancellationToken cancellation)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var writeLock = new SemaphoreSlim(1, 1);
        await WriteAsync(pipe, writeLock, 0, JsonSerializer.SerializeToUtf8Bytes(new { v = 1, client_id = ApplicationId }), session.Token).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        (int op, byte[] payload) ready;
        try
        {
            ready = await ReadAsync(pipe, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new TimeoutException("Discord hat den Verbindungsaufbau nicht bestätigt.");
        }
        using (var json = JsonDocument.Parse(ready.payload))
        {
            if (ready.op != 1 || !json.RootElement.TryGetProperty("evt", out var evt) || evt.GetString() != "READY")
                throw new InvalidDataException("Discord hat die Verbindung nicht bestätigt.");
        }

        Task reader = ReadMessagesAsync(pipe, writeLock, session.Token);
        Task writer = WritePresenceAsync(pipe, writeLock, session.Token);
        Task finished = await Task.WhenAny(reader, writer).ConfigureAwait(false);
        session.Cancel();
        try
        {
            await finished.ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await (finished == reader ? writer : reader).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (session.IsCancellationRequested)
            {
            }
            if (cancellation.IsCancellationRequested && pipe.IsConnected)
            {
                using var clearTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                try
                {
                    var clear = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        cmd = "SET_ACTIVITY",
                        args = new { pid = Environment.ProcessId, activity = (object?)null },
                        nonce = Guid.NewGuid().ToString("N")
                    });
                    await WriteAsync(pipe, writeLock, 1, clear, clearTimeout.Token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or OperationCanceledException)
                {
                    Trace.TraceWarning($"Discord-Aktivität konnte nicht explizit entfernt werden: {exception.Message}");
                }
            }
        }
    }

    private async Task ReadMessagesAsync(Stream pipe, SemaphoreSlim writeLock, CancellationToken cancellation)
    {
        while (true)
        {
            var (opcode, payload) = await ReadAsync(pipe, cancellation).ConfigureAwait(false);
            if (opcode == 3)
            {
                await WriteAsync(pipe, writeLock, 4, payload, cancellation).ConfigureAwait(false);
            }
            else if (opcode == 2)
            {
                throw new IOException("Discord hat die Verbindung geschlossen.");
            }
            else if (opcode == 1)
            {
                using var json = JsonDocument.Parse(payload);
                var root = json.RootElement;
                if (root.TryGetProperty("evt", out var evt) && evt.ValueKind == JsonValueKind.String && evt.GetString() == "ERROR")
                {
                    string code = root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                        data.TryGetProperty("code", out var errorCode) ? errorCode.ToString() : "unbekannt";
                    throw new InvalidDataException($"Discord hat die Aktivität abgelehnt (Code {code}).");
                }
                if (root.TryGetProperty("cmd", out var command) && command.GetString() == "SET_ACTIVITY")
                    _report("Discord-Aktivität verbunden.");
            }
        }
    }

    private async Task WritePresenceAsync(Stream pipe, SemaphoreSlim writeLock, CancellationToken cancellation)
    {
        while (true)
        {
            PresenceActivity activity;
            lock (_lock) activity = _activity;
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                cmd = "SET_ACTIVITY",
                args = new
                {
                    pid = Environment.ProcessId,
                    activity = new
                    {
                        details = activity.Details,
                        state = activity.State,
                        timestamps = new { start = activity.Started },
                        assets = new { large_image = LogoUrl, large_text = "PolskaLauncher" }
                    }
                },
                nonce = Guid.NewGuid().ToString("N")
            }, ActivityJsonOptions);
            await WriteAsync(pipe, writeLock, 1, payload, cancellation).ConfigureAwait(false);
            await _changed.WaitAsync(cancellation).ConfigureAwait(false);
        }
    }

    private static async Task WriteAsync(Stream stream, SemaphoreSlim writeLock, int opcode, byte[] payload, CancellationToken cancellation)
    {
        byte[] frame = new byte[8 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4, 4), payload.Length);
        payload.CopyTo(frame, 8);
        await writeLock.WaitAsync(cancellation).ConfigureAwait(false);
        try { await stream.WriteAsync(frame, cancellation).ConfigureAwait(false); }
        finally { writeLock.Release(); }
    }

    private static async Task<(int Opcode, byte[] Payload)> ReadAsync(Stream stream, CancellationToken cancellation)
    {
        byte[] header = new byte[8];
        await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
        int opcode = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(0, 4));
        int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4, 4));
        if (length < 0 || length > 1024 * 1024)
            throw new InvalidDataException("Ungültige Discord-Nachrichtengröße.");
        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellation).ConfigureAwait(false);
        return (opcode, payload);
    }

    private sealed record PresenceActivity(string Details, string? State, long Started);
}

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MinecraftClient;

internal sealed class BadgeBridge : IDisposable
{
    private static readonly Regex Uuid = new("^[a-f0-9]{32}$", RegexOptions.CultureInvariant);
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly BadgeService _service;
    private readonly Action<string> _reportError;
    private readonly Func<string?> _getServer;
    private readonly Task _worker;
    private int _disposed;
    private int _failureReported;

    internal BadgeBridge(BadgeService service, Action<string> reportError, Func<string?> getServer)
    {
        _service = service;
        _reportError = reportError;
        _getServer = getServer;
        _listener.Start();
        _worker = Task.WhenAll(ListenAsync(_stop.Token), KeepAliveAsync(_stop.Token));
    }

    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    internal string Secret => Convert.ToHexString(_secret);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener.Stop();
        _ = _worker.ContinueWith(task =>
        {
            if (task.IsFaulted) Trace.TraceError("Badge-Verbindung beendet: {0}", task.Exception);
            _stop.Dispose();
        }, TaskScheduler.Default);
    }

    private async Task KeepAliveAsync(CancellationToken cancellation)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(45), cancellation).ConfigureAwait(false);
                try
                {
                    await _service.HeartbeatAsync(cancellation, _getServer()).ConfigureAwait(false);
                    Interlocked.Exchange(ref _failureReported, 0);
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or TaskCanceledException && !cancellation.IsCancellationRequested)
                {
                    ReportFailure(exception);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }

    private async Task ListenAsync(CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(cancellation).ConfigureAwait(false);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    using var stream = client.GetStream();
                    string? challengeText = await ReadLineAsync(stream, 64, timeout.Token).ConfigureAwait(false);
                    if (challengeText is null || challengeText.Length != 64) continue;
                    byte[] challenge = Convert.FromHexString(challengeText);
                    await WriteLineAsync(stream, Convert.ToHexString(Proof(challenge, "server")), timeout.Token).ConfigureAwait(false);
                    string? clientProof = await ReadLineAsync(stream, 64, timeout.Token).ConfigureAwait(false);
                    if (clientProof is null || clientProof.Length != 64 ||
                        !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(clientProof), Proof(challenge, "client")))
                        continue;
                    string? input = await ReadLineAsync(stream, 2111, timeout.Token).ConfigureAwait(false);
                    if (input is null) continue;
                    string[] players = input.Split(',');
                    if (players.Length is < 1 or > 64 || players.Any(player => !Uuid.IsMatch(player)))
                        throw new InvalidDataException("Ungültige Spielerliste von der Badge-Mod.");
                    try
                    {
                        var registered = await _service.GetBadgesAsync(players, timeout.Token).ConfigureAwait(false);
                        Interlocked.Exchange(ref _failureReported, 0);
                        await WriteLineAsync(stream, string.Join(",", players.Select(id =>
                                registered.TryGetValue(id, out int flags) ? flags.ToString(System.Globalization.CultureInfo.InvariantCulture) : "0")),
                            timeout.Token).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or TaskCanceledException && !cancellation.IsCancellationRequested)
                    {
                        ReportFailure(exception);
                        await WriteLineAsync(stream, "E", timeout.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is IOException or SocketException or FormatException or OperationCanceledException && !cancellation.IsCancellationRequested)
                {
                    Trace.TraceWarning("Badge-Verbindung: {0}", exception.Message);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (SocketException) when (cancellation.IsCancellationRequested) { }
    }

    private void ReportFailure(Exception exception)
    {
        Trace.TraceWarning("Badge-Dienst: {0}", exception.Message);
        if (Interlocked.Exchange(ref _failureReported, 1) == 0)
            _reportError("Badge-Dienst nicht erreichbar oder Sitzung abgelaufen. Starte Minecraft erneut, um die Badges wieder zu verbinden.");
    }

    private byte[] Proof(byte[] challenge, string role)
    {
        byte[] prefix = Encoding.ASCII.GetBytes(role);
        byte[] input = new byte[prefix.Length + challenge.Length];
        prefix.CopyTo(input, 0);
        challenge.CopyTo(input, prefix.Length);
        return HMACSHA256.HashData(_secret, input);
    }

    private static async Task<string?> ReadLineAsync(NetworkStream stream, int maximumLength, CancellationToken cancellation)
    {
        byte[] buffer = new byte[maximumLength + 1];
        int length = 0;
        while (true)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(length, 1), cancellation).ConfigureAwait(false);
            if (count == 0) return null;
            if (buffer[length] == '\n') return Encoding.ASCII.GetString(buffer, 0, length);
            if (++length > maximumLength) throw new InvalidDataException("Badge-Nachricht ist zu lang.");
        }
    }

    private static async Task WriteLineAsync(NetworkStream stream, string line, CancellationToken cancellation) =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(line + "\n"), cancellation).ConfigureAwait(false);
}

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace MinecraftClient;

internal sealed class ServerPresenceBridge : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Action<string?> _update;
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly Task _worker;
    private int _disposed;

    public ServerPresenceBridge(Action<string?> update)
    {
        _update = update;
        _listener.Start();
        _worker = ListenAsync(_stop.Token);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string Secret => Convert.ToHexString(_secret);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener.Stop();
        _ = _worker.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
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
                    using var stream = client.GetStream();
                    using var authTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    authTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                    string? challengeText = await ReadLineAsync(stream, 64, authTimeout.Token).ConfigureAwait(false);
                    if (challengeText is null || challengeText.Length != 64) continue;
                    byte[] challenge = Convert.FromHexString(challengeText);
                    byte[] serverProof = CreateProof(challenge, "server");
                    byte[] response = Encoding.ASCII.GetBytes(Convert.ToHexString(serverProof) + "\n");
                    await stream.WriteAsync(response, authTimeout.Token).ConfigureAwait(false);
                    string? clientProof = await ReadLineAsync(stream, 64, authTimeout.Token).ConfigureAwait(false);
                    if (clientProof is null || clientProof.Length != 64 ||
                        !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(clientProof), CreateProof(challenge, "client")))
                        continue;

                    while (true)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                        timeout.CancelAfter(TimeSpan.FromSeconds(10));
                        string? line = await ReadLineAsync(stream, 1024, timeout.Token).ConfigureAwait(false);
                        if (line is null) break;
                        byte[] bytes = Convert.FromBase64String(line);
                        string server = new UTF8Encoding(false, true).GetString(bytes);
                        _update(string.IsNullOrWhiteSpace(server) ? null : server);
                    }
                }
                catch (Exception exception) when (exception is IOException or SocketException or FormatException or DecoderFallbackException)
                {
                    Trace.TraceWarning($"Serverstatus-Verbindung: {exception.Message}");
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    Trace.TraceWarning("Serverstatus-Verbindung antwortet nicht.");
                }
                finally
                {
                    _update(null);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (SocketException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (SocketException exception) when (!cancellation.IsCancellationRequested)
        {
            Trace.TraceError($"Serverstatus-Empfang beendet: {exception.Message}");
            _update(null);
        }
    }

    private byte[] CreateProof(byte[] challenge, string role)
    {
        byte[] prefix = Encoding.ASCII.GetBytes(role);
        byte[] input = new byte[prefix.Length + challenge.Length];
        prefix.CopyTo(input, 0);
        challenge.CopyTo(input, prefix.Length);
        return HMACSHA256.HashData(_secret, input);
    }

    private static async Task<string?> ReadLineAsync(Stream stream, int maximumLength, CancellationToken cancellation)
    {
        var buffer = new byte[maximumLength + 1];
        int length = 0;
        while (true)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(length, 1), cancellation).ConfigureAwait(false);
            if (count == 0) return null;
            if (buffer[length] == '\n') return Encoding.ASCII.GetString(buffer, 0, length);
            if (++length > maximumLength) throw new InvalidDataException("Serverstatus-Nachricht ist zu lang.");
        }
    }
}

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CmlLib.Core.Auth;

namespace MinecraftClient;

internal sealed class BadgeService
{
    private static readonly Uri ServiceBase = new("https://polska-badge-server.onrender.com/");
    private static readonly Uri JoinUri = new("https://sessionserver.mojang.com/session/minecraft/join");
    private static readonly HttpClient SharedClient = new() { Timeout = TimeSpan.FromSeconds(90) };
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex Hex32 = new("^[a-f0-9]{32}$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex40 = new("^[a-f0-9]{40}$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new("^[a-f0-9]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex BadgeCode = new("^[a-zA-Z0-9_-]{32,128}$", RegexOptions.CultureInvariant);
    private readonly HttpClient _client;
    private readonly string _uuid;
    private readonly string _token;

    private BadgeService(HttpClient client, string uuid, string token)
    {
        _client = client;
        _uuid = uuid;
        _token = token;
    }

    internal static async Task<BadgeService> RegisterAsync(
        MSession session, CancellationToken cancellation, HttpClient? client = null)
    {
        client ??= SharedClient;
        string uuid = (session.UUID ?? "").Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        if (!Hex32.IsMatch(uuid) || string.IsNullOrWhiteSpace(session.Username) ||
            string.IsNullOrWhiteSpace(session.AccessToken))
            throw new InvalidDataException("Die Minecraft-Anmeldung enthält keine gültige UUID oder kein Zugriffstoken.");

        using var warmup = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        warmup.CancelAfter(TimeSpan.FromSeconds(90));
        var challenge = await PostAsync<Challenge>(client, new Uri(ServiceBase, "challenge"),
            new { username = session.Username }, warmup.Token);
        if (!Hex64.IsMatch(challenge.Ticket ?? "") || !Hex40.IsMatch(challenge.ServerId ?? ""))
            throw new InvalidDataException("Der Badge-Dienst hat eine ungültige Kontoanfrage gesendet.");

        using var authentication = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        authentication.CancelAfter(TimeSpan.FromSeconds(30));
        using (var response = await client.PostAsJsonAsync(JoinUri, new
        {
            accessToken = session.AccessToken,
            selectedProfile = uuid,
            serverId = challenge.ServerId
        }, JsonOptions, authentication.Token))
            response.EnsureSuccessStatusCode();

        var verified = await PostAsync<Verified>(client, new Uri(ServiceBase, "verify"),
            new { ticket = challenge.Ticket }, authentication.Token);
        if (!string.Equals(verified.Uuid, uuid, StringComparison.Ordinal) || !Hex64.IsMatch(verified.Token ?? ""))
            throw new InvalidDataException("Der Badge-Dienst hat die Minecraft-Anmeldung nicht korrekt bestätigt.");
        var service = new BadgeService(client, uuid, verified.Token!);
        var registered = await service.GetBadgesAsync([uuid], authentication.Token);
        if (!registered.ContainsKey(uuid))
            throw new InvalidDataException("Der Badge-Dienst hat die Registrierung nicht gespeichert. Ist er aktuell veröffentlicht?");
        return service;
    }

    internal async Task<IReadOnlyDictionary<string, int>> GetBadgesAsync(string[] players, CancellationToken cancellation)
    {
        if (players.Length is < 1 or > 64 || players.Any(player => !Hex32.IsMatch(player)))
            throw new InvalidDataException("Ungültige Spielerliste für die Badge-Abfrage.");
        var status = await PostAsync<Status>(_client, new Uri(ServiceBase, "status"),
            new { uuid = _uuid, token = _token, players }, cancellation);
        if (status.Registered is null ||
            status.Registered.Any(id => string.IsNullOrEmpty(id) || !Hex32.IsMatch(id) ||
                                        !players.Contains(id, StringComparer.Ordinal)))
            throw new InvalidDataException("Der Badge-Dienst hat eine ungültige Antwort geliefert. Ist er aktuell veröffentlicht?");
        var result = status.Registered.Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, _ => 1, StringComparer.Ordinal);
        if (status.Special is not null)
        {
            foreach (var (id, badge) in status.Special)
            {
                if (!result.ContainsKey(id) || badge is null)
                    throw new InvalidDataException("Der Badge-Dienst hat ungültige Spezial-Badges geliefert.");
                result[id] = badge.Admin ? 4 : badge.Unc ? 2 : 1;
            }
        }
        return result;
    }

    internal async Task<string> RedeemAsync(string code, CancellationToken cancellation)
    {
        if (!BadgeCode.IsMatch(code))
            throw new InvalidDataException("Der Code muss 32 bis 128 Buchstaben, Ziffern, Bindestriche oder Unterstriche enthalten.");
        using var response = await _client.PostAsJsonAsync(new Uri(ServiceBase, "redeem"),
            new { uuid = _uuid, token = _token, code }, JsonOptions, cancellation);
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            throw new InvalidDataException("Der Badge-Code ist ungültig.");
        if ((int)response.StatusCode == 429)
            throw new InvalidDataException("Zu viele Versuche. Bitte warte zehn Minuten und versuche es erneut.");
        if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable ||
            response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidDataException("Die Badge-Codes sind auf dem Dienst noch nicht eingerichtet oder veröffentlicht.");
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<Redeemed>(JsonOptions, cancellation);
        return result?.Badge switch
        {
            "unc" => "UNC",
            "admin" => "PolskaAdmin",
            _ => throw new InvalidDataException("Der Badge-Dienst hat eine ungültige Bestätigung geliefert.")
        };
    }

    internal async Task HeartbeatAsync(CancellationToken cancellation, string? server = null)
    {
        using var response = await _client.PostAsJsonAsync(new Uri(ServiceBase, "heartbeat"),
            new { uuid = _uuid, token = _token, server }, JsonOptions, cancellation);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<T> PostAsync<T>(HttpClient client, Uri uri, object body, CancellationToken cancellation)
    {
        using var response = await client.PostAsJsonAsync(uri, body, JsonOptions, cancellation);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellation) ??
               throw new InvalidDataException("Der Badge-Dienst hat eine leere Antwort gesendet.");
    }

    private sealed record Challenge(string? Ticket, string? ServerId);
    private sealed record Verified(string? Uuid, string? Token);
    private sealed record Status(string[]? Registered, Dictionary<string, SpecialBadge?>? Special);
    private sealed record SpecialBadge(bool Unc, bool Admin);
    private sealed record Redeemed(string? Badge);
}

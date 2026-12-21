using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MinecraftClient;

internal static class MinecraftAccountHead
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };
    private static readonly Uri ProfileEndpoint = new("https://api.minecraftservices.com/minecraft/profile");
    private static readonly Uri FriendHeadEndpoint = new("https://mc-heads.net/avatar/");

    internal static Task<Bitmap> LoadAsync(string accessToken, CancellationToken cancellationToken) =>
        LoadAsync(Client, accessToken, cancellationToken);

    internal static Task<Bitmap> LoadFriendAsync(string uuid, CancellationToken cancellationToken) =>
        LoadFriendAsync(Client, uuid, cancellationToken);

    internal static async Task<Bitmap> LoadFriendAsync(
        HttpClient client, string uuid, CancellationToken cancellationToken)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(uuid, @"\A[a-f0-9]{32}\z"))
            throw new InvalidDataException("Die Minecraft-Spieler-UUID ist ungültig.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var response = await client.GetAsync(
            new Uri(FriendHeadEndpoint, $"{uuid}/96"), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        byte[] bytes = await ReadLimitedAsync(response.Content, 512 * 1024, timeout.Token);
        if (bytes.Length < 24 ||
            !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("Der Minecraft-Skin-Avatar ist keine gültige PNG-Datei.");

        using var stream = new MemoryStream(bytes);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        if (image.RawFormat.Guid != ImageFormat.Png.Guid)
            throw new InvalidDataException("Der Minecraft-Skin-Avatar ist keine PNG-Datei.");
        return new Bitmap(image);
    }

    internal static async Task<Bitmap> LoadAsync(HttpClient client, string accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidDataException("Der Minecraft-Zugriffstoken fehlt.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        cancellationToken = timeout.Token;
        using var request = new HttpRequestMessage(HttpMethod.Get, ProfileEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var profileResponse = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        profileResponse.EnsureSuccessStatusCode();
        byte[] profileBytes = await ReadLimitedAsync(profileResponse.Content, 256 * 1024, cancellationToken);
        using var profile = JsonDocument.Parse(profileBytes);
        Uri skinUri = GetActiveSkinUri(profile.RootElement);

        using var skinRequest = new HttpRequestMessage(HttpMethod.Get, skinUri);
        using var skinResponse = await client.SendAsync(skinRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        skinResponse.EnsureSuccessStatusCode();
        byte[] skinBytes = await ReadLimitedAsync(skinResponse.Content, 4 * 1024 * 1024, cancellationToken);
        if (skinBytes.Length < 24 ||
            !skinBytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            !skinBytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(skinBytes.AsSpan(16, 4)) != 64 ||
            BinaryPrimitives.ReadInt32BigEndian(skinBytes.AsSpan(20, 4)) is not (32 or 64))
        {
            throw new InvalidDataException("Der Minecraft-Skin ist keine gültige PNG-Skin-Datei.");
        }
        using var skinStream = new MemoryStream(skinBytes);
        using var skin = Image.FromStream(skinStream, useEmbeddedColorManagement: false, validateImageData: true);
        if (skin.RawFormat.Guid != ImageFormat.Png.Guid)
        {
            throw new InvalidDataException("Der Minecraft-Skin ist keine PNG-Datei.");
        }
        return SkinTexture.CreateHead(skin);
    }

    private static Uri GetActiveSkinUri(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("skins", out var skins) || skins.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Das Minecraft-Profil enthält keine gültige Skin-Liste.");
        }

        foreach (var skin in skins.EnumerateArray())
        {
            if (skin.ValueKind != JsonValueKind.Object ||
                !skin.TryGetProperty("state", out var state) ||
                state.ValueKind != JsonValueKind.String || state.GetString() != "ACTIVE")
            {
                continue;
            }

            if (!skin.TryGetProperty("url", out var url) || url.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                !uri.Host.Equals("textures.minecraft.net", StringComparison.OrdinalIgnoreCase) ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                !uri.AbsolutePath.StartsWith("/texture/", StringComparison.Ordinal) ||
                uri.AbsolutePath.Length <= "/texture/".Length ||
                !uri.AbsolutePath["/texture/".Length..].All(Uri.IsHexDigit))
            {
                throw new InvalidDataException("Die Skin-Adresse des Minecraft-Profils ist ungültig.");
            }

            return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        throw new InvalidDataException("Das Minecraft-Profil enthält keinen aktiven Skin.");
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, int maximumBytes, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maximumBytes)
        {
            throw new InvalidDataException("Die Minecraft-Antwort ist zu groß.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + read > maximumBytes)
            {
                throw new InvalidDataException("Die Minecraft-Antwort ist zu groß.");
            }
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
}

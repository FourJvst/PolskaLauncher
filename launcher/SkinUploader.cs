using System.Drawing;
using System.Drawing.Imaging;
using System.Net.Http.Headers;

namespace MinecraftClient;

internal static class SkinUploader
{
    private static readonly HttpClient HttpClient = new();
    private static readonly Uri UploadEndpoint = new("https://api.minecraftservices.com/minecraft/profile/skins");
    private const long MaximumSkinFileBytes = 4 * 1024 * 1024;

    public static void ValidateSkinFile(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || !string.Equals(file.Extension, ".png", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Bitte wähle eine PNG-Skin-Datei aus.");
        }

        if (file.Length == 0 || file.Length > MaximumSkinFileBytes)
        {
            throw new InvalidDataException("Die PNG-Datei muss kleiner als 4 MB sein.");
        }

        using var image = Image.FromFile(path);
        if (image.RawFormat.Guid != ImageFormat.Png.Guid)
        {
            throw new InvalidDataException("Die ausgewählte Datei enthält kein PNG-Bild.");
        }

        bool modernSkin = image.Width == 64 && image.Height == 64;
        bool legacySkin = image.Width == 64 && image.Height == 32;
        if (!modernSkin && !legacySkin)
        {
            throw new InvalidDataException("Skins müssen das PNG-Format 64×64 oder 64×32 Pixel haben.");
        }
    }

    public static async Task UploadAsync(string accessToken, string path, string variant)
    {
        ValidateSkinFile(path);

        using var request = new HttpRequestMessage(HttpMethod.Post, UploadEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent(variant), "variant");
        var skinContent = new ByteArrayContent(await File.ReadAllBytesAsync(path));
        skinContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        multipart.Add(skinContent, "file", Path.GetFileName(path));
        request.Content = multipart;

        using var response = await HttpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            string responseBody = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException(
                $"Minecraft hat den Skin-Upload abgelehnt ({(int)response.StatusCode}): {responseBody}",
                null,
                response.StatusCode);
        }
    }
}

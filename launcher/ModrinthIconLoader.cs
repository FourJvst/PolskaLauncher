using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace MinecraftClient;

internal static class ModrinthIconLoader
{
    private const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        MaxConnectionsPerServer = 4
    }) { Timeout = TimeSpan.FromSeconds(20) };

    internal static async Task<Bitmap> LoadAsync(string iconUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(iconUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("cdn.modrinth.com", StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            !uri.AbsolutePath.StartsWith("/data/", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Modrinth hat eine ungültige Bildadresse geliefert.");
        }

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaximumBytes)
        {
            throw new InvalidDataException("Das Mod-Bild ist zu groß.");
        }

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaximumBytes)
            {
                throw new InvalidDataException("Das Mod-Bild ist zu groß.");
            }
            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        var decoder = BitmapDecoder.Create(buffer, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var source = decoder.Frames[0];
        if (source.PixelWidth is < 1 or > 512 || source.PixelHeight is < 1 or > 512)
        {
            throw new InvalidDataException("Das Mod-Bild hat ungültige Abmessungen.");
        }
        var converted = new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int stride = source.PixelWidth * 4;
        byte[] pixels = new byte[stride * source.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        var bitmap = new Bitmap(source.PixelWidth, source.PixelHeight, PixelFormat.Format32bppArgb);
        try
        {
            var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(pixels, y * stride, IntPtr.Add(bits.Scan0, y * bits.Stride), stride);
                }
            }
            finally
            {
                bitmap.UnlockBits(bits);
            }
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }
}

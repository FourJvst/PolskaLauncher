namespace MinecraftClient;

internal static class SkinTexture
{
    internal static bool HasOpaqueLegacyHat(Bitmap skin)
    {
        if (skin.Height != 32)
        {
            return false;
        }

        for (int y = 0; y < 16; y++)
        for (int x = 32; x < 64; x++)
        {
            if (skin.GetPixel(x, y).A < 128)
            {
                return false;
            }
        }
        return true;
    }

    internal static Bitmap CreateHead(Image image)
    {
        if (image.Width != 64 || (image.Height != 64 && image.Height != 32))
        {
            throw new InvalidDataException("Der Minecraft-Skin hat ungültige Abmessungen.");
        }

        using var skin = new Bitmap(image);
        bool showHat = !HasOpaqueLegacyHat(skin);
        var head = new Bitmap(32, 32);
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
        {
            Color face = skin.GetPixel(x + 8, y + 8);
            Color hat = showHat ? skin.GetPixel(x + 40, y + 8) : Color.Transparent;
            int alpha = hat.A;
            Color pixel = Color.FromArgb(255,
                (hat.R * alpha + face.R * (255 - alpha) + 127) / 255,
                (hat.G * alpha + face.G * (255 - alpha) + 127) / 255,
                (hat.B * alpha + face.B * (255 - alpha) + 127) / 255);
            for (int dy = 0; dy < 4; dy++)
            for (int dx = 0; dx < 4; dx++)
            {
                head.SetPixel(x * 4 + dx, y * 4 + dy, pixel);
            }
        }
        return head;
    }
}

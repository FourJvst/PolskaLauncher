package de.polskalauncher;

import com.mojang.blaze3d.platform.NativeImage;
import de.polskalauncher.mixin.ScreenshotClipboardMixin;
import java.awt.image.BufferedImage;
import java.lang.reflect.Modifier;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.attribute.FileTime;
import javax.imageio.ImageIO;

public final class FourModsConfigTest {
    public static void main(String[] args) throws Exception {
        verifyScreenshotPixelCopy();
        verifyScreenshotGallery();
        check(ClientHud.formatElapsed(65).equals("01:05"), "short session time is formatted as minutes and seconds");
        check(ClientHud.formatElapsed(3661).equals("1:01:01"), "long session time includes hours");
        verifyScreenshotMixinStaticFields();
        Path root = Files.createTempDirectory("fourmods-test-");
        try {
            check(FourModsConfig.CATEGORIES.equals(
                    java.util.List.of("General", "Combat", "Movement", "Visuals", "Player", "World", "Misc",
                            "Cosmetics", "Settings")),
                    "all requested categories exist");
            for (String id : new String[] { "sprint", "fullbright", "toggle-sneak", "zoom", "coordinates",
                    "fps-display", "playtime-display", "keystrokes", "armor-status", "crosshair", "weather-display",
                    "cosmetics-emote", "cosmetics-cape" })
                check(FourModsConfig.module(id) != null, "example module exists: " + id);
            Path file = root.resolve("config").resolve("fourmods.properties");
            FourModsConfig config = new FourModsConfig(file);
            FourModsConfig.Module fullbright = FourModsConfig.module("fullbright");
            FourModsConfig.Module coordinates = FourModsConfig.module("coordinates");
            FourModsConfig.Module crosshair = FourModsConfig.module("crosshair");
            FourModsConfig.Module zoom = FourModsConfig.module("zoom");
            FourModsConfig.Module emote = FourModsConfig.module("cosmetics-emote");
            FourModsConfig.Module cape = FourModsConfig.module("cosmetics-cape");
            config.setEnabled(fullbright, true);
            config.setEnabled(coordinates, true);
            config.setHudPosition("stats", 0.42, 0.31);
            config.setHudPosition("coordinates", 1.4, -0.5);
            config.setFavorite(fullbright, true);
            config.setSlider(crosshair, 40);
            config.setChoice(zoom, "Instant");
            config.setChoice(emote, "Dance");
            config.setChoice(cape, "Purple");
            config.setFavoritesOnly(true);
            config.setReducedMotion(true);
            check(config.slider(crosshair) == crosshair.maximum(), "slider clamps into its supported range");
            check(config.save(), "settings save succeeds");

            FourModsConfig loaded = new FourModsConfig(file);
            check(loaded.enabled(fullbright), "module toggle persisted");
            check(loaded.enabled(coordinates), "coordinates module toggle persisted");
            check(loaded.hudX("stats") == 0.42 && loaded.hudY("stats") == 0.31,
                    "normalized HUD position persisted");
            check(loaded.hudX("coordinates") == 1 && loaded.hudY("coordinates") == 0,
                    "HUD positions clamp to screen bounds");
            check(loaded.favorite(fullbright), "favorite persisted");
            check(loaded.slider(crosshair) == crosshair.maximum(), "slider persisted");
            check(loaded.choice(zoom).equals("Instant"), "dropdown selection persisted");
            check(loaded.choice(emote).equals("Dance"), "emote selection persisted");
            check(loaded.choice(cape).equals("Purple"), "cape selection persisted");
            check(loaded.favoritesOnly(), "favorites filter persisted");
            check(loaded.reducedMotion(), "reduced motion persisted");

            Files.writeString(file, "module.fullbright.enabled=perhaps\n");
            FourModsConfig invalid = new FourModsConfig(file);
            check(invalid.error() != null, "invalid config is surfaced");
            check(!invalid.enabled(fullbright), "invalid config uses safe default");
            check(!invalid.save(), "invalid config is not overwritten");
            System.out.println("ZeroClient settings, bounds, persistence and invalid-config checks passed.");
        } finally {
            try (var files = Files.walk(root)) {
                for (Path path : files.sorted(java.util.Comparator.reverseOrder()).toList())
                    Files.deleteIfExists(path);
            }
        }
    }

    private static void verifyScreenshotPixelCopy() {
        try (NativeImage nativeImage = new NativeImage(NativeImage.Format.RGBA, 2, 1, false)) {
            nativeImage.setPixel(0, 0, 0xFF123456);
            nativeImage.setPixel(1, 0, 0xFFABCDEF);
            BufferedImage copied = ScreenshotClipboard.toBufferedImage(nativeImage);
            check(copied.getRGB(0, 0) == 0xFF123456, "screenshot pixel color is preserved");
            check(copied.getRGB(1, 0) == 0xFFABCDEF, "screenshot pixel channel order is preserved");
        }
    }

    private static void verifyScreenshotMixinStaticFields() {
        for (var field : ScreenshotClipboardMixin.class.getDeclaredFields())
            if (Modifier.isStatic(field.getModifiers()))
                check(Modifier.isPrivate(field.getModifiers()),
                        "screenshot mixin static fields must be private");
    }

    private static void verifyScreenshotGallery() throws Exception {
        Path screenshots = Files.createTempDirectory("screenshot-gallery-test-");
        try {
            Path older = screenshots.resolve("older.png");
            Path newer = screenshots.resolve("newer.PNG");
            ImageIO.write(new BufferedImage(4, 2, BufferedImage.TYPE_INT_RGB), "png", older.toFile());
            ImageIO.write(new BufferedImage(2, 4, BufferedImage.TYPE_INT_ARGB), "png", newer.toFile());
            Files.setLastModifiedTime(older, FileTime.fromMillis(1_000));
            Files.setLastModifiedTime(newer, FileTime.fromMillis(2_000));
            Files.writeString(screenshots.resolve("not-an-image.txt"), "ignore");

            var files = ScreenshotGallery.list(screenshots);
            check(files.size() == 2, "gallery lists PNG files only");
            check(files.get(0).path().equals(newer), "gallery sorts newest screenshots first");
            BufferedImage thumbnail = ScreenshotGallery.loadThumbnail(files.get(0));
            check(thumbnail.getWidth() == ScreenshotGallery.THUMBNAIL_WIDTH &&
                    thumbnail.getHeight() == ScreenshotGallery.THUMBNAIL_HEIGHT,
                    "gallery creates fixed-size thumbnails");

            Path oversized = screenshots.resolve("oversized.png");
            ImageIO.write(new BufferedImage(8193, 1, BufferedImage.TYPE_INT_RGB), "png", oversized.toFile());
            boolean rejected = false;
            try {
                ScreenshotGallery.loadThumbnail(new ScreenshotGallery.ScreenshotFile(
                        oversized, Files.getLastModifiedTime(oversized)));
            } catch (IOException expected) {
                rejected = true;
            }
            check(rejected, "gallery rejects images above the dimension limit");
        } finally {
            try (var files = Files.walk(screenshots)) {
                for (Path path : files.sorted(java.util.Comparator.reverseOrder()).toList())
                    Files.deleteIfExists(path);
            }
        }
    }

    private static void check(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }
}

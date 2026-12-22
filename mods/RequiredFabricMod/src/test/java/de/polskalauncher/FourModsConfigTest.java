package de.polskalauncher;

import com.mojang.blaze3d.platform.NativeImage;
import de.polskalauncher.mixin.ScreenshotClipboardMixin;
import java.awt.image.BufferedImage;
import java.lang.reflect.Modifier;
import java.nio.file.Files;
import java.nio.file.Path;

public final class FourModsConfigTest {
    public static void main(String[] args) throws Exception {
        verifyScreenshotPixelCopy();
        verifyScreenshotMixinStaticFields();
        Path root = Files.createTempDirectory("fourmods-test-");
        try {
            check(FourModsConfig.CATEGORIES.equals(
                    java.util.List.of("General", "Combat", "Movement", "Visuals", "Player", "World", "Misc",
                            "Cosmetics", "Settings")),
                    "all requested categories exist");
            for (String id : new String[] { "sprint", "fullbright", "toggle-sneak", "zoom", "coordinates",
                    "fps-display", "keystrokes", "armor-status", "crosshair", "weather-display",
                    "cosmetics-emote", "cosmetics-cape" })
                check(FourModsConfig.module(id) != null, "example module exists: " + id);
            Path file = root.resolve("config").resolve("fourmods.properties");
            FourModsConfig config = new FourModsConfig(file);
            FourModsConfig.Module fullbright = FourModsConfig.module("fullbright");
            FourModsConfig.Module crosshair = FourModsConfig.module("crosshair");
            FourModsConfig.Module zoom = FourModsConfig.module("zoom");
            FourModsConfig.Module emote = FourModsConfig.module("cosmetics-emote");
            FourModsConfig.Module cape = FourModsConfig.module("cosmetics-cape");
            config.setEnabled(fullbright, true);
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

    private static void check(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }
}

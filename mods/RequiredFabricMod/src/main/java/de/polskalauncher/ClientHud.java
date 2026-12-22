package de.polskalauncher;

import java.util.Locale;
import java.util.StringJoiner;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;

public final class ClientHud {
    private static long sessionStartedAt;

    private ClientHud() {
    }

    public static void tick(Minecraft client) {
        if (client.player == null) {
            sessionStartedAt = 0;
        } else if (sessionStartedAt == 0) {
            sessionStartedAt = System.nanoTime();
        }
    }

    public static void render(GuiGraphicsExtractor graphics, Minecraft client) {
        if (client.player == null || client.gui.hud.isHidden()) return;

        FourModsConfig config = FourModsConfig.get();
        ClientSettings settings = ClientSettings.get();
        String stats = statsText(client, settings);
        if (!stats.isEmpty()) drawElement(graphics, client, config, "stats", stats);

        FourModsConfig.Module coordinates = FourModsConfig.module("coordinates");
        if (coordinates != null && config.enabled(coordinates))
            drawElement(graphics, client, config, "coordinates", coordinatesText(client));
    }

    public static String statsPreviewText(Minecraft client) {
        String text = statsText(client, ClientSettings.get());
        return text.isEmpty() ? "FPS 120 · Spielzeit 00:00" : text;
    }

    public static String coordinatesText(Minecraft client) {
        if (client.player == null) return "XYZ: - / - / -";
        return String.format(Locale.ROOT, "XYZ: %d / %d / %d",
                client.player.getBlockX(), client.player.getBlockY(), client.player.getBlockZ());
    }

    public static String formatElapsed(long elapsedSeconds) {
        long seconds = Math.max(0, elapsedSeconds);
        long hours = seconds / 3600;
        long minutes = seconds / 60 % 60;
        long remainingSeconds = seconds % 60;
        if (hours > 0) return String.format(Locale.ROOT, "%d:%02d:%02d", hours, minutes, remainingSeconds);
        return String.format(Locale.ROOT, "%02d:%02d", seconds / 60, remainingSeconds);
    }

    private static String statsText(Minecraft client, ClientSettings settings) {
        StringJoiner parts = new StringJoiner("  ·  ");
        if (settings.fps) parts.add("FPS " + client.getFps());
        if (settings.showPlaytime) {
            long seconds = sessionStartedAt == 0 ? 0 : (System.nanoTime() - sessionStartedAt) / 1_000_000_000L;
            parts.add("Spielzeit " + formatElapsed(seconds));
        }
        return parts.toString();
    }

    private static void drawElement(GuiGraphicsExtractor graphics, Minecraft client, FourModsConfig config,
                                    String element, String text) {
        int textWidth = client.font.width(text);
        int lineHeight = 9;
        int screenWidth = client.getWindow().getGuiScaledWidth();
        int screenHeight = client.getWindow().getGuiScaledHeight();
        int availableX = Math.max(0, screenWidth - textWidth - 20);
        int availableY = Math.max(0, screenHeight - lineHeight - 20);
        int x = 10 + (int) Math.round(config.hudX(element) * availableX);
        int y = 10 + (int) Math.round(config.hudY(element) * availableY);
        graphics.fill(x - 6, y - 4, x + textWidth + 6, y + lineHeight + 4, 0x990A0710);
        graphics.fill(x - 6, y - 4, x - 3, y + lineHeight + 4, 0xFFB36CFF);
        graphics.text(client.font, text, x, y, 0xFFF4F0FA);
    }
}

package de.polskalauncher;

import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.network.chat.Component;

public final class HudLayoutScreen extends Screen {
    private static final String STATS = "stats";
    private static final String COORDINATES = "coordinates";
    private final Screen parent;
    private final FourModsConfig config = FourModsConfig.get();
    private String dragging;
    private int dragOffsetX;
    private int dragOffsetY;
    private String status;

    public HudLayoutScreen(Screen parent) {
        super(Component.literal("ZERO CLIENT - HUD anordnen"));
        this.parent = parent;
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.fill(0, 0, width, height, 0xD007040C);
        graphics.centeredText(font, "HUD-Elemente anordnen", width / 2, 14, 0xFFF4F0FA);
        graphics.centeredText(font, "Ziehe die Elemente mit der Maus an die gewünschte Position.",
                width / 2, 31, 0xFFAAA2B8);

        drawElement(graphics, STATS, ClientHud.statsPreviewText(minecraft), "FPS & Spielzeit");
        drawElement(graphics, COORDINATES, ClientHud.coordinatesText(minecraft), "Koordinaten");

        int buttonWidth = 144;
        int buttonX = (width - buttonWidth) / 2;
        int buttonY = height - 38;
        boolean hovered = inside(mouseX, mouseY, buttonX, buttonY, buttonWidth, 24);
        graphics.fill(buttonX, buttonY, buttonX + buttonWidth, buttonY + 24,
                hovered ? 0xFF49325F : 0xFF30213E);
        graphics.text(font, "Speichern & Zurück", buttonX + 13, buttonY + 8, 0xFFF4F0FA);
        if (status != null)
            graphics.centeredText(font, status, width / 2, height - 59,
                    status.startsWith("Fehler") ? 0xFFFF7777 : 0xFFBFA6D8);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        int buttonWidth = 144;
        int buttonX = (width - buttonWidth) / 2;
        int buttonY = height - 38;
        if (inside(mouseX, mouseY, buttonX, buttonY, buttonWidth, 24)) {
            saveAndClose();
            return true;
        }

        Bounds stats = bounds(STATS, ClientHud.statsPreviewText(minecraft));
        Bounds coordinates = bounds(COORDINATES, ClientHud.coordinatesText(minecraft));
        if (stats.contains(mouseX, mouseY)) {
            beginDrag(STATS, stats, mouseX, mouseY);
        } else if (coordinates.contains(mouseX, mouseY)) {
            beginDrag(COORDINATES, coordinates, mouseX, mouseY);
        }
        return true;
    }

    @Override
    public boolean mouseDragged(MouseButtonEvent event, double dragX, double dragY) {
        if (dragging == null || event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        String text = textFor(dragging);
        int textX = (int) event.x() - dragOffsetX;
        int textY = (int) event.y() - dragOffsetY;
        int availableX = Math.max(1, width - font.width(text) - 20);
        int availableY = Math.max(1, height - 29);
        double normalizedX = (double) (textX - 10) / availableX;
        double normalizedY = (double) (textY - 10) / availableY;
        config.setHudPosition(dragging, normalizedX, normalizedY);
        return true;
    }

    @Override
    public boolean mouseReleased(MouseButtonEvent event) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT || dragging == null) return false;
        dragging = null;
        save();
        return true;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            saveAndClose();
            return true;
        }
        return super.keyPressed(event);
    }

    @Override
    public void onClose() {
        saveAndClose();
    }

    private void beginDrag(String element, Bounds bounds, int mouseX, int mouseY) {
        dragging = element;
        dragOffsetX = mouseX - (bounds.x() + 6);
        dragOffsetY = mouseY - (bounds.y() + 4);
    }

    private void drawElement(GuiGraphicsExtractor graphics, String element, String text, String label) {
        Bounds bounds = bounds(element, text);
        boolean active = element.equals(STATS) ?
                ClientSettings.get().fps || ClientSettings.get().showPlaytime :
                config.enabled(FourModsConfig.module("coordinates"));
        int fill = active ? 0xE9231A30 : 0xC516121D;
        int border = element.equals(dragging) ? 0xFFFFD166 : 0xFFB36CFF;
        graphics.fill(bounds.x(), bounds.y(), bounds.x() + bounds.width(), bounds.y() + bounds.height(), fill);
        graphics.fill(bounds.x(), bounds.y(), bounds.x() + bounds.width(), bounds.y() + 2, border);
        graphics.fill(bounds.x(), bounds.y(), bounds.x() + 2, bounds.y() + bounds.height(), border);
        graphics.text(font, text, bounds.x() + 6, bounds.y() + 4, 0xFFF4F0FA);
        graphics.text(font, label + (active ? "" : " (aus)"), bounds.x() + 6,
                bounds.y() + bounds.height() + 3, 0xFFAAA2B8);
    }

    private Bounds bounds(String element, String text) {
        int textWidth = font.width(text);
        int lineHeight = 9;
        int availableX = Math.max(0, width - textWidth - 20);
        int availableY = Math.max(0, height - lineHeight - 20);
        int textX = 10 + (int) Math.round(config.hudX(element) * availableX);
        int textY = 10 + (int) Math.round(config.hudY(element) * availableY);
        return new Bounds(textX - 6, textY - 4, textWidth + 12, 31);
    }

    private String textFor(String element) {
        return element.equals(STATS) ? ClientHud.statsPreviewText(minecraft) :
                ClientHud.coordinatesText(minecraft);
    }

    private void save() {
        if (config.save()) {
            status = "Position gespeichert.";
        } else {
            status = "Fehler beim Speichern: " + config.error();
        }
    }

    private void saveAndClose() {
        if (!config.save()) {
            status = "Fehler beim Speichern: " + config.error();
            if (minecraft.player != null)
                minecraft.gui.hud.getChat().addClientSystemMessage(Component.literal(status));
        }
        minecraft.gui.setScreen(parent);
    }

    private static boolean inside(int x, int y, int left, int top, int boxWidth, int boxHeight) {
        return x >= left && x <= left + boxWidth && y >= top && y <= top + boxHeight;
    }

    private record Bounds(int x, int y, int width, int height) {
        private boolean contains(int mouseX, int mouseY) {
            return inside(mouseX, mouseY, x, y, width, height);
        }
    }
}

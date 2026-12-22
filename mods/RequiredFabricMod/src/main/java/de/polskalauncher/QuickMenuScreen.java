package de.polskalauncher;

import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.network.chat.Component;

public final class QuickMenuScreen extends Screen {
    private static final int PURPLE = 0xFFB36CFF;
    private static final int WHITE = 0xFFF4F0FA;
    private static final int MUTED = 0xFFAAA2B8;

    public QuickMenuScreen() {
        super(Component.literal("ZERO CLIENT Schnellmenü"));
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.fill(0, 0, width, height, 0xCC07040C);
        int panelWidth = Math.min(480, width - 32);
        int panelHeight = 472;
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, PURPLE);
        graphics.text(font, "ZERO CLIENT Schnellmenü", left + 22, top + 20, WHITE);
        graphics.text(font, "Schnellzugriff auf wichtige Funktionen", left + 22, top + 42, MUTED);

        drawAction(graphics, left, top + 70, panelWidth, action("Screenshot aufnehmen", minecraft.options.keyScreenshot),
                mouseX, mouseY);
        drawAction(graphics, left, top + 112, panelWidth, action("Screenshot-Galerie", ZeroClientClient.SCREENSHOT_GALLERY),
                mouseX, mouseY);
        drawAction(graphics, left, top + 154, panelWidth, action("Koordinaten kopieren", ZeroClientClient.COPY_COORDINATES),
                mouseX, mouseY);
        drawAction(graphics, left, top + 196, panelWidth, action("Resource Packs", ZeroClientClient.RESOURCE_PACKS),
                mouseX, mouseY);
        drawAction(graphics, left, top + 238, panelWidth, action("ZERO CLIENT Chat", ZeroClientClient.FRIEND_CHAT),
                mouseX, mouseY);
        drawAction(graphics, left, top + 280, panelWidth,
                action("ZeroClient Einstellungen", ZeroClientClient.CLIENT_SETTINGS), mouseX, mouseY);
        drawAction(graphics, left, top + 322, panelWidth, action("HUD anordnen", ZeroClientClient.HUD_LAYOUT),
                mouseX, mouseY);
        drawAction(graphics, left, top + 364, panelWidth, "Achievements", mouseX, mouseY);
        graphics.text(font, ZeroClientClient.QUICK_MENU.getTranslatedKeyMessage().getString() +
                " · Menü     ESC · Schließen", left + 22, top + panelHeight - 24, MUTED);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(480, width - 32);
        int panelHeight = 472;
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        int actionX = left + 16;
        int actionWidth = panelWidth - 32;
        if (inside(mouseX, mouseY, actionX, top + 70, actionWidth, 34)) {
            KeyMapping.click(InputConstants.getKey(minecraft.options.keyScreenshot.saveString()));
            minecraft.gui.setScreen(null);
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 112, actionWidth, 34)) {
            IngameActions.openScreenshotGallery(minecraft, this);
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 154, actionWidth, 34)) {
            IngameActions.copyCoordinates(minecraft);
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 196, actionWidth, 34)) {
            IngameActions.openResourcePacks(minecraft, this);
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 238, actionWidth, 34)) {
            minecraft.gui.setScreen(new FriendChatScreen());
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 280, actionWidth, 34)) {
            minecraft.gui.setScreen(new FourModsScreen());
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 322, actionWidth, 34)) {
            IngameActions.openHudLayout(minecraft, this);
            return true;
        }
        if (inside(mouseX, mouseY, actionX, top + 364, actionWidth, 34)) {
            minecraft.gui.setScreen(new AchievementsScreen());
            return true;
        }
        return false;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            minecraft.gui.setScreen(null);
            return true;
        }
        return super.keyPressed(event);
    }

    private void drawAction(GuiGraphicsExtractor graphics, int left, int top, int panelWidth,
                            String text, int mouseX, int mouseY) {
        boolean hovered = inside(mouseX, mouseY, left + 16, top, panelWidth - 32, 34);
        graphics.fill(left + 16, top, left + panelWidth - 16, top + 34,
                hovered ? 0xFF39284B : 0xFF272033);
        graphics.fill(left + 16, top, left + 19, top + 34, PURPLE);
        graphics.text(font, text, left + 30, top + 12, WHITE);
    }

    private static String action(String label, KeyMapping mapping) {
        return label + "  [" + mapping.getTranslatedKeyMessage().getString() + "]";
    }

    private static boolean inside(int mouseX, int mouseY, int x, int y, int buttonWidth, int buttonHeight) {
        return mouseX >= x && mouseX <= x + buttonWidth &&
                mouseY >= y && mouseY <= y + buttonHeight;
    }
}

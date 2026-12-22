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
        int panelWidth = Math.min(440, width - 32);
        int panelHeight = 282;
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, PURPLE);
        graphics.text(font, "ZERO CLIENT Schnellmenü", left + 22, top + 20, WHITE);
        graphics.text(font, "Schnellzugriff auf wichtige Funktionen", left + 22, top + 42, MUTED);

        drawAction(graphics, left, top + 82, panelWidth, "Screenshot aufnehmen", mouseX, mouseY);
        drawAction(graphics, left, top + 128, panelWidth, "ZERO CLIENT Chat (F7)", mouseX, mouseY);
        drawAction(graphics, left, top + 174, panelWidth, "ZeroClient Einstellungen (F8)", mouseX, mouseY);
        graphics.text(font, "F6 · Menü     ESC · Schließen", left + 22, top + panelHeight - 24, MUTED);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(440, width - 32);
        int panelHeight = 282;
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        if (inside(mouseX, mouseY, left + 16, top + 82, panelWidth - 32, 34)) {
            KeyMapping.click(InputConstants.getKey(minecraft.options.keyScreenshot.saveString()));
            minecraft.gui.setScreen(null);
            return true;
        }
        if (inside(mouseX, mouseY, left + 16, top + 128, panelWidth - 32, 34)) {
            minecraft.gui.setScreen(new FriendChatScreen());
            return true;
        }
        if (inside(mouseX, mouseY, left + 16, top + 174, panelWidth - 32, 34)) {
            minecraft.gui.setScreen(new FourModsScreen());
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

    private static boolean inside(int mouseX, int mouseY, int x, int y, int buttonWidth, int buttonHeight) {
        return mouseX >= x && mouseX <= x + buttonWidth &&
                mouseY >= y && mouseY <= y + buttonHeight;
    }
}

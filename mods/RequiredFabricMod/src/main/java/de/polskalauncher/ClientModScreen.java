package de.polskalauncher;

import java.util.function.BooleanSupplier;
import java.util.function.Consumer;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.EditBox;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;

public final class ClientModScreen extends Screen {
    private final Screen parent;
    private final ClientSettings settings = ClientSettings.get();
    private final boolean originalZoom = settings.zoom;
    private final boolean originalSmoothChat = settings.smoothChat;
    private final boolean originalHurtCam = settings.hurtCam;
    private final boolean originalFps = settings.fps;
    private final boolean originalShowPlaytime = settings.showPlaytime;
    private final boolean originalChatNotificationSound = settings.chatNotificationSound;
    private final boolean originalBlockOverlay = settings.blockOverlay;
    private final boolean originalPersonalNametag = settings.personalNametag;
    private final String originalNametag = settings.nametag;

    public ClientModScreen(Screen parent) {
        super(Component.literal("ZERO CLIENT - Client-Mods"));
        this.parent = parent;
    }

    @Override
    protected void init() {
        int left = width / 2 - 155;
        int right = width / 2 + 5;
        int top = Math.max(32, height / 2 - 107);
        toggle(left, top, "Zoom (C)", () -> settings.zoom, value -> settings.zoom = value);
        toggle(right, top, "Hurtcam", () -> settings.hurtCam, value -> settings.hurtCam = value);
        toggle(left, top + 24, "FPS-Anzeige", () -> settings.fps, value -> settings.fps = value);
        toggle(right, top + 24, "Bunter Blockrand", () -> settings.blockOverlay, value -> settings.blockOverlay = value);
        toggle(left, top + 48, "Persönlicher Nametag", () -> settings.personalNametag, value -> settings.personalNametag = value);
        toggle(left, top + 72, "Smooth Chat", () -> settings.smoothChat, value -> settings.smoothChat = value);
        toggle(right, top + 72, "Spielzeit anzeigen", () -> settings.showPlaytime,
                value -> settings.showPlaytime = value);
        toggle(left, top + 96, "Nachrichtenton", () -> settings.chatNotificationSound,
                value -> settings.chatNotificationSound = value);
        EditBox name = new EditBox(font, left, top + 144, 310, 20, Component.literal("Persönlicher Nametag"));
        name.setMaxLength(48);
        name.setHint(Component.literal("Eigener Nametag (nur lokal sichtbar)"));
        name.setValue(settings.nametag);
        name.setResponder(value -> settings.nametag = value);
        addRenderableWidget(name);
        addRenderableWidget(Button.builder(Component.literal("+ Adler-Emoji"), button -> {
            if (name.getValue().length() <= 46) name.setValue(name.getValue() + "\uD83E\uDD85");
        }).bounds(right, top + 48, 150, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Speichern"), button -> {
            if (settings.save()) minecraft.gui.setScreen(parent);
        }).bounds(left, top + 172, 150, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Abbrechen"), button -> onClose())
                .bounds(right, top + 172, 150, 20).build());
    }

    private void toggle(int x, int y, String label, BooleanSupplier get, Consumer<Boolean> set) {
        addRenderableWidget(Button.builder(label(label, get.getAsBoolean()), button -> {
            set.accept(!get.getAsBoolean());
            button.setMessage(label(label, get.getAsBoolean()));
        }).bounds(x, y, 150, 20).build());
    }

    private static Component label(String text, boolean enabled) {
        return Component.literal(text + ": " + (enabled ? "AN" : "AUS"));
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.centeredText(font, title, width / 2, 12, 0xFFFFFFFF);
        int top = Math.max(32, height / 2 - 107);
        graphics.text(font, "Nametag / Emojis (nur lokal):", width / 2 - 155, top + 130, 0xFFFFFFFF);
        if (settings.error != null)
            graphics.centeredText(font, settings.error, width / 2, top + 198, 0xFFFF5555);
    }

    @Override
    public void onClose() {
        settings.zoom = originalZoom;
        settings.smoothChat = originalSmoothChat;
        settings.hurtCam = originalHurtCam;
        settings.fps = originalFps;
        settings.showPlaytime = originalShowPlaytime;
        settings.chatNotificationSound = originalChatNotificationSound;
        settings.blockOverlay = originalBlockOverlay;
        settings.personalNametag = originalPersonalNametag;
        settings.nametag = originalNametag;
        minecraft.gui.setScreen(parent);
    }
}

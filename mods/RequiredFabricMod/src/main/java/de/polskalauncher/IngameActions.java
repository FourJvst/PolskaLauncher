package de.polskalauncher;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.packs.PackSelectionScreen;
import net.minecraft.network.chat.Component;

public final class IngameActions {
    private IngameActions() {
    }

    public static void copyCoordinates(Minecraft client) {
        if (client.player == null) {
            client.gui.hud.getChat().addClientSystemMessage(
                    Component.literal("Koordinaten können nur in einer Welt kopiert werden."));
            return;
        }
        String coordinates = ClientHud.coordinatesText(client);
        client.keyboardHandler.setClipboard(coordinates);
        client.gui.hud.getChat().addClientSystemMessage(
                Component.literal("Koordinaten kopiert: " + coordinates));
    }

    public static void openScreenshotGallery(Minecraft client, Screen parent) {
        client.gui.setScreen(new ScreenshotGalleryScreen(parent));
    }

    public static void openResourcePacks(Minecraft client, Screen parent) {
        client.gui.setScreen(new PackSelectionScreen(
                client.getResourcePackRepository(),
                repository -> {
                    client.options.updateResourcePacks(repository);
                    client.gui.setScreen(parent);
                },
                client.getResourcePackDirectory(),
                Component.translatable("resourcePack.title")));
    }

    public static void openHudLayout(Minecraft client, Screen parent) {
        client.gui.setScreen(new HudLayoutScreen(parent));
    }
}

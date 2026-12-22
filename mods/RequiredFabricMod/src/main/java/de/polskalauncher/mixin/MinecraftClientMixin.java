package de.polskalauncher.mixin;

import de.polskalauncher.ServerPresence;
import de.polskalauncher.ChatService;
import de.polskalauncher.ClientHud;
import de.polskalauncher.FourModsScreen;
import de.polskalauncher.FriendChatScreen;
import de.polskalauncher.IngameActions;
import de.polskalauncher.QuickMenuScreen;
import de.polskalauncher.ZeroClientClient;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.resources.language.I18n;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = Minecraft.class, remap = false)
public abstract class MinecraftClientMixin {
    @Inject(method = "tick()V", at = @At("TAIL"), remap = false)
    private void polska$updateServerPresence(CallbackInfo callback) {
        Minecraft client = (Minecraft) (Object) this;
        ClientHud.tick(client);
        boolean openQuickMenu = ZeroClientClient.QUICK_MENU.consumeClick();
        boolean openChat = ZeroClientClient.FRIEND_CHAT.consumeClick();
        boolean openSettings = ZeroClientClient.CLIENT_SETTINGS.consumeClick();
        boolean openGallery = ZeroClientClient.SCREENSHOT_GALLERY.consumeClick();
        boolean copyCoordinates = ZeroClientClient.COPY_COORDINATES.consumeClick();
        boolean openResourcePacks = ZeroClientClient.RESOURCE_PACKS.consumeClick();
        boolean openHudLayout = ZeroClientClient.HUD_LAYOUT.consumeClick();
        if (client.player != null && client.gui.screen() == null) {
            if (openQuickMenu) client.gui.setScreen(new QuickMenuScreen());
            else if (openChat) client.gui.setScreen(new FriendChatScreen());
            else if (openSettings) client.gui.setScreen(new FourModsScreen());
            else if (openGallery) IngameActions.openScreenshotGallery(client, null);
            else if (copyCoordinates) IngameActions.copyCoordinates(client);
            else if (openResourcePacks) IngameActions.openResourcePacks(client, null);
            else if (openHudLayout) IngameActions.openHudLayout(client, null);
        }

        if (client.player != null)
            ChatService.get().tickPresence();

        ServerData server = client.getCurrentServer();
        if (client.player == null || client.level == null || client.getConnection() == null ||
                client.isLocalServer() || server == null) {
            ServerPresence.setServer(null);
            return;
        }
        boolean unnamed = server.name == null || server.name.isBlank() ||
                server.name.equals(I18n.get("selectServer.defaultName"));
        ServerPresence.setServer(unnamed ? server.ip : server.name);
    }
}

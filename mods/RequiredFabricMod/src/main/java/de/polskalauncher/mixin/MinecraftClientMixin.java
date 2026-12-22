package de.polskalauncher.mixin;

import de.polskalauncher.ServerPresence;
import de.polskalauncher.ChatService;
import de.polskalauncher.FourModsScreen;
import de.polskalauncher.FriendChatScreen;
import de.polskalauncher.QuickMenuScreen;
import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.resources.language.I18n;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import org.lwjgl.sdl.SDLScancode;

@Mixin(value = Minecraft.class, remap = false)
public abstract class MinecraftClientMixin {
    @Unique
    private boolean fourmods$wasOpenKeyDown;
    @Unique
    private boolean fourmods$wasChatKeyDown;
    @Unique
    private boolean fourmods$wasQuickMenuKeyDown;

    @Inject(method = "tick()V", at = @At("TAIL"), remap = false)
    private void polska$updateServerPresence(CallbackInfo callback) {
        Minecraft client = (Minecraft) (Object) this;
        boolean openKeyDown = client.isWindowActive() &&
                InputConstants.isKeyDown(SDLScancode.SDL_SCANCODE_F8);
        if (openKeyDown && !fourmods$wasOpenKeyDown && client.player != null && client.gui.screen() == null)
            client.gui.setScreen(new FourModsScreen());
        fourmods$wasOpenKeyDown = openKeyDown;

        boolean quickMenuKeyDown = client.isWindowActive() &&
                InputConstants.isKeyDown(SDLScancode.SDL_SCANCODE_F6);
        if (quickMenuKeyDown && !fourmods$wasQuickMenuKeyDown &&
                client.player != null && client.gui.screen() == null)
            client.gui.setScreen(new QuickMenuScreen());
        fourmods$wasQuickMenuKeyDown = quickMenuKeyDown;

        boolean chatKeyDown = client.isWindowActive() &&
                InputConstants.isKeyDown(SDLScancode.SDL_SCANCODE_F7);
        if (chatKeyDown && !fourmods$wasChatKeyDown && client.player != null && client.gui.screen() == null)
            client.gui.setScreen(new FriendChatScreen());
        fourmods$wasChatKeyDown = chatKeyDown;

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

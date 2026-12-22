package de.polskalauncher.mixin;

import de.polskalauncher.FourModsScreen;
import de.polskalauncher.FriendChatScreen;
import de.polskalauncher.QuickMenuScreen;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.PauseScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = PauseScreen.class, remap = false)
public abstract class PauseScreenMixin extends Screen {
    protected PauseScreenMixin(Component title) {
        super(title);
    }

    @Inject(method = "init()V", at = @At("TAIL"), remap = false)
    private void polska$addClientMenu(CallbackInfo callback) {
        if (!((PauseScreen) (Object) this).showsPauseMenu()) return;
        addRenderableWidget(Button.builder(Component.literal("ZeroClient"),
                button -> minecraft.gui.setScreen(new FourModsScreen()))
                .bounds(width - 110, 8, 102, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Schnellmenü"),
                button -> minecraft.gui.setScreen(new QuickMenuScreen()))
                .bounds(width - 330, 8, 102, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Chat"),
                button -> minecraft.gui.setScreen(new FriendChatScreen()))
                .bounds(width - 220, 8, 102, 20).build());
    }
}

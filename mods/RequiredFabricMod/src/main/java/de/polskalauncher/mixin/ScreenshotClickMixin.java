package de.polskalauncher.mixin;

import de.polskalauncher.ScreenshotClipboard;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.ClickEvent;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = Screen.class, remap = false)
public abstract class ScreenshotClickMixin {
    @Inject(method = "defaultHandleGameClickEvent(Lnet/minecraft/network/chat/ClickEvent;Lnet/minecraft/client/Minecraft;Lnet/minecraft/client/gui/screens/Screen;)V",
            at = @At("HEAD"), cancellable = true, remap = false)
    private static void polska$copyScreenshot(ClickEvent event, Minecraft minecraft,
                                              Screen screen, CallbackInfo callback) {
        if (event instanceof ClickEvent.Custom custom &&
                ScreenshotClipboardMixin.COPY_ACTION.equals(custom.id())) {
            boolean copied = ScreenshotClipboard.copyLatest();
            if (copied)
                minecraft.gui.hud.getChat().addClientSystemMessage(
                        Component.literal("Screenshot wurde in die Zwischenablage gespeichert."));
            callback.cancel();
        }
    }
}

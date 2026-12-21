package de.polskalauncher.mixin;

import de.polskalauncher.ClientSettings;
import de.polskalauncher.SmoothAnimation;
import java.util.IdentityHashMap;
import java.util.Map;
import net.minecraft.client.gui.components.ChatComponent;
import net.minecraft.client.multiplayer.chat.GuiMessage;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.ModifyArgs;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import org.spongepowered.asm.mixin.injection.invoke.arg.Args;

@Mixin(value = ChatComponent.class, remap = false)
public abstract class ChatComponentMixin {
    @Unique
    private static final long polska$fadeDuration = 250_000_000L;
    @Unique
    private final Map<GuiMessage, Long> polska$newMessages = new IdentityHashMap<>();
    @Unique
    private boolean polska$addingMessage;

    @Inject(method = "addMessage", at = @At("HEAD"), remap = false)
    private void polska$beginMessage(CallbackInfo callback) {
        polska$addingMessage = true;
    }

    @Inject(method = "addMessage", at = @At("RETURN"), remap = false)
    private void polska$endMessage(CallbackInfo callback) {
        polska$addingMessage = false;
    }

    @Inject(method = "addMessageToDisplayQueue", at = @At("RETURN"), remap = false)
    private void polska$animateNewMessage(GuiMessage message, CallbackInfo callback) {
        if (!polska$addingMessage || !ClientSettings.get().smoothChat) return;
        long now = System.nanoTime();
        polska$newMessages.values().removeIf(start -> now - start >= polska$fadeDuration);
        polska$newMessages.put(message, now);
    }

    @ModifyArgs(method = "forEachLine", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/gui/components/ChatComponent$LineConsumer;accept(Lnet/minecraft/client/multiplayer/chat/GuiMessage$Line;IF)V"),
            remap = false)
    private void polska$fadeMessage(Args args) {
        if (polska$newMessages.isEmpty()) return;
        if (!ClientSettings.get().smoothChat) {
            polska$newMessages.clear();
            return;
        }
        GuiMessage.Line line = args.get(0);
        Long startedAt = polska$newMessages.get(line.parent());
        if (startedAt == null) return;
        long elapsed = System.nanoTime() - startedAt;
        if (elapsed >= polska$fadeDuration) {
            polska$newMessages.remove(line.parent());
            return;
        }
        float alpha = args.get(2);
        args.set(2, alpha * SmoothAnimation.progress(elapsed, polska$fadeDuration));
    }

    @Inject(method = "clearMessages", at = @At("HEAD"), remap = false)
    private void polska$clearAnimations(boolean clearHistory, CallbackInfo callback) {
        polska$newMessages.clear();
    }
}

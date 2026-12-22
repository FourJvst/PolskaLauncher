package de.polskalauncher.mixin;

import de.polskalauncher.ChatService;
import de.polskalauncher.ClientSettings;
import net.minecraft.client.DeltaTracker;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.Hud;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = Hud.class, remap = false)
public abstract class HudMixin {
    @Unique
    private ChatService.PresenceNotification polska$presenceNotification;
    @Unique
    private long polska$presenceNotificationExpiresAt;

    @Inject(method = "extractRenderState(Lnet/minecraft/client/gui/GuiGraphicsExtractor;Lnet/minecraft/client/DeltaTracker;)V",
            at = @At("RETURN"), remap = false)
    private void polska$fps(GuiGraphicsExtractor graphics, DeltaTracker delta, CallbackInfo callback) {
        Minecraft client = Minecraft.getInstance();
        if (client.player == null || client.gui.hud.isHidden()) return;
        if (ClientSettings.get().fps)
            graphics.text(client.font, client.getFps() + " FPS", 5, 5, 0xFFFFFFFF);

        long now = System.currentTimeMillis();
        if (polska$presenceNotification == null || now >= polska$presenceNotificationExpiresAt) {
            polska$presenceNotification = ChatService.get().pollPresenceNotification();
            if (polska$presenceNotification != null) polska$presenceNotificationExpiresAt = now + 4_000L;
        }
        if (polska$presenceNotification == null) return;

        String message = "Spieler " + polska$presenceNotification.username() + " ist nun " +
                (polska$presenceNotification.online() ? "online" : "offline");
        int boxWidth = client.font.width(message) + 24;
        int x = client.getWindow().getGuiScaledWidth() - boxWidth - 12;
        int y = 12;
        int statusColor = polska$presenceNotification.online() ? 0xFF55D98C : 0xFFFF667D;
        graphics.fill(x, y, x + boxWidth, y + 32, 0xE915101D);
        graphics.fill(x, y, x + 3, y + 32, statusColor);
        graphics.text(client.font, message, x + 12, y + 12, 0xFFF4F0FA);
    }
}

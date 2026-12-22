package de.polskalauncher.mixin;

import de.polskalauncher.ChatService;
import de.polskalauncher.ClientHud;
import de.polskalauncher.ClientSettings;
import net.minecraft.client.DeltaTracker;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.Hud;
import net.minecraft.client.resources.sounds.SimpleSoundInstance;
import net.minecraft.sounds.SoundEvents;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = Hud.class, remap = false)
public abstract class HudMixin {
    @Unique
    private String polska$notification;
    @Unique
    private long polska$notificationExpiresAt;
    @Unique
    private int polska$notificationColor;
    @Unique
    private boolean polska$playNotificationSound;

    @Inject(method = "extractRenderState(Lnet/minecraft/client/gui/GuiGraphicsExtractor;Lnet/minecraft/client/DeltaTracker;)V",
            at = @At("RETURN"), remap = false)
    private void polska$fps(GuiGraphicsExtractor graphics, DeltaTracker delta, CallbackInfo callback) {
        Minecraft client = Minecraft.getInstance();
        if (client.player == null || client.gui.hud.isHidden()) return;
        ClientHud.render(graphics, client);

        long now = System.currentTimeMillis();
        if (polska$notification == null || now >= polska$notificationExpiresAt) {
            ChatService.PresenceNotification presence = ChatService.get().pollPresenceNotification();
            if (presence != null) {
                polska$notification = "Spieler " + presence.username() + " ist nun " +
                        (presence.online() ? "online" : "offline");
                polska$notificationColor = presence.online() ? 0xFF55D98C : 0xFFFF667D;
                polska$playNotificationSound = false;
            } else {
                ChatService.ClientNotification social = ChatService.get().pollSocialNotification();
                polska$notification = social == null ? null : social.text();
                polska$notificationColor = 0xFFB36CFF;
                polska$playNotificationSound = social != null && social.playSound();
            }
            if (polska$notification != null) polska$notificationExpiresAt = now + 4_000L;
        }
        if (polska$notification == null) return;
        if (polska$playNotificationSound && ClientSettings.get().chatNotificationSound) {
            client.getSoundManager().play(SimpleSoundInstance.forUI(SoundEvents.EXPERIENCE_ORB_PICKUP, 0.6F));
            polska$playNotificationSound = false;
        }

        int boxWidth = client.font.width(polska$notification) + 24;
        int x = client.getWindow().getGuiScaledWidth() - boxWidth - 12;
        int y = 12;
        graphics.fill(x, y, x + boxWidth, y + 32, 0xE915101D);
        graphics.fill(x, y, x + 3, y + 32, polska$notificationColor);
        graphics.text(client.font, polska$notification, x + 12, y + 12, 0xFFF4F0FA);
    }
}

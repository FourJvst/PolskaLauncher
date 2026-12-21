package de.polskalauncher.mixin;

import de.polskalauncher.BadgeLabels;
import de.polskalauncher.ClientSettings;
import de.polskalauncher.FourModsConfig;
import de.polskalauncher.RegisteredPlayers;
import java.util.Optional;
import net.minecraft.ChatFormatting;
import net.minecraft.core.ClientAsset;
import net.minecraft.client.Minecraft;
import net.minecraft.client.renderer.entity.player.AvatarRenderer;
import net.minecraft.client.renderer.entity.state.AvatarRenderState;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.FontDescription;
import net.minecraft.network.chat.MutableComponent;
import net.minecraft.resources.Identifier;
import net.minecraft.world.entity.Avatar;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.entity.player.PlayerSkin;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = AvatarRenderer.class, remap = false)
public abstract class AvatarRendererMixin {
    private static final ClientAsset.ResourceTexture PURPLE_CAPE =
            new ClientAsset.ResourceTexture(
                    Identifier.fromNamespaceAndPath("polskalauncher", "textures/entity/purple_cape"));
    private static final FontDescription BADGE_FONT =
            new FontDescription.Resource(Identifier.fromNamespaceAndPath("polskalauncher", "badge"));
    @Inject(method = "extractRenderState(Lnet/minecraft/world/entity/Avatar;Lnet/minecraft/client/renderer/entity/state/AvatarRenderState;F)V", at = @At("TAIL"), remap = false)
    private void polska$addBadge(Avatar player, AvatarRenderState state, float tickDelta, CallbackInfo callback) {
        if (!(player instanceof Player) || player.isInvisible()
                || state.nameTag == null || state.nameTagAttachment == null) {
            return;
        }

        boolean localPlayer = Minecraft.getInstance().player == player;
        if (localPlayer) {
            ClientSettings settings = ClientSettings.get();
            state.nameTag = settings.personalNametag && !settings.nametag.isBlank()
                    ? polska$nametag(settings.nametag) : player.getDisplayName();
        }
        int badges = RegisteredPlayers.badges(player.getUUID());
        if (badges == 0) {
            return;
        }
        MutableComponent badge = Component.empty();
        for (String label : BadgeLabels.confirmed(badges)) polska$appendBadge(badge, label);
        state.scoreText = state.scoreText == null ? badge : badge.append(" | ").append(state.scoreText);
    }

    @Inject(method = "extractRenderState(Lnet/minecraft/world/entity/Avatar;Lnet/minecraft/client/renderer/entity/state/AvatarRenderState;F)V",
            at = @At("TAIL"), remap = false)
    private void polska$applyCape(Avatar player, AvatarRenderState state, float tickDelta,
                                  CallbackInfo callback) {
        var local = Minecraft.getInstance().player;
        if (local == null || state.id != local.getId() ||
                !"Purple".equals(FourModsConfig.get().choice("cosmetics-cape")) ||
                state.skin == null) return;
        state.showCape = true;
        state.skin = state.skin.with(PlayerSkin.Patch.create(
                Optional.empty(), Optional.of(PURPLE_CAPE), Optional.empty(), Optional.empty()));
    }

    private static void polska$appendBadge(MutableComponent badges, String label) {
        if (!badges.getSiblings().isEmpty()) badges.append(" | ");
        if ("UNC".equals(label)) {
            int[] colors = { 0x102A66, 0x17418A, 0x235AA8 };
            for (int i = 0; i < label.length(); i++) {
                int color = colors[i];
                badges.append(Component.literal(label.substring(i, i + 1))
                        .withStyle(style -> style.withColor(color)));
            }
            return;
        }
        badges.append(Component.literal("\uE001").withStyle(style -> style.withFont(BADGE_FONT).withColor(0xFFFFFF)))
                .append(Component.literal(" " + label)
                        .withStyle(style -> style.withFont(BADGE_FONT).withColor(ChatFormatting.RED)));
    }

    private static Component polska$nametag(String text) {
        MutableComponent result = Component.empty();
        int start = 0;
        int next;
        while ((next = text.indexOf("\uD83E\uDD85", start)) >= 0) {
            result.append(Component.literal(text.substring(start, next)));
            result.append(Component.literal("\uD83E\uDD85").withStyle(style -> style.withFont(BADGE_FONT)));
            start = next + 2;
        }
        return result.append(Component.literal(text.substring(start)));
    }
}

package de.polskalauncher.mixin;

import de.polskalauncher.FourModsConfig;
import net.minecraft.client.Minecraft;
import net.minecraft.client.model.geom.ModelPart;
import net.minecraft.client.model.player.PlayerModel;
import net.minecraft.client.renderer.entity.state.AvatarRenderState;
import net.minecraft.world.entity.HumanoidArm;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = PlayerModel.class, remap = false)
public abstract class PlayerModelMixin {
    @Inject(method = "setupAnim(Lnet/minecraft/client/renderer/entity/state/AvatarRenderState;)V",
            at = @At("TAIL"), remap = false)
    private void polska$applyEmote(AvatarRenderState state, CallbackInfo callback) {
        var local = Minecraft.getInstance().player;
        if (local == null || state.id != local.getId()) return;

        String emote = FourModsConfig.get().choice("cosmetics-emote");
        float time = state.ageInTicks;
        PlayerModel model = (PlayerModel) (Object) this;
        ModelPart rightArm = model.getArm(HumanoidArm.RIGHT);
        ModelPart leftArm = model.getArm(HumanoidArm.LEFT);
        if ("Dance".equals(emote)) {
            float beat = (float) Math.sin(time * 0.22f);
            float opposite = (float) Math.sin(time * 0.22f + Math.PI);
            rightArm.xRot = -0.65f + beat * 0.32f;
            leftArm.xRot = -0.65f + opposite * 0.32f;
            rightArm.zRot = -1.15f + beat * 0.35f;
            leftArm.zRot = 1.15f + opposite * 0.35f;
        } else if ("Wave".equals(emote)) {
            rightArm.xRot = -1.55f;
            rightArm.zRot = -2.55f;
            rightArm.yRot = (float) Math.sin(time * 0.34f) * 0.32f;
        }
    }
}

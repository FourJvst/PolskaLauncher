package de.polskalauncher.mixin;

import com.mojang.blaze3d.vertex.PoseStack;
import de.polskalauncher.ClientSettings;
import net.minecraft.client.renderer.GameRenderer;
import net.minecraft.client.renderer.state.level.CameraRenderState;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value = GameRenderer.class, remap = false)
public abstract class GameRendererMixin {
    @Inject(method = "bobHurt(Lnet/minecraft/client/renderer/state/level/CameraRenderState;Lcom/mojang/blaze3d/vertex/PoseStack;)V",
            at = @At("HEAD"), cancellable = true, remap = false)
    private void polska$hurtCam(CameraRenderState camera, PoseStack pose, CallbackInfo callback) {
        if (!ClientSettings.get().hurtCam) callback.cancel();
    }
}

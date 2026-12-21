package de.polskalauncher.mixin;

import de.polskalauncher.ClientSettings;
import java.awt.Color;
import net.minecraft.client.renderer.LevelRenderer;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.ModifyVariable;

@Mixin(value = LevelRenderer.class, remap = false)
public abstract class LevelRendererMixin {
    @ModifyVariable(method = "submitHitOutline(Lcom/mojang/blaze3d/vertex/PoseStack;Lnet/minecraft/client/renderer/SubmitNodeCollector;Lnet/minecraft/client/renderer/rendertype/RenderType;Lnet/minecraft/client/renderer/state/level/BlockOutlineRenderState;IFZ)V",
            at = @At("HEAD"), argsOnly = true, ordinal = 0, remap = false)
    private int polska$outlineColor(int color) {
        if (!ClientSettings.get().blockOverlay) return color;
        float hue = (System.currentTimeMillis() % 6000L) / 6000.0f;
        return 0xFF000000 | (Color.HSBtoRGB(hue, 0.8f, 1.0f) & 0x00FFFFFF);
    }
}

package de.polskalauncher.mixin;

import com.mojang.blaze3d.platform.InputConstants;
import de.polskalauncher.ClientSettings;
import de.polskalauncher.FourModsConfig;
import de.polskalauncher.SmoothAnimation;
import net.minecraft.client.Camera;
import net.minecraft.client.Minecraft;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;
import org.lwjgl.sdl.SDLScancode;

@Mixin(value = Camera.class, remap = false)
public abstract class CameraMixin {
    @Unique
    private final SmoothAnimation polska$zoomAnimation = new SmoothAnimation(1.0f, 180_000_000L);

    @Inject(method = "calculateFov(F)F", at = @At("RETURN"), cancellable = true, remap = false)
    private void polska$zoom(float delta, CallbackInfoReturnable<Float> callback) {
        Minecraft client = Minecraft.getInstance();
        boolean zooming = ClientSettings.get().zoom && client.player != null && client.gui.screen() == null &&
                client.isWindowActive() && InputConstants.isKeyDown(SDLScancode.SDL_SCANCODE_C);
        FourModsConfig config = FourModsConfig.get();
        float target = zooming ? (float) config.slider("zoom") : 1.0f;
        float zoom = config.choice("zoom").equals("Instant")
                ? target : polska$zoomAnimation.update(target, System.nanoTime());
        callback.setReturnValue(callback.getReturnValueF() * zoom);
    }
}

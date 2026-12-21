package de.polskalauncher.mixin;

import com.mojang.blaze3d.platform.NativeImage;
import de.polskalauncher.ScreenshotClipboard;
import java.util.function.Consumer;
import java.util.Optional;
import net.minecraft.ChatFormatting;
import net.minecraft.client.Screenshot;
import net.minecraft.network.chat.ClickEvent;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.Identifier;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Redirect;

@Mixin(value = Screenshot.class, remap = false)
public abstract class ScreenshotClipboardMixin {
    public static final Identifier COPY_ACTION =
            Identifier.fromNamespaceAndPath("polskalauncher", "copy_screenshot");

    @Redirect(
            method = "takeScreenshot(Lcom/mojang/blaze3d/pipeline/RenderTarget;ILjava/util/function/Consumer;)V",
            at = @At(value = "INVOKE",
                    target = "Ljava/util/function/Consumer;accept(Ljava/lang/Object;)V"),
            remap = false)
    private static void fourmods$copyScreenshotBeforeSaving(
            Consumer<NativeImage> callback, Object image) {
        NativeImage screenshot = (NativeImage) image;
        ScreenshotClipboard.store(screenshot);
        callback.accept(screenshot);
    }

    @Redirect(
            method = "lambda$grab$2(Ljava/io/File;Ljava/lang/String;Ljava/util/function/Consumer;Lcom/mojang/blaze3d/platform/NativeImage;)V",
            at = @At(value = "INVOKE",
                    target = "Ljava/util/function/Consumer;accept(Ljava/lang/Object;)V"),
            remap = false)
    private static void fourmods$appendCopyAction(
            Consumer<Component> callback, Object message) {
        Component copy = Component.literal(" [Copy]")
                .withStyle(style -> style.withColor(ChatFormatting.AQUA)
                        .withClickEvent(new ClickEvent.Custom(COPY_ACTION, Optional.empty())));
        callback.accept(((Component) message).copy().append(copy));
    }
}

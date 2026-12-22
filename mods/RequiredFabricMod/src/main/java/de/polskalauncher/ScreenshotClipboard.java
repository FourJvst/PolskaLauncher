package de.polskalauncher;

import com.mojang.logging.LogUtils;
import com.mojang.blaze3d.platform.NativeImage;
import java.awt.HeadlessException;
import java.awt.Image;
import java.awt.Toolkit;
import java.awt.datatransfer.DataFlavor;
import java.awt.datatransfer.Transferable;
import java.awt.datatransfer.UnsupportedFlavorException;
import java.awt.image.BufferedImage;
import java.io.IOException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import net.minecraft.resources.Identifier;
import org.slf4j.Logger;

public final class ScreenshotClipboard {
    private static final Logger LOGGER = LogUtils.getLogger();
    public static final Identifier COPY_ACTION =
            Identifier.fromNamespaceAndPath("polskalauncher", "copy_screenshot");
    private static final ExecutorService CLIPBOARD_WORKER = Executors.newSingleThreadExecutor(task -> {
        Thread thread = new Thread(task, "ZeroClient-Screenshot-Clipboard");
        thread.setDaemon(true);
        return thread;
    });
    private static volatile BufferedImage latest;

    private ScreenshotClipboard() {}

    public static void store(NativeImage screenshot) {
        try {
            BufferedImage image = toBufferedImage(screenshot);
            latest = image;
        } catch (RuntimeException exception) {
            LOGGER.warn("Minecraft-Screenshot konnte nicht für die Zwischenablage vorbereitet werden", exception);
        }
    }

    public static boolean copyLatest() {
        BufferedImage image = latest;
        if (image == null) return false;
        CLIPBOARD_WORKER.execute(() -> publish(image));
        return true;
    }

    static BufferedImage toBufferedImage(NativeImage screenshot) {
        int width = screenshot.getWidth();
        int height = screenshot.getHeight();
        int[] pixels = screenshot.makePixelArray();
        BufferedImage image = new BufferedImage(width, height, BufferedImage.TYPE_INT_ARGB);
        image.setRGB(0, 0, width, height, pixels, 0, width);
        return image;
    }

    private static void publish(BufferedImage image) {
        try {
            Toolkit.getDefaultToolkit().getSystemClipboard()
                    .setContents(new ImageTransferable(image), null);
        } catch (IllegalStateException | HeadlessException | SecurityException | IllegalArgumentException exception) {
            LOGGER.warn("Minecraft-Screenshot konnte nicht in die Zwischenablage kopiert werden", exception);
        }
    }

    private record ImageTransferable(Image image) implements Transferable {
        @Override
        public DataFlavor[] getTransferDataFlavors() {
            return new DataFlavor[] { DataFlavor.imageFlavor };
        }

        @Override
        public boolean isDataFlavorSupported(DataFlavor flavor) {
            return DataFlavor.imageFlavor.equals(flavor);
        }

        @Override
        public Object getTransferData(DataFlavor flavor) throws UnsupportedFlavorException, IOException {
            if (!isDataFlavorSupported(flavor)) throw new UnsupportedFlavorException(flavor);
            return image;
        }
    }
}

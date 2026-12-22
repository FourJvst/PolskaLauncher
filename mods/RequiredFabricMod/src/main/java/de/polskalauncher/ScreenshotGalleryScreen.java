package de.polskalauncher;

import com.mojang.blaze3d.platform.InputConstants;
import com.mojang.blaze3d.platform.NativeImage;
import com.mojang.logging.LogUtils;
import java.awt.image.BufferedImage;
import java.io.IOException;
import java.nio.file.Path;
import java.time.Instant;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.CompletionException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.client.renderer.texture.DynamicTexture;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.Identifier;
import org.slf4j.Logger;

public final class ScreenshotGalleryScreen extends Screen {
    private static final Logger LOGGER = LogUtils.getLogger();
    private static final int ITEMS_PER_PAGE = 6;
    private static final DateTimeFormatter DATE_FORMAT =
            DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm").withZone(ZoneId.systemDefault());
    private static final ExecutorService IMAGE_WORKER = Executors.newSingleThreadExecutor(task -> {
        Thread thread = new Thread(task, "ZERO CLIENT screenshot thumbnails");
        thread.setDaemon(true);
        return thread;
    });

    private final Screen parent;
    private final Path screenshotDirectory;
    private final Map<Path, Identifier> textures = new HashMap<>();
    private List<ScreenshotGallery.ScreenshotFile> screenshots = List.of();
    private List<LoadedImage> loadedImages = List.of();
    private long loadGeneration;
    private int page;
    private boolean loading;
    private String error;

    public ScreenshotGalleryScreen(Screen parent) {
        super(Component.literal("ZERO CLIENT - Screenshot-Galerie"));
        this.parent = parent;
        screenshotDirectory = Minecraft.getInstance().gameDirectory.toPath().resolve("screenshots");
    }

    @Override
    protected void init() {
        releaseTextures();
        page = 0;
        refresh();
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.fill(0, 0, width, height, 0xD007040C);

        int panelWidth = Math.min(960, width - 32);
        int panelHeight = Math.min(590, height - 24);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, 0xFFB36CFF);
        graphics.text(font, "Screenshot-Galerie", left + 20, top + 17, 0xFFF4F0FA);
        graphics.text(font, "Neueste Screenshots aus diesem Spielprofil", left + 20, top + 39, 0xFFAAA2B8);

        int gridX = left + 18;
        int gridY = top + 68;
        int gridWidth = panelWidth - 36;
        int gridHeight = panelHeight - 124;
        int gapX = 12;
        int gapY = 12;
        int tileWidth = (gridWidth - gapX * 2) / 3;
        int tileHeight = (gridHeight - gapY) / 2;
        int start = page * ITEMS_PER_PAGE;
        for (int index = 0; index < ITEMS_PER_PAGE; index++) {
            int screenshotIndex = start + index;
            if (screenshotIndex >= screenshots.size()) break;
            int x = gridX + (index % 3) * (tileWidth + gapX);
            int y = gridY + (index / 3) * (tileHeight + gapY);
            drawTile(graphics, screenshots.get(screenshotIndex), x, y, tileWidth, tileHeight);
        }

        if (error != null) {
            graphics.centeredText(font, error, width / 2, top + panelHeight / 2, 0xFFFF7777);
        } else if (loading) {
            graphics.centeredText(font, "Screenshots werden geladen ...", width / 2, top + panelHeight / 2,
                    0xFFF4F0FA);
        } else if (screenshots.isEmpty()) {
            graphics.centeredText(font, "Noch keine Screenshots in diesem Profil.", width / 2,
                    top + panelHeight / 2, 0xFFAAA2B8);
        }

        int controlsY = top + panelHeight - 38;
        drawControl(graphics, left + 18, controlsY, 96, "← Zurück", mouseX, mouseY);
        String pageText = "Seite " + (page + 1) + " / " + pageCount();
        graphics.centeredText(font, pageText, left + panelWidth / 2, controlsY + 9, 0xFFAAA2B8);
        drawControl(graphics, left + panelWidth - 220, controlsY, 96, "Weiter →", mouseX, mouseY);
        drawControl(graphics, left + panelWidth - 112, controlsY, 94, "Aktualisieren", mouseX, mouseY);
        if (error != null)
            graphics.centeredText(font, "Prüfe den screenshots-Ordner des Profils.", width / 2, top + panelHeight - 58,
                    0xFFAAA2B8);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(960, width - 32);
        int panelHeight = Math.min(590, height - 24);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int controlsY = top + panelHeight - 38;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        if (inside(mouseX, mouseY, left + 18, controlsY, 96, 26)) {
            if (page > 0) {
                page--;
                loadPage();
            }
            return true;
        }
        if (inside(mouseX, mouseY, left + panelWidth - 220, controlsY, 96, 26)) {
            if (page + 1 < pageCount()) {
                page++;
                loadPage();
            }
            return true;
        }
        if (inside(mouseX, mouseY, left + panelWidth - 112, controlsY, 94, 26)) {
            page = 0;
            refresh();
            return true;
        }
        return true;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == com.mojang.blaze3d.platform.InputConstants.KEY_ESCAPE) {
            onClose();
            return true;
        }
        return super.keyPressed(event);
    }

    @Override
    public void onClose() {
        loadGeneration++;
        releaseTextures();
        minecraft.gui.setScreen(parent);
    }

    private void refresh() {
        long generation = ++loadGeneration;
        loading = true;
        error = null;
        screenshots = List.of();
        loadedImages = List.of();
        IMAGE_WORKER.submit(() -> {
            try {
                List<ScreenshotGallery.ScreenshotFile> files = ScreenshotGallery.list(screenshotDirectory);
                minecraft.execute(() -> {
                    if (generation != loadGeneration) return;
                    screenshots = files;
                    loading = false;
                    if (!screenshots.isEmpty()) loadPage();
                });
            } catch (IOException | SecurityException exception) {
                LOGGER.error("ZERO CLIENT-Screenshot-Galerie konnte nicht gelesen werden", exception);
                minecraft.execute(() -> {
                    if (generation != loadGeneration) return;
                    loading = false;
                    error = "Screenshots konnten nicht gelesen werden: " + message(exception);
                });
            } catch (RuntimeException exception) {
                LOGGER.error("ZERO CLIENT-Screenshot-Galerie ist unerwartet fehlgeschlagen", exception);
                minecraft.execute(() -> {
                    if (generation != loadGeneration) return;
                    loading = false;
                    error = "Screenshots konnten nicht gelesen werden: " + message(exception);
                });
            }
        });
    }

    private void loadPage() {
        releaseTextures();
        loadedImages = List.of();
        loading = true;
        error = null;
        long generation = ++loadGeneration;
        int start = page * ITEMS_PER_PAGE;
        List<ScreenshotGallery.ScreenshotFile> files =
                List.copyOf(screenshots.subList(start, Math.min(start + ITEMS_PER_PAGE, screenshots.size())));
        IMAGE_WORKER.submit(() -> {
            List<LoadedImage> result = new ArrayList<>();
            for (ScreenshotGallery.ScreenshotFile file : files) {
                try {
                    result.add(new LoadedImage(file, ScreenshotGallery.loadThumbnail(file), null));
                } catch (IOException exception) {
                    LOGGER.warn("Screenshot-Vorschau konnte nicht geladen werden: {}", file.path(), exception);
                    result.add(new LoadedImage(file, null, message(exception)));
                } catch (RuntimeException exception) {
                    LOGGER.error("Screenshot-Vorschau konnte nicht verarbeitet werden: {}", file.path(), exception);
                    result.add(new LoadedImage(file, null, message(exception)));
                }
            }
            minecraft.execute(() -> {
                if (generation != loadGeneration) return;
                loading = false;
                loadedImages = List.copyOf(result);
                registerTextures();
            });
        });
    }

    private void registerTextures() {
        for (LoadedImage image : loadedImages) {
            if (image.image() == null) continue;
            Identifier id = Identifier.fromNamespaceAndPath("polskalauncher",
                    "screenshot_gallery_" + UUID.randomUUID().toString().replace("-", ""));
            NativeImage nativeImage = null;
            try {
                nativeImage = toNativeImage(image.image());
                DynamicTexture texture = new DynamicTexture(() -> image.file().path().getFileName().toString(),
                        nativeImage);
                minecraft.getTextureManager().register(id, texture);
                textures.put(image.file().path(), id);
            } catch (RuntimeException exception) {
                if (nativeImage != null) nativeImage.close();
                LOGGER.error("Screenshot-Vorschau konnte nicht als Textur geladen werden: {}", image.file().path(),
                        exception);
                error = "Eine Screenshot-Vorschau konnte nicht angezeigt werden.";
            }
        }
    }

    private void drawTile(GuiGraphicsExtractor graphics, ScreenshotGallery.ScreenshotFile screenshot, int x, int y,
                          int tileWidth, int tileHeight) {
        graphics.fill(x, y, x + tileWidth, y + tileHeight, 0xFF211B2B);
        graphics.fill(x, y, x + tileWidth, y + 1, 0x805B3C78);
        LoadedImage loaded = loadedImages.stream()
                .filter(item -> item.file().path().equals(screenshot.path()))
                .findFirst().orElse(null);
        Identifier texture = textures.get(screenshot.path());
        int availableWidth = tileWidth - 16;
        int availableHeight = tileHeight - 52;
        if (texture != null) {
            double scale = Math.min((double) availableWidth / ScreenshotGallery.THUMBNAIL_WIDTH,
                    (double) availableHeight / ScreenshotGallery.THUMBNAIL_HEIGHT);
            int imageWidth = Math.max(1, (int) Math.round(ScreenshotGallery.THUMBNAIL_WIDTH * scale));
            int imageHeight = Math.max(1, (int) Math.round(ScreenshotGallery.THUMBNAIL_HEIGHT * scale));
            int imageX = x + (tileWidth - imageWidth) / 2;
            int imageY = y + 8 + Math.max(0, (availableHeight - imageHeight) / 2);
            graphics.blit(texture, imageX, imageY, imageWidth, imageHeight, 0, 0, 1, 1);
        } else if (loaded != null && loaded.error() != null) {
            graphics.centeredText(font, "Vorschau nicht verfügbar", x + tileWidth / 2, y + tileHeight / 2 - 4,
                    0xFFFF7777);
        } else if (loading) {
            graphics.centeredText(font, "Lädt ...", x + tileWidth / 2, y + tileHeight / 2 - 4, 0xFFAAA2B8);
        }
        String fileName = trim(screenshot.path().getFileName().toString(), tileWidth - 16);
        graphics.text(font, fileName, x + 8, y + tileHeight - 34, 0xFFF4F0FA);
        String modified = DATE_FORMAT.format(Instant.ofEpochMilli(screenshot.modifiedAt().toMillis()));
        graphics.text(font, modified, x + 8, y + tileHeight - 20, 0xFFAAA2B8);
    }

    private void drawControl(GuiGraphicsExtractor graphics, int x, int y, int controlWidth, String text,
                             int mouseX, int mouseY) {
        boolean hovered = inside(mouseX, mouseY, x, y, controlWidth, 26);
        graphics.fill(x, y, x + controlWidth, y + 26, hovered ? 0xFF49325F : 0xFF30213E);
        graphics.text(font, text, x + 8, y + 9, 0xFFF4F0FA);
    }

    private void releaseTextures() {
        for (Identifier texture : textures.values()) minecraft.getTextureManager().release(texture);
        textures.clear();
    }

    private int pageCount() {
        return Math.max(1, (screenshots.size() + ITEMS_PER_PAGE - 1) / ITEMS_PER_PAGE);
    }

    private static NativeImage toNativeImage(BufferedImage image) {
        NativeImage nativeImage = new NativeImage(NativeImage.Format.RGBA, image.getWidth(), image.getHeight(), false);
        try {
            for (int y = 0; y < image.getHeight(); y++)
                for (int x = 0; x < image.getWidth(); x++)
                    nativeImage.setPixel(x, y, image.getRGB(x, y));
            return nativeImage;
        } catch (RuntimeException exception) {
            nativeImage.close();
            throw exception;
        }
    }

    private String trim(String text, int maxWidth) {
        while (font.width(text) > maxWidth && text.length() > 4)
            text = text.substring(0, text.length() - 4) + "...";
        return text;
    }

    private static String message(Throwable exception) {
        Throwable cause = exception;
        while (cause instanceof CompletionException && cause.getCause() != null) cause = cause.getCause();
        return cause.getMessage() == null ? cause.getClass().getSimpleName() : cause.getMessage();
    }

    private static boolean inside(int x, int y, int left, int top, int boxWidth, int boxHeight) {
        return x >= left && x <= left + boxWidth && y >= top && y <= top + boxHeight;
    }

    private record LoadedImage(ScreenshotGallery.ScreenshotFile file, BufferedImage image, String error) {
    }
}

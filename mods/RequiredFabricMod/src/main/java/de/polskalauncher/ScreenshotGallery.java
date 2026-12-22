package de.polskalauncher;

import java.awt.Color;
import java.awt.Graphics2D;
import java.awt.RenderingHints;
import java.awt.image.BufferedImage;
import java.io.FilterInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.DirectoryStream;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.nio.file.StandardOpenOption;
import java.nio.file.attribute.FileTime;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.Locale;
import javax.imageio.ImageIO;
import javax.imageio.ImageReader;
import javax.imageio.stream.ImageInputStream;

public final class ScreenshotGallery {
    public static final int THUMBNAIL_WIDTH = 320;
    public static final int THUMBNAIL_HEIGHT = 180;
    private static final long MAX_FILE_BYTES = 32L * 1024 * 1024;
    private static final long MAX_PIXELS = 16_000_000L;
    private static final int MAX_DIMENSION = 8192;
    private static final int MAX_SCREENSHOTS = 120;

    private ScreenshotGallery() {
    }

    public static List<ScreenshotFile> list(Path screenshotDirectory) throws IOException {
        if (Files.notExists(screenshotDirectory, LinkOption.NOFOLLOW_LINKS)) return List.of();
        if (!Files.isDirectory(screenshotDirectory, LinkOption.NOFOLLOW_LINKS))
            throw new IOException("Der Screenshot-Pfad ist kein Verzeichnis.");

        List<ScreenshotFile> screenshots = new ArrayList<>();
        try (DirectoryStream<Path> entries = Files.newDirectoryStream(screenshotDirectory)) {
            for (Path entry : entries) {
                if (!entry.getFileName().toString().toLowerCase(Locale.ROOT).endsWith(".png") ||
                        !Files.isRegularFile(entry, LinkOption.NOFOLLOW_LINKS))
                    continue;
                screenshots.add(new ScreenshotFile(entry, Files.getLastModifiedTime(entry, LinkOption.NOFOLLOW_LINKS)));
            }
        }
        screenshots.sort(Comparator.comparing(ScreenshotFile::modifiedAt).reversed());
        if (screenshots.size() > MAX_SCREENSHOTS)
            screenshots = new ArrayList<>(screenshots.subList(0, MAX_SCREENSHOTS));
        return List.copyOf(screenshots);
    }

    public static BufferedImage loadThumbnail(ScreenshotFile screenshot) throws IOException {
        Path file = screenshot.path();
        if (!file.getFileName().toString().toLowerCase(Locale.ROOT).endsWith(".png") ||
                !Files.isRegularFile(file, LinkOption.NOFOLLOW_LINKS))
            throw new IOException("Die Screenshot-Datei ist nicht verfügbar.");
        long fileSize = Files.size(file);
        if (fileSize <= 0 || fileSize > MAX_FILE_BYTES)
            throw new IOException("Die Screenshot-Datei ist leer oder überschreitet 32 MB.");

        try (InputStream input = new LimitedInputStream(
                Files.newInputStream(file, StandardOpenOption.READ, LinkOption.NOFOLLOW_LINKS), MAX_FILE_BYTES);
             ImageInputStream imageInput = ImageIO.createImageInputStream(input)) {
            if (imageInput == null) throw new IOException("Das Screenshot-Bild kann nicht gelesen werden.");
            var readers = ImageIO.getImageReaders(imageInput);
            if (!readers.hasNext()) throw new IOException("Die Datei enthält kein lesbares Bild.");
            ImageReader reader = readers.next();
            try {
                reader.setInput(imageInput, true, true);
                int width = reader.getWidth(0);
                int height = reader.getHeight(0);
                if (width <= 0 || height <= 0 || width > MAX_DIMENSION || height > MAX_DIMENSION ||
                        (long) width * height > MAX_PIXELS)
                    throw new IOException("Die Screenshot-Auflösung wird aus Sicherheitsgründen nicht unterstützt.");
                BufferedImage source = reader.read(0);
                if (source == null) throw new IOException("Das Screenshot-Bild konnte nicht dekodiert werden.");
                try {
                    return scale(source);
                } finally {
                    source.flush();
                }
            } finally {
                reader.dispose();
            }
        }
    }

    private static BufferedImage scale(BufferedImage source) {
        BufferedImage thumbnail = new BufferedImage(THUMBNAIL_WIDTH, THUMBNAIL_HEIGHT, BufferedImage.TYPE_INT_ARGB);
        Graphics2D graphics = thumbnail.createGraphics();
        try {
            graphics.setColor(new Color(15, 11, 21));
            graphics.fillRect(0, 0, THUMBNAIL_WIDTH, THUMBNAIL_HEIGHT);
            graphics.setRenderingHint(RenderingHints.KEY_INTERPOLATION, RenderingHints.VALUE_INTERPOLATION_BILINEAR);
            double scale = Math.min((double) THUMBNAIL_WIDTH / source.getWidth(),
                    (double) THUMBNAIL_HEIGHT / source.getHeight());
            int width = Math.max(1, (int) Math.round(source.getWidth() * scale));
            int height = Math.max(1, (int) Math.round(source.getHeight() * scale));
            int x = (THUMBNAIL_WIDTH - width) / 2;
            int y = (THUMBNAIL_HEIGHT - height) / 2;
            graphics.drawImage(source, x, y, width, height, null);
        } finally {
            graphics.dispose();
        }
        return thumbnail;
    }

    public record ScreenshotFile(Path path, FileTime modifiedAt) {
    }

    private static final class LimitedInputStream extends FilterInputStream {
        private long remaining;

        private LimitedInputStream(InputStream input, long limit) {
            super(input);
            remaining = limit;
        }

        @Override
        public int read() throws IOException {
            if (remaining == 0) {
                if (in.read() == -1) return -1;
                throw new IOException("Die Screenshot-Datei überschreitet 32 MB.");
            }
            int value = in.read();
            if (value != -1) remaining--;
            return value;
        }

        @Override
        public int read(byte[] bytes, int offset, int length) throws IOException {
            if (length == 0) return 0;
            if (remaining == 0) {
                if (in.read() == -1) return -1;
                throw new IOException("Die Screenshot-Datei überschreitet 32 MB.");
            }
            int count = in.read(bytes, offset, (int) Math.min(length, remaining));
            if (count > 0) remaining -= count;
            return count;
        }

        @Override
        public long skip(long count) throws IOException {
            long skipped = in.skip(Math.min(Math.max(0, count), remaining));
            remaining -= skipped;
            return skipped;
        }
    }
}

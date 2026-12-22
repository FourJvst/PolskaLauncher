package de.polskalauncher;

import com.mojang.logging.LogUtils;
import java.io.IOException;
import java.io.Reader;
import java.io.Writer;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.Properties;
import net.minecraft.client.Minecraft;
import org.slf4j.Logger;

public final class ClientSettings {
    private static final Logger LOGGER = LogUtils.getLogger();
    private static ClientSettings instance;
    public boolean zoom = true;
    public boolean smoothChat = true;
    public boolean hurtCam = false;
    public boolean fps = true;
    public boolean showPlaytime = true;
    public boolean chatNotificationSound = true;
    public boolean blockOverlay = false;
    public boolean personalNametag = false;
    public String nametag = "";
    public String error;
    private boolean loadFailed;

    public static ClientSettings get() {
        if (instance == null) {
            instance = new ClientSettings();
            instance.load();
        }
        return instance;
    }

    private Path path() {
        return Minecraft.getInstance().gameDirectory.toPath().resolve("config").resolve("polskalauncher-client.properties");
    }

    private void load() {
        Path path = path();
        if (!Files.exists(path)) return;
        Properties properties = new Properties();
        try (Reader reader = Files.newBufferedReader(path, StandardCharsets.UTF_8)) {
            properties.load(reader);
            boolean loadedZoom = booleanValue(properties, "zoom", true);
            boolean loadedSmoothChat = booleanValue(properties, "smoothChat", true);
            boolean loadedHurtCam = booleanValue(properties, "hurtCam", false);
            boolean loadedFps = booleanValue(properties, "fps", true);
            boolean loadedShowPlaytime = booleanValue(properties, "showPlaytime", true);
            boolean loadedChatNotificationSound = booleanValue(properties, "chatNotificationSound", true);
            boolean loadedBlockOverlay = booleanValue(properties, "blockOverlay", false);
            boolean loadedNametag = booleanValue(properties, "personalNametag", false);
            zoom = loadedZoom;
            smoothChat = loadedSmoothChat;
            hurtCam = loadedHurtCam;
            fps = loadedFps;
            showPlaytime = loadedShowPlaytime;
            chatNotificationSound = loadedChatNotificationSound;
            blockOverlay = loadedBlockOverlay;
            personalNametag = loadedNametag;
            nametag = properties.getProperty("nametag", "");
        } catch (IOException | IllegalArgumentException exception) {
            error = "Einstellungen konnten nicht geladen werden: " + exception.getMessage();
            loadFailed = true;
            LOGGER.error("ZERO CLIENT-Einstellungen konnten nicht geladen werden", exception);
        }
    }

    private static boolean booleanValue(Properties properties, String key, boolean fallback) {
        String value = properties.getProperty(key);
        if (value == null) return fallback;
        if ("true".equals(value)) return true;
        if ("false".equals(value)) return false;
        throw new IllegalArgumentException("Ungültiger Wert für " + key);
    }

    public boolean save() {
        if (loadFailed) return false;
        Properties properties = new Properties();
        properties.setProperty("zoom", Boolean.toString(zoom));
        properties.setProperty("smoothChat", Boolean.toString(smoothChat));
        properties.setProperty("hurtCam", Boolean.toString(hurtCam));
        properties.setProperty("fps", Boolean.toString(fps));
        properties.setProperty("showPlaytime", Boolean.toString(showPlaytime));
        properties.setProperty("chatNotificationSound", Boolean.toString(chatNotificationSound));
        properties.setProperty("blockOverlay", Boolean.toString(blockOverlay));
        properties.setProperty("personalNametag", Boolean.toString(personalNametag));
        properties.setProperty("nametag", nametag);
        Path file = path();
        Path temporary = null;
        try {
            Files.createDirectories(file.getParent());
            temporary = Files.createTempFile(file.getParent(), "polskalauncher-client-", ".tmp");
            try (Writer writer = Files.newBufferedWriter(temporary, StandardCharsets.UTF_8)) {
                properties.store(writer, "ZERO CLIENT client settings");
            }
            Files.move(temporary, file, StandardCopyOption.REPLACE_EXISTING);
            error = null;
            return true;
        } catch (IOException exception) {
            error = "Speichern fehlgeschlagen: " + exception.getMessage();
            LOGGER.error("ZERO CLIENT-Einstellungen konnten nicht gespeichert werden", exception);
            return false;
        } finally {
            if (temporary != null) {
                try {
                    Files.deleteIfExists(temporary);
                } catch (IOException exception) {
                    LOGGER.warn("Temporäre Einstellungsdatei konnte nicht entfernt werden: {}", temporary, exception);
                }
            }
        }
    }
}

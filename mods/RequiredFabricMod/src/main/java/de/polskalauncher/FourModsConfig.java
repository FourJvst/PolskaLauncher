package de.polskalauncher;

import com.mojang.logging.LogUtils;
import java.io.IOException;
import java.io.Reader;
import java.io.Writer;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.List;
import java.util.Properties;
import java.util.Set;
import net.minecraft.client.Minecraft;
import org.slf4j.Logger;

public final class FourModsConfig {
    public static final List<String> CATEGORIES =
            List.of("General", "Combat", "Movement", "Visuals", "Player", "World", "Misc", "Cosmetics", "Settings");

    public record Module(String id, String name, String category, String description, boolean defaultEnabled,
                         String sliderLabel, double minimum, double maximum, double defaultValue,
                         String dropdownLabel, List<String> choices, String defaultChoice) {}

    private static final Logger LOGGER = LogUtils.getLogger();
    private static final Set<String> HUD_ELEMENTS = Set.of("stats", "coordinates");
    private static final List<Module> MODULES = List.of(
            new Module("fps-display", "FPS Display", "General", "FPS-Anzeige im HUD.", true,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("playtime-display", "Spielzeit", "General", "Laufzeit der aktuellen Sitzung im HUD.", true,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("attack-counter", "Attack Counter", "Combat", "Beispielmodul – Verwaltung wird simuliert.", false,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("sprint", "Sprint", "Movement", "Beispielmodul – Verwaltung wird simuliert.", false,
                    null, 0, 0, 0, "Sprint-Modus", List.of("Legit", "Toggle"), "Legit"),
            new Module("fullbright", "Fullbright", "Visuals", "Beispielmodul – Verwaltung wird simuliert.", false,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("zoom", "Zoom", "Visuals", "Zoom-Effekt – Taste C.", true,
                    "Zoom-Stärke", 0.10, 0.80, 0.25, "Zoom-Modus", List.of("Smooth", "Instant"), "Smooth"),
            new Module("coordinates", "Coordinates", "Visuals", "Zeigt deine Block-Koordinaten im HUD.", false,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("crosshair", "Crosshair", "Visuals", "Fadenkreuz – Beispielmodul.", false,
                    "Größe", 2, 12, 6, null, List.of(), null),
            new Module("toggle-sneak", "Toggle Sneak", "Player", "Beispielmodul – Verwaltung wird simuliert.", false,
                    null, 0, 0, 0, "Sneak-Modus", List.of("Toggle", "Hold"), "Toggle"),
            new Module("keystrokes", "Keystrokes", "Player", "Tastenanzeige – Beispielmodul.", false,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("armor-status", "Armor Status", "Player", "Rüstungsanzeige – Beispielmodul.", false,
                    null, 0, 0, 0, null, List.of(), null),
            new Module("weather-display", "Weather Display", "World", "Wetteranzeige – Beispielmodul.", false,
                    null, 0, 0, 0, "Anzeige", List.of("Aktuell", "Kompakt"), "Aktuell"),
            new Module("mod-status", "Mod Status", "Misc", "Status der Beispielmodule.", false,
                    "HUD-Deckkraft", 0.20, 1.0, 0.85, null, List.of(), null),
            new Module("cosmetics-emote", "Tanz-Emote", "Cosmetics",
                    "Wählt eine clientseitige Tanz-Animation für deinen Spieler.", false,
                    null, 0, 0, 0, "Emote", List.of("Off", "Dance", "Wave"), "Off"),
            new Module("cosmetics-cape", "Cape", "Cosmetics",
                    "Aktiviert ein lokales violettes ZERO CLIENT-Cape.", false,
                    null, 0, 0, 0, "Cape", List.of("Off", "Purple"), "Off"));

    private static FourModsConfig instance;
    private final Path path;
    private final Properties values = new Properties();
    private String error;
    private boolean loadFailed;

    public static FourModsConfig get() {
        if (instance == null)
            instance = new FourModsConfig(Minecraft.getInstance().gameDirectory.toPath()
                    .resolve("config").resolve("fourmods.properties"));
        return instance;
    }

    public FourModsConfig(Path path) {
        this.path = path;
        if (Files.exists(path)) {
            try (Reader reader = Files.newBufferedReader(path, StandardCharsets.UTF_8)) {
                values.load(reader);
                validateProperties();
            } catch (IOException | IllegalArgumentException exception) {
                error = "ZeroClient-Einstellungen konnten nicht geladen werden: " + exception.getMessage();
                loadFailed = true;
                LOGGER.error(error, exception);
            }
        }
    }

    public static List<Module> modules() {
        return MODULES;
    }

    public static Module module(String id) {
        return MODULES.stream().filter(module -> module.id().equals(id)).findFirst()
                .orElseThrow(() -> new IllegalArgumentException("Unbekanntes ZeroClient-Modul: " + id));
    }

    public boolean enabled(Module module) {
        if (module.id().equals("zoom")) return ClientSettings.get().zoom;
        if (module.id().equals("fps-display")) return ClientSettings.get().fps;
        if (module.id().equals("playtime-display")) return ClientSettings.get().showPlaytime;
        return booleanValue(key(module, "enabled"), module.defaultEnabled());
    }

    public boolean favorite(Module module) {
        return booleanValue(key(module, "favorite"), false);
    }

    public double hudX(String element) {
        return hudCoordinate(element, "x", defaultHudX(element));
    }

    public double hudY(String element) {
        return hudCoordinate(element, "y", defaultHudY(element));
    }

    public void setHudPosition(String element, double x, double y) {
        requireHudElement(element);
        if (!Double.isFinite(x) || !Double.isFinite(y))
            throw new IllegalArgumentException("HUD-Positionen müssen endliche Zahlen sein.");
        values.setProperty(hudKey(element, "x"), Double.toString(Math.max(0, Math.min(1, x))));
        values.setProperty(hudKey(element, "y"), Double.toString(Math.max(0, Math.min(1, y))));
    }

    public double slider(Module module) {
        if (module.sliderLabel() == null) return 0;
        if (loadFailed) return module.defaultValue();
        try {
            double value = Double.parseDouble(values.getProperty(key(module, "slider"),
                    Double.toString(module.defaultValue())));
            return Double.isFinite(value) ? Math.clamp(value, module.minimum(), module.maximum()) : module.defaultValue();
        } catch (NumberFormatException exception) {
            return module.defaultValue();
        }
    }

    public String choice(Module module) {
        if (loadFailed) return module.defaultChoice();
        String value = values.getProperty(key(module, "choice"), module.defaultChoice());
        return module.choices().contains(value) ? value : module.defaultChoice();
    }

    public String choice(String moduleId) {
        return choice(module(moduleId));
    }

    public boolean favoritesOnly() {
        return booleanValue("ui.favoritesOnly", false);
    }

    public boolean reducedMotion() {
        return booleanValue("ui.reducedMotion", false);
    }

    public double slider(String moduleId) {
        return slider(module(moduleId));
    }

    public void setEnabled(Module module, boolean enabled) {
        if (module.id().equals("zoom")) ClientSettings.get().zoom = enabled;
        else if (module.id().equals("fps-display")) ClientSettings.get().fps = enabled;
        else if (module.id().equals("playtime-display")) ClientSettings.get().showPlaytime = enabled;
        else values.setProperty(key(module, "enabled"), Boolean.toString(enabled));
    }

    public void setFavorite(Module module, boolean favorite) {
        values.setProperty(key(module, "favorite"), Boolean.toString(favorite));
    }

    public void setSlider(Module module, double value) {
        if (module.sliderLabel() == null) return;
        values.setProperty(key(module, "slider"), Double.toString(
                Math.clamp(value, module.minimum(), module.maximum())));
    }

    public void setChoice(Module module, String choice) {
        if (module.choices().contains(choice)) values.setProperty(key(module, "choice"), choice);
    }

    public void setFavoritesOnly(boolean value) {
        values.setProperty("ui.favoritesOnly", Boolean.toString(value));
    }

    public void setReducedMotion(boolean value) {
        values.setProperty("ui.reducedMotion", Boolean.toString(value));
    }

    public String error() {
        return error != null ? error : ClientSettings.get().error;
    }

    public boolean save() {
        if (loadFailed) return false;
        Path temporary = null;
        try {
            Files.createDirectories(path.getParent());
            temporary = Files.createTempFile(path.getParent(), "fourmods-", ".tmp");
            try (Writer writer = Files.newBufferedWriter(temporary, StandardCharsets.UTF_8)) {
                values.store(writer, "ZeroClient settings");
            }
            Files.move(temporary, path, StandardCopyOption.REPLACE_EXISTING);
            error = null;
            return true;
        } catch (IOException exception) {
            error = "ZeroClient-Einstellungen konnten nicht gespeichert werden: " + exception.getMessage();
            LOGGER.error(error, exception);
            return false;
        } finally {
            if (temporary != null) {
                try {
                    Files.deleteIfExists(temporary);
                } catch (IOException exception) {
                    LOGGER.warn("Temporäre ZeroClient-Datei konnte nicht entfernt werden: {}", temporary, exception);
                }
            }
        }
    }

    public void reset() {
        values.clear();
        for (Module module : MODULES) setEnabled(module, module.defaultEnabled());
    }

    private static String key(Module module, String property) {
        return "module." + module.id() + "." + property;
    }

    private boolean booleanValue(String key, boolean fallback) {
        if (loadFailed) return fallback;
        String value = values.getProperty(key);
        if (value == null) return fallback;
        if ("true".equals(value)) return true;
        if ("false".equals(value)) return false;
        throw new IllegalArgumentException("Ungültiger gespeicherter Wert für " + key);
    }

    private void validateProperties() {
        for (Module module : MODULES) {
            if (!module.id().equals("zoom") && !module.id().equals("fps-display") &&
                    !module.id().equals("playtime-display"))
                booleanValue(key(module, "enabled"), module.defaultEnabled());
            booleanValue(key(module, "favorite"), false);
            if (module.sliderLabel() != null && values.containsKey(key(module, "slider"))) {
                double value = Double.parseDouble(values.getProperty(key(module, "slider")));
                if (!Double.isFinite(value))
                    throw new IllegalArgumentException("Ungültiger Slider-Wert für " + module.id());
            }
            if (module.dropdownLabel() != null && !module.choices().contains(
                    values.getProperty(key(module, "choice"), module.defaultChoice())))
                throw new IllegalArgumentException("Ungültige Auswahl für " + module.id());
        }
        for (String element : HUD_ELEMENTS) {
            for (String axis : List.of("x", "y")) {
                String key = hudKey(element, axis);
                if (!values.containsKey(key)) continue;
                double value = Double.parseDouble(values.getProperty(key));
                if (!Double.isFinite(value) || value < 0 || value > 1)
                    throw new IllegalArgumentException("Ungültige HUD-Position für " + element);
            }
        }
        booleanValue("ui.favoritesOnly", false);
        booleanValue("ui.reducedMotion", false);
    }

    private double hudCoordinate(String element, String axis, double fallback) {
        requireHudElement(element);
        if (loadFailed) return fallback;
        try {
            double value = Double.parseDouble(values.getProperty(hudKey(element, axis),
                    Double.toString(fallback)));
            return Double.isFinite(value) ? Math.max(0, Math.min(1, value)) : fallback;
        } catch (NumberFormatException exception) {
            return fallback;
        }
    }

    private static String hudKey(String element, String axis) {
        return "hud." + element + "." + axis;
    }

    private static void requireHudElement(String element) {
        if (!HUD_ELEMENTS.contains(element))
            throw new IllegalArgumentException("Unbekanntes HUD-Element: " + element);
    }

    private static double defaultHudX(String element) {
        requireHudElement(element);
        return 0.02;
    }

    private static double defaultHudY(String element) {
        return switch (element) {
            case "stats" -> 0.02;
            case "coordinates" -> 0.09;
            default -> throw new IllegalArgumentException("Unbekanntes HUD-Element: " + element);
        };
    }
}

package de.polskalauncher;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.TimeUnit;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.input.CharacterEvent;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import com.mojang.blaze3d.platform.InputConstants;

public final class FourModsScreen extends Screen {
    private static final int PURPLE = 0xFFB36CFF;
    private static final int MUTED = 0xFFAAA2B8;
    private static final int WHITE = 0xFFF4F0FA;
    private static final int PANEL = 0xEF15111E;
    private static final int CARD = 0xE91D1828;
    private static final int CARD_HOVER = 0xF1292038;

    private final FourModsConfig config = FourModsConfig.get();
    private final SmoothAnimation opening = new SmoothAnimation(0, 230_000_000L);
    private String category = "General";
    private String search = "";
    private String message;
    private long messageUntil;
    private long categoryChangedAt = System.nanoTime();
    private int scroll;
    private int sliderModule = -1;
    private boolean searchFocused;
    private boolean minimized;
    private boolean closing;

    public FourModsScreen() {
        super(Component.literal("ZeroClient"));
    }

    @Override
    protected void init() {
        opening.update(1, System.nanoTime());
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        long now = System.nanoTime();
        float progress = closing ? opening.update(0, now) :
                config.reducedMotion() ? 1 : opening.update(1, now);
        int alpha = Math.clamp((int) (progress * 221), 0, 221);
        graphics.fill(0, 0, width, height, alpha << 24 | 0x07040C);

        int panelWidth = Math.max(300, Math.min(960, width - 28));
        int panelHeight = minimized ? 62 : Math.max(240, Math.min(640, height - 28));
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2 + Math.round((1 - progress) * 12);
        drawFrame(graphics, left, top, panelWidth, panelHeight, mouseX, mouseY);
        drawHeader(graphics, left, top, panelWidth, mouseX, mouseY);
        if (minimized) return;

        int sidebarWidth = Math.min(174, Math.max(108, panelWidth / 5));
        int headerHeight = 68;
        graphics.fill(left + 1, top + headerHeight, left + sidebarWidth, top + panelHeight - 1, 0xE90E0B15);
        graphics.fill(left + sidebarWidth, top + headerHeight, left + sidebarWidth + 1, top + panelHeight - 1, 0x805B3C78);
        drawCategories(graphics, left, top, sidebarWidth, mouseX, mouseY);
        if (category.equals("Settings") && search.isBlank()) {
            drawSettings(graphics, left + sidebarWidth + 1, top + headerHeight,
                    panelWidth - sidebarWidth - 2, panelHeight - headerHeight, mouseX, mouseY);
        } else {
            drawModules(graphics, left + sidebarWidth + 1, top + headerHeight,
                    panelWidth - sidebarWidth - 2, panelHeight - headerHeight, mouseX, mouseY, now);
        }

        if (config.error() != null) {
            graphics.fill(left + 12, top + panelHeight - 30, left + panelWidth - 12, top + panelHeight - 8, 0xF0441820);
            graphics.text(font, config.error(), left + 20, top + panelHeight - 24, 0xFFFF9DA7);
        } else if (message != null && now < messageUntil) {
            graphics.text(font, message, left + sidebarWidth + 16, top + panelHeight - 21, PURPLE);
        } else {
            graphics.text(font, "F8 · ZeroClient     ESC · Schließen",
                    left + sidebarWidth + 16, top + panelHeight - 21, MUTED);
        }
    }

    private void drawFrame(GuiGraphicsExtractor graphics, int left, int top, int panelWidth,
                           int panelHeight, int mouseX, int mouseY) {
        graphics.fill(left - 4, top - 4, left + panelWidth + 4, top + panelHeight + 4, 0x205E28A8);
        graphics.fill(left - 1, top - 1, left + panelWidth + 1, top + panelHeight + 1, 0xFF7040A6);
        graphics.fill(left, top, left + panelWidth, top + panelHeight, PANEL);
        graphics.fill(left + 1, top + 1, left + panelWidth - 1, top + 3, 0xFFC28AFF);
        graphics.fill(left + 1, top + 1, left + 3, top + panelHeight - 1, 0x805B3C78);
        graphics.fill(left + panelWidth - 3, top + 1, left + panelWidth - 1, top + panelHeight - 1, 0x805B3C78);
    }

    private void drawHeader(GuiGraphicsExtractor graphics, int left, int top, int panelWidth,
                            int mouseX, int mouseY) {
        graphics.fill(left + 1, top + 4, left + panelWidth - 1, top + 68, 0xF015101D);
        graphics.text(font, "✦", left + 20, top + 19, PURPLE);
        graphics.text(font, "ZeroClient", left + 40, top + 14, WHITE);
        graphics.text(font, "CLIENT  ·  1.0.0", left + 41, top + 35, MUTED);

        int closeX = left + panelWidth - 38;
        int minimizeX = left + panelWidth - 68;
        button(graphics, minimizeX, top + 16, 24, 24, minimized ? "□" : "−", mouseX, mouseY);
        button(graphics, closeX, top + 16, 24, 24, "×", mouseX, mouseY);
        int settingsX = left + panelWidth - 102;
        button(graphics, settingsX, top + 16, 28, 24, "⚙", mouseX, mouseY);
        int searchWidth = Math.min(206, Math.max(92, panelWidth - 440));
        int searchX = settingsX - searchWidth - 12;
        graphics.fill(searchX, top + 15, searchX + searchWidth, top + 41,
                searchFocused ? 0xFF30233D : 0xFF211B2B);
        border(graphics, searchX, top + 15, searchWidth, 26, searchFocused ? PURPLE : 0xFF554666);
        String query = search.isEmpty() ? "⌕  Module suchen..." : "⌕  " + search;
        graphics.text(font, trim(query, searchWidth - 14), searchX + 8, top + 23,
                search.isEmpty() ? MUTED : WHITE);
        button(graphics, searchX - 61, top + 15, 54, 26, config.favoritesOnly() ? "★ An" : "☆", mouseX, mouseY);
    }

    private void drawCategories(GuiGraphicsExtractor graphics, int left, int top, int sidebarWidth,
                                int mouseX, int mouseY) {
        graphics.text(font, "NAVIGATION", left + 17, top + 84, MUTED);
        for (int i = 0; i < FourModsConfig.CATEGORIES.size(); i++) {
            String item = FourModsConfig.CATEGORIES.get(i);
            int y = top + 102 + i * 36;
            boolean selected = item.equals(category);
            boolean hovered = inside(mouseX, mouseY, left + 9, y, sidebarWidth - 18, 30);
            if (selected) {
                graphics.fill(left + 9, y, left + sidebarWidth - 9, y + 30, 0xFF30213E);
                graphics.fill(left + 9, y + 3, left + 11, y + 27, PURPLE);
            } else if (hovered) {
                graphics.fill(left + 9, y, left + sidebarWidth - 9, y + 30, 0x502C2239);
            }
            graphics.text(font, categoryIcon(item), left + 20, y + 10, selected ? PURPLE : MUTED);
            graphics.text(font, item, left + 42, y + 10, selected ? WHITE : MUTED);
        }
        graphics.text(font, "EXAMPLE MODULES", left + 17, top + 420, 0xFF81788E);
        graphics.text(font, "Management is simulated", left + 17, top + 436, 0xFF81788E);
    }

    private void drawModules(GuiGraphicsExtractor graphics, int contentX, int contentY, int contentWidth,
                             int contentHeight, int mouseX, int mouseY, long now) {
        int titleOffset = config.reducedMotion() ? 0 :
                (int) ((1 - SmoothAnimation.progress(now - categoryChangedAt, 180_000_000L)) * 8);
        graphics.text(font, search.isBlank() ? category : "Search results",
                contentX + 20 + titleOffset, contentY + 15, WHITE);
        List<FourModsConfig.Module> shown = new ArrayList<>();
        for (FourModsConfig.Module module : FourModsConfig.modules()) {
            if (!search.isBlank()) {
                if (!module.name().toLowerCase().contains(search.toLowerCase()) &&
                        !module.description().toLowerCase().contains(search.toLowerCase())) continue;
            } else if (!module.category().equals(category)) continue;
            if (config.favoritesOnly() && !config.favorite(module)) continue;
            shown.add(module);
        }
        int gridX = contentX + 18;
        int gridY = contentY + 44;
        int gridWidth = Math.max(120, contentWidth - 36);
        int columns = gridWidth >= 500 ? 2 : 1;
        int gap = 12;
        int cardWidth = (gridWidth - gap * (columns - 1)) / columns;
        int cardHeight = 118;
        int rowHeight = cardHeight + 12;
        int rows = (shown.size() + columns - 1) / columns;
        int viewportHeight = Math.max(80, contentHeight - 77);
        int maxScroll = Math.max(0, rows * rowHeight - viewportHeight);
        scroll = Math.clamp(scroll, 0, maxScroll);
        for (int i = 0; i < shown.size(); i++) {
            int column = i % columns;
            int row = i / columns;
            int x = gridX + column * (cardWidth + gap);
            int y = gridY + row * rowHeight - scroll;
            if (y < gridY || y + cardHeight > gridY + viewportHeight) continue;
            drawModule(graphics, shown.get(i), x, y, cardWidth, cardHeight, mouseX, mouseY);
        }
        if (shown.isEmpty()) {
            graphics.centeredText(font, Component.literal("Keine Module gefunden"),
                    contentX + contentWidth / 2, contentY + 100, MUTED);
        } else if (rows > 1 && maxScroll > 0) {
            graphics.text(font, "Mausrad zum Scrollen",
                    contentX + 20, contentY + contentHeight - 42, MUTED);
        }
        if (category.equals("Combat") || category.equals("Misc")) {
            graphics.text(font, "Beispielmodule: Schalter und Einstellungen werden lokal gespeichert.",
                    contentX + 20, contentY + contentHeight - 42, 0xFF9A8BAD);
        }
    }

    private void drawModule(GuiGraphicsExtractor graphics, FourModsConfig.Module module, int x, int y,
                            int cardWidth, int cardHeight, int mouseX, int mouseY) {
        boolean hovered = inside(mouseX, mouseY, x, y, cardWidth, cardHeight);
        graphics.fill(x, y, x + cardWidth, y + cardHeight, hovered ? CARD_HOVER : CARD);
        border(graphics, x, y, cardWidth, cardHeight, hovered ? 0xFF8F5ABB : 0xFF393044);
        graphics.text(font, trim(module.name(), cardWidth - 104), x + 13, y + 12, WHITE);
        graphics.text(font, config.favorite(module) ? "★" : "☆", x + cardWidth - 44, y + 11,
                config.favorite(module) ? PURPLE : MUTED);
        String description = trim(module.description(), cardWidth - 28);
        graphics.text(font, description, x + 13, y + 31, MUTED);

        boolean enabled = config.enabled(module);
        int toggleX = x + cardWidth - 76;
        int toggleY = y + 48;
        graphics.fill(toggleX, toggleY, toggleX + 62, toggleY + 23, enabled ? 0xFF592E7D : 0xFF37323F);
        border(graphics, toggleX, toggleY, 62, 23, enabled ? PURPLE : 0xFF5C5367);
        graphics.text(font, enabled ? "ON" : "OFF", toggleX + 8, toggleY + 7, enabled ? WHITE : MUTED);
        graphics.fill(toggleX + (enabled ? 43 : 5), toggleY + 4, toggleX + (enabled ? 57 : 19), toggleY + 18,
                enabled ? 0xFFE5C8FF : 0xFF92899C);

        if (module.sliderLabel() != null) {
            graphics.text(font, module.sliderLabel(), x + 13, y + 51, MUTED);
            double value = config.slider(module);
            String text = module.id().equals("zoom") ? String.format("%.0f%%", value * 100)
                    : String.format("%.1f", value);
            graphics.text(font, text, x + 13, y + 68, WHITE);
            int trackX = x + 70;
            int trackY = y + 76;
            int trackWidth = Math.max(50, cardWidth - 88);
            graphics.fill(trackX, trackY, trackX + trackWidth, trackY + 4, 0xFF494052);
            double ratio = (value - module.minimum()) / (module.maximum() - module.minimum());
            int thumbX = trackX + (int) (ratio * trackWidth);
            graphics.fill(trackX, trackY, thumbX, trackY + 4, PURPLE);
            graphics.fill(thumbX - 4, trackY - 4, thumbX + 4, trackY + 8, 0xFFE2C2FF);
        }
        if (!module.choices().isEmpty()) {
            graphics.fill(x + 13, y + 88, x + cardWidth - 13, y + 110, 0xFF282231);
            border(graphics, x + 13, y + 88, cardWidth - 26, 22, 0xFF51445F);
            graphics.text(font, module.dropdownLabel() + "  ·  " + config.choice(module) + "  ▾",
                    x + 20, y + 95, WHITE);
        }
    }

    private void drawSettings(GuiGraphicsExtractor graphics, int contentX, int contentY, int contentWidth,
                              int contentHeight, int mouseX, int mouseY) {
        graphics.text(font, "Settings", contentX + 20, contentY + 15, WHITE);
        int x = contentX + 20;
        int y = contentY + 48;
        int cardWidth = contentWidth - 40;
        drawSettingRow(graphics, x, y, cardWidth, "Favorites only",
                "Nur markierte Lieblingsmodule anzeigen.", config.favoritesOnly(), mouseX, mouseY);
        drawSettingRow(graphics, x, y + 62, cardWidth, "Reduced motion",
                "Bewegungen und Übergänge reduzieren.", config.reducedMotion(), mouseX, mouseY);
        int resetY = y + 146;
        graphics.fill(x, resetY, x + cardWidth, resetY + 36, 0xFF30213E);
        border(graphics, x, resetY, cardWidth, 36, 0xFF744A94);
        graphics.text(font, "Reset module settings", x + 12, resetY + 13, WHITE);
        int advancedY = resetY + 48;
        graphics.fill(x, advancedY, x + cardWidth, advancedY + 36, 0xFF211B2B);
        border(graphics, x, advancedY, cardWidth, 36, 0xFF51445F);
        graphics.text(font, "Advanced client options  →", x + 12, advancedY + 13, WHITE);
        graphics.text(font, "Schalter, Slider und Auswahl zurücksetzen", x + 12, advancedY + 45, MUTED);
        graphics.text(font, "Weitere Einträge sind UI-Beispiele ohne Spielmechanik.",
                x, advancedY + 72, 0xFFB1A2C0);
    }

    private void drawSettingRow(GuiGraphicsExtractor graphics, int x, int y, int cardWidth, String name,
                                String description, boolean enabled, int mouseX, int mouseY) {
        graphics.fill(x, y, x + cardWidth, y + 52, CARD);
        border(graphics, x, y, cardWidth, 52, inside(mouseX, mouseY, x, y, cardWidth, 52)
                ? 0xFF8F5ABB : 0xFF393044);
        graphics.text(font, name, x + 12, y + 8, WHITE);
        graphics.text(font, description, x + 12, y + 28, MUTED);
        graphics.fill(x + cardWidth - 72, y + 14, x + cardWidth - 12, y + 37,
                enabled ? 0xFF592E7D : 0xFF37323F);
        graphics.text(font, enabled ? "ON" : "OFF", x + cardWidth - 62, y + 21, WHITE);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        double mouseX = event.x();
        double mouseY = event.y();
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT || closing) return false;
        int panelWidth = Math.max(300, Math.min(960, width - 28));
        int panelHeight = minimized ? 62 : Math.max(240, Math.min(640, height - 28));
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        if (!inside((int) mouseX, (int) mouseY, left, top, panelWidth, panelHeight)) {
            searchFocused = false;
            return true;
        }
        if (inside((int) mouseX, (int) mouseY, left + panelWidth - 39, top + 14, 28, 28)) {
            requestClose();
            return true;
        }
        if (inside((int) mouseX, (int) mouseY, left + panelWidth - 69, top + 14, 28, 28)) {
            minimized = !minimized;
            return true;
        }
        if (minimized) {
            minimized = false;
            return true;
        }
        if (inside((int) mouseX, (int) mouseY, left + panelWidth - 105, top + 14, 32, 28)) {
            selectCategory("Settings");
            searchFocused = false;
            return true;
        }
        int searchWidth = Math.min(206, Math.max(92, panelWidth - 440));
        int searchX = left + panelWidth - 102 - searchWidth - 12;
        if (inside((int) mouseX, (int) mouseY, searchX, top + 15, searchWidth, 26)) {
            searchFocused = true;
            return true;
        }
        if (inside((int) mouseX, (int) mouseY, searchX - 61, top + 15, 54, 26)) {
            config.setFavoritesOnly(!config.favoritesOnly());
            saveConfig();
            return true;
        }
        int sidebarWidth = Math.min(174, Math.max(108, panelWidth / 5));
        for (int i = 0; i < FourModsConfig.CATEGORIES.size(); i++) {
            int y = top + 102 + i * 36;
            if (inside((int) mouseX, (int) mouseY, left + 9, y, sidebarWidth - 18, 30)) {
                selectCategory(FourModsConfig.CATEGORIES.get(i));
                searchFocused = false;
                return true;
            }
        }

        int contentX = left + sidebarWidth + 1;
        int contentY = top + 68;
        int contentWidth = panelWidth - sidebarWidth - 2;
        if (category.equals("Settings") && search.isBlank())
            return settingsClick((int) mouseX, (int) mouseY, contentX, contentY, contentWidth);

        List<FourModsConfig.Module> shown = filteredModules();
        int gridX = contentX + 18;
        int gridY = contentY + 44;
        int gridWidth = Math.max(120, contentWidth - 36);
        int columns = gridWidth >= 500 ? 2 : 1;
        int gap = 12;
        int cardWidth = (gridWidth - gap * (columns - 1)) / columns;
        int rowHeight = 130;
        int cardHeight = 118;
        int viewportHeight = Math.max(80, panelHeight - 68 - 77);
        for (int i = 0; i < shown.size(); i++) {
            int x = gridX + (i % columns) * (cardWidth + gap);
            int y = gridY + (i / columns) * rowHeight - scroll;
            if (y < gridY || y + cardHeight > gridY + viewportHeight) continue;
            if (!inside((int) mouseX, (int) mouseY, x, y, cardWidth, cardHeight)) continue;
            FourModsConfig.Module module = shown.get(i);
            int localX = (int) mouseX - x;
            int localY = (int) mouseY - y;
            if (localX >= cardWidth - 54 && localY >= 4 && localY <= 38) {
                config.setFavorite(module, !config.favorite(module));
                saveConfig();
                return true;
            }
            if (localX >= cardWidth - 82 && localY >= 43 && localY <= 75) {
                setEnabled(module, !config.enabled(module));
                return true;
            }
            if (module.sliderLabel() != null && localY >= 70 && localY <= 85) {
                sliderModule = i;
                setSliderAt(module, (int) mouseX, x, cardWidth);
                saveConfig();
                return true;
            }
            if (!module.choices().isEmpty() && localY >= 86 && localY <= 113) {
                int current = module.choices().indexOf(config.choice(module));
                config.setChoice(module, module.choices().get((current + 1) % module.choices().size()));
                saveConfig();
                return true;
            }
            return true;
        }
        searchFocused = false;
        return true;
    }

    private boolean settingsClick(int mouseX, int mouseY, int contentX, int contentY, int contentWidth) {
        int x = contentX + 20;
        int y = contentY + 48;
        int cardWidth = contentWidth - 40;
        if (inside(mouseX, mouseY, x, y, cardWidth, 52)) {
            config.setFavoritesOnly(!config.favoritesOnly());
            saveConfig();
        } else if (inside(mouseX, mouseY, x, y + 62, cardWidth, 52)) {
            config.setReducedMotion(!config.reducedMotion());
            saveConfig();
        } else if (inside(mouseX, mouseY, x, y + 146, cardWidth, 36)) {
            config.reset();
            scroll = 0;
            boolean legacySaved = ClientSettings.get().save();
            if (!legacySaved) showMessage(ClientSettings.get().error);
            else if (saveConfig()) showMessage("Moduleinstellungen zurückgesetzt.");
        } else if (inside(mouseX, mouseY, x, y + 194, cardWidth, 36)) {
            minecraft.gui.setScreen(new ClientModScreen(this));
        }
        return true;
    }

    @Override
    public boolean mouseDragged(MouseButtonEvent event, double dragX, double dragY) {
        double mouseX = event.x();
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT || sliderModule < 0 ||
                (category.equals("Settings") && search.isBlank())) return false;
        List<FourModsConfig.Module> shown = filteredModules();
        if (sliderModule >= shown.size()) return false;
        int panelWidth = Math.max(300, Math.min(960, width - 28));
        int left = (width - panelWidth) / 2;
        int sidebarWidth = Math.min(174, Math.max(108, panelWidth / 5));
        int contentWidth = panelWidth - sidebarWidth - 2;
        int gridWidth = Math.max(120, contentWidth - 36);
        int columns = gridWidth >= 500 ? 2 : 1;
        int cardWidth = (gridWidth - 12 * (columns - 1)) / columns;
        int x = left + sidebarWidth + 1 + 18 + (sliderModule % columns) * (cardWidth + 12);
        setSliderAt(shown.get(sliderModule), (int) mouseX, x, cardWidth);
        return true;
    }

    @Override
    public boolean mouseReleased(MouseButtonEvent event) {
        if (event.button() == InputConstants.MOUSE_BUTTON_LEFT && sliderModule >= 0) {
            sliderModule = -1;
            saveConfig();
            return true;
        }
        return false;
    }

    @Override
    public boolean mouseScrolled(double mouseX, double mouseY, double horizontalAmount, double verticalAmount) {
        if ((category.equals("Settings") && search.isBlank()) || minimized) return false;
        int panelWidth = Math.max(300, Math.min(960, width - 28));
        int panelHeight = Math.max(240, Math.min(640, height - 28));
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int sidebarWidth = Math.min(174, Math.max(108, panelWidth / 5));
        int contentX = left + sidebarWidth + 1;
        int contentY = top + 68;
        if (!inside((int) mouseX, (int) mouseY, contentX, contentY, panelWidth - sidebarWidth, panelHeight - 68))
            return false;
        int gridWidth = Math.max(120, panelWidth - sidebarWidth - 38);
        int columns = gridWidth >= 500 ? 2 : 1;
        int rows = (filteredModules().size() + columns - 1) / columns;
        int viewportHeight = Math.max(80, panelHeight - 68 - 77);
        int maxScroll = Math.max(0, rows * 130 - viewportHeight);
        scroll = Math.clamp(scroll - (int) (verticalAmount * 44), 0, maxScroll);
        return true;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            requestClose();
            return true;
        }
        if (searchFocused) {
            if (event.key() == InputConstants.KEY_BACKSPACE && !search.isEmpty()) {
                search = search.substring(0, search.offsetByCodePoints(search.length(), -1));
                return true;
            }
            if (event.key() == InputConstants.KEY_RETURN) {
                searchFocused = false;
                return true;
            }
        }
        return super.keyPressed(event);
    }

    @Override
    public boolean charTyped(CharacterEvent event) {
        if (searchFocused && event.isAllowedChatCharacter() && search.length() < 36) {
            search += event.codepointAsString();
            scroll = 0;
            return true;
        }
        return super.charTyped(event);
    }

    @Override
    public void onClose() {
        requestClose();
    }

    private void requestClose() {
        if (closing) return;
        closing = true;
        opening.update(0, System.nanoTime());
        java.util.concurrent.CompletableFuture.delayedExecutor(160, TimeUnit.MILLISECONDS).execute(() ->
                Minecraft.getInstance().execute(() -> {
                    if (Minecraft.getInstance().gui.screen() == this)
                        Minecraft.getInstance().gui.setScreen(null);
                }));
    }

    private void selectCategory(String next) {
        if (!category.equals(next)) {
            category = next;
            scroll = 0;
            categoryChangedAt = System.nanoTime();
        }
    }

    private List<FourModsConfig.Module> filteredModules() {
        List<FourModsConfig.Module> shown = new ArrayList<>();
        for (FourModsConfig.Module module : FourModsConfig.modules()) {
            if (!search.isBlank()) {
                if (!module.name().toLowerCase().contains(search.toLowerCase()) &&
                        !module.description().toLowerCase().contains(search.toLowerCase()) &&
                        !module.category().toLowerCase().contains(search.toLowerCase())) continue;
            } else if (!module.category().equals(category)) continue;
            if (config.favoritesOnly() && !config.favorite(module)) continue;
            shown.add(module);
        }
        return shown;
    }

    private void setEnabled(FourModsConfig.Module module, boolean enabled) {
        config.setEnabled(module, enabled);
        boolean legacySaved = (!module.id().equals("zoom") && !module.id().equals("fps-display") &&
                !module.id().equals("playtime-display")) ||
                ClientSettings.get().save();
        if (saveConfig() && legacySaved)
            showMessage(module.name() + (enabled ? " aktiviert." : " deaktiviert."));
        else if (!legacySaved) showMessage(ClientSettings.get().error);
    }

    private boolean saveConfig() {
        if (config.save()) return true;
        showMessage(config.error());
        return false;
    }

    private void setSliderAt(FourModsConfig.Module module, int mouseX, int cardX, int cardWidth) {
        int trackX = cardX + 70;
        int trackWidth = Math.max(50, cardWidth - 88);
        double ratio = Math.clamp((double) (mouseX - trackX) / trackWidth, 0, 1);
        config.setSlider(module, module.minimum() + ratio * (module.maximum() - module.minimum()));
    }

    private void showMessage(String text) {
        message = text;
        messageUntil = System.nanoTime() + TimeUnit.SECONDS.toNanos(3);
    }

    private void button(GuiGraphicsExtractor graphics, int x, int y, int buttonWidth, int buttonHeight,
                        String text, int mouseX, int mouseY) {
        boolean hovered = inside(mouseX, mouseY, x, y, buttonWidth, buttonHeight);
        graphics.fill(x, y, x + buttonWidth, y + buttonHeight,
                hovered ? 0xFF3B2A4D : 0xFF241E2E);
        border(graphics, x, y, buttonWidth, buttonHeight, hovered ? PURPLE : 0xFF51445F);
        graphics.centeredText(font, Component.literal(text), x + buttonWidth / 2,
                y + (buttonHeight - 9) / 2, hovered ? WHITE : MUTED);
    }

    private void border(GuiGraphicsExtractor graphics, int x, int y, int boxWidth, int boxHeight, int color) {
        graphics.fill(x, y, x + boxWidth, y + 1, color);
        graphics.fill(x, y + boxHeight - 1, x + boxWidth, y + boxHeight, color);
        graphics.fill(x, y, x + 1, y + boxHeight, color);
        graphics.fill(x + boxWidth - 1, y, x + boxWidth, y + boxHeight, color);
    }

    private String trim(String text, int maxWidth) {
        if (font.width(text) <= maxWidth) return text;
        String result = text;
        while (!result.isEmpty() && font.width(result + "…") > maxWidth)
            result = result.substring(0, result.length() - 1);
        return result + "…";
    }

    private static boolean inside(int x, int y, int left, int top, int boxWidth, int boxHeight) {
        return x >= left && x < left + boxWidth && y >= top && y < top + boxHeight;
    }

    private static String categoryIcon(String category) {
        return switch (category) {
            case "General" -> "◆";
            case "Combat" -> "⚔";
            case "Movement" -> "➤";
            case "Visuals" -> "◉";
            case "Player" -> "◎";
            case "World" -> "◇";
            case "Misc" -> "✧";
            default -> "⚙";
        };
    }
}

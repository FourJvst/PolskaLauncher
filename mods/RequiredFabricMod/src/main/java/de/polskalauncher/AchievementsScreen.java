package de.polskalauncher;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.network.chat.Component;
import com.mojang.blaze3d.platform.InputConstants;

public final class AchievementsScreen extends Screen {
    private static final int PURPLE = 0xFFB36CFF;
    private static final int WHITE = 0xFFF4F0FA;
    private static final int MUTED = 0xFFAAA2B8;
    private List<Achievement> achievements = List.of();
    private String status = "Achievements werden geladen...";

    public AchievementsScreen() {
        super(Component.literal("ZERO CLIENT Achievements"));
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    protected void init() {
        refresh();
    }

    private void refresh() {
        status = "Achievements werden geladen...";
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.AchievementMetrics metrics = ChatService.get().achievements();
                List<Achievement> loaded = achievementsFor(metrics);
                Minecraft.getInstance().execute(() -> {
                    achievements = loaded;
                    status = "Fortschritt wird mit deinem Minecraft-Konto synchronisiert";
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Achievements nicht erreichbar");
            }
        });
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.fill(0, 0, width, height, 0xDD07040C);
        int panelWidth = Math.min(780, width - 28);
        int panelHeight = Math.min(620, height - 28);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, PURPLE);
        graphics.text(font, "ZERO CLIENT Achievements", left + 22, top + 18, WHITE);
        graphics.text(font, status, left + 22, top + 42, MUTED);

        int rowY = top + 76;
        int visibleRows = Math.max(0, (panelHeight - 122) / 42);
        for (int i = 0; i < achievements.size() && i < visibleRows; i++) {
            Achievement achievement = achievements.get(i);
            int y = rowY + i * 42;
            boolean unlocked = achievement.current() >= achievement.target();
            graphics.fill(left + 18, y, left + panelWidth - 18, y + 36,
                    unlocked ? 0xFF292039 : 0xFF211B2B);
            graphics.text(font, unlocked ? "✓" : "◇", left + 30, y + 13, unlocked ? 0xFF55D98C : PURPLE);
            graphics.text(font, achievement.title(), left + 52, y + 7, WHITE);
            graphics.text(font, achievement.description(), left + 52, y + 21, MUTED);

            int barLeft = left + panelWidth - 270;
            int barWidth = 150;
            int barY = y + 14;
            graphics.fill(barLeft, barY, barLeft + barWidth, barY + 8, 0xFF453A52);
            int progressWidth = (int) (barWidth * Math.min(1.0,
                    (double) achievement.current() / achievement.target()));
            if (progressWidth > 0) graphics.fill(barLeft, barY, barLeft + progressWidth, barY + 8, PURPLE);
            graphics.text(font, achievement.displayProgress(), barLeft + barWidth + 10, y + 13, MUTED);
        }

        int bottomY = top + panelHeight - 36;
        graphics.fill(left + 18, bottomY, left + 150, bottomY + 24, 0xFF39284B);
        graphics.text(font, "Aktualisieren", left + 36, bottomY + 8, WHITE);
        graphics.fill(left + panelWidth - 150, bottomY, left + panelWidth - 18, bottomY + 24, 0xFF272033);
        graphics.text(font, "Zurück", left + panelWidth - 103, bottomY + 8, WHITE);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(780, width - 28);
        int panelHeight = Math.min(620, height - 28);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int bottomY = top + panelHeight - 36;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        if (inside(mouseX, mouseY, left + 18, bottomY, 132, 24)) {
            refresh();
            return true;
        }
        if (inside(mouseX, mouseY, left + panelWidth - 150, bottomY, 132, 24)) {
            minecraft.gui.setScreen(new QuickMenuScreen());
            return true;
        }
        return false;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            minecraft.gui.setScreen(new QuickMenuScreen());
            return true;
        }
        return super.keyPressed(event);
    }

    private static List<Achievement> achievementsFor(ChatService.AchievementMetrics metrics) {
        long playtimeHours = metrics.playtimeSeconds() / 3600;
        List<Achievement> result = new ArrayList<>();
        add(result, "Erste Kontakte", "Füge deinen ersten Freund hinzu", metrics.friendsAdded(), 1);
        add(result, "Beliebt", "Füge 10 Freunde hinzu", metrics.friendsAdded(), 10);
        add(result, "Großer Kreis", "Füge 25 Freunde hinzu", metrics.friendsAdded(), 25);
        add(result, "Erste Nachricht", "Sende deine erste Chat-Nachricht", metrics.messagesSent(), 1);
        add(result, "Vielschreiber", "Sende 100 Chat-Nachrichten", metrics.messagesSent(), 100);
        add(result, "Gesprächsstoff", "Sende 500 Chat-Nachrichten", metrics.messagesSent(), 500);
        add(result, "Gruppenleiter", "Erstelle deine erste Gruppe", metrics.groupsCreated(), 1);
        add(result, "Community-Builder", "Erstelle 5 Gruppen", metrics.groupsCreated(), 5);
        add(result, "Partyhost", "Erstelle deine erste Party", metrics.partiesCreated(), 1);
        add(result, "Langzeitspieler", "Spiele insgesamt 10 Stunden", playtimeHours, 10);
        add(result, "Veteran", "Spiele insgesamt 50 Stunden", playtimeHours, 50);
        return List.copyOf(result);
    }

    private static void add(List<Achievement> target, String title, String description, long current, long goal) {
        target.add(new Achievement(title, description, current, goal,
                Math.min(current, goal) + "/" + goal));
    }

    private static boolean inside(int mouseX, int mouseY, int x, int y, int width, int height) {
        return mouseX >= x && mouseX <= x + width && mouseY >= y && mouseY <= y + height;
    }

    private record Achievement(String title, String description, long current, long target,
                               String displayProgress) {}
}

package de.polskalauncher;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.atomic.AtomicBoolean;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.CharacterEvent;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import net.minecraft.network.chat.Component;
import com.mojang.blaze3d.platform.InputConstants;

public final class GroupChatScreen extends Screen {
    private static final int PURPLE = 0xFFB36CFF;
    private static final int MUTED = 0xFFAAA2B8;
    private static final int WHITE = 0xFFF4F0FA;
    private List<ChatService.Friend> friends = List.of();
    private List<ChatService.Group> groups = List.of();
    private final List<ChatService.GroupMessage> messages = new ArrayList<>();
    private final Set<String> selectedMembers = new HashSet<>();
    private final AtomicBoolean refreshPending = new AtomicBoolean();
    private String selectedGroup;
    private String groupName = "";
    private String chatInput = "";
    private boolean createMode;
    private boolean groupNameFocused;
    private boolean chatInputFocused;
    private long cursor;
    private int tickCount;
    private String status = "Gruppenchat wird verbunden...";

    public GroupChatScreen() {
        super(Component.literal("ZERO CLIENT Gruppen"));
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    protected void init() {
        refresh();
    }

    @Override
    public void removed() {
        ChatService.get().clearActiveConversation();
    }

    @Override
    public void tick() {
        if (++tickCount >= 60) {
            tickCount = 0;
            refresh();
        }
    }

    private void refresh() {
        if (!refreshPending.compareAndSet(false, true)) return;
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.GroupSnapshot snapshot = ChatService.get().groupSnapshot(cursor);
                Minecraft.getInstance().execute(() -> {
                    friends = snapshot.friends();
                    groups = snapshot.groups();
                    for (ChatService.GroupMessage message : snapshot.messages()) {
                        cursor = Math.max(cursor, message.id());
                        if (messages.stream().noneMatch(existing -> existing.id() == message.id()))
                            messages.add(message);
                    }
                    status = "Verbunden";
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Gruppenchat nicht erreichbar");
            } finally {
                refreshPending.set(false);
            }
        });
    }

    @Override
    public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
        super.extractRenderState(graphics, mouseX, mouseY, delta);
        graphics.fill(0, 0, width, height, 0xDD07040C);
        int panelWidth = Math.min(920, width - 28);
        int panelHeight = Math.min(620, height - 28);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int listWidth = 250;
        int listRight = left + 20 + listWidth;
        int chatX = listRight + 24;
        int chatRight = left + panelWidth - 20;
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, PURPLE);
        graphics.text(font, "ZERO CLIENT Gruppen", left + 20, top + 18, WHITE);
        graphics.text(font, status, left + panelWidth - 190, top + 18, MUTED);
        graphics.fill(left + 20, top + 58, listRight, top + panelHeight - 20, 0xFF211B2B);
        graphics.fill(chatX, top + 58, chatRight, top + panelHeight - 20, 0xFF18131F);

        graphics.text(font, createMode ? "FREUNDE AUSWÄHLEN" : "GRUPPEN", left + 34, top + 72, PURPLE);
        graphics.text(font, createMode ? "Zurück" : "+ Neu", listRight - 72, top + 72, PURPLE);
        if (createMode) {
            for (int i = 0; i < friends.size(); i++) {
                ChatService.Friend friend = friends.get(i);
                int y = top + 102 + i * 27;
                graphics.text(font, selectedMembers.contains(friend.uuid()) ? "[x]" : "[ ]",
                        left + 34, y, PURPLE);
                graphics.text(font, friend.username(), left + 66, y, WHITE);
            }
            int bottom = top + panelHeight;
            graphics.fill(left + 28, bottom - 96, listRight - 8, bottom - 64, 0xFF272033);
            graphics.text(font, groupName.isEmpty() ? "Gruppenname..." : groupName,
                    left + 36, bottom - 84, groupName.isEmpty() ? MUTED : WHITE);
            graphics.fill(left + 28, bottom - 56, listRight - 8, bottom - 28, 0xFF39284B);
            graphics.text(font, "Gruppe erstellen", left + 66, bottom - 47, WHITE);
        } else {
            for (int i = 0; i < groups.size(); i++) {
                ChatService.Group group = groups.get(i);
                int y = top + 102 + i * 34;
                if (group.id().equals(selectedGroup))
                    graphics.fill(left + 28, y - 4, listRight - 8, y + 26, 0xFF3A2850);
                graphics.text(font, group.name(), left + 36, y, WHITE);
                if (group.unreadCount() > 0)
                    graphics.text(font, Integer.toString(group.unreadCount()), listRight - 40, y, 0xFFFF9DA7);
            }
        }

        ChatService.Group activeGroup = selectedGroup();
        String title = activeGroup == null ? "Gruppe auswählen" : activeGroup.name();
        graphics.text(font, title, chatX + 14, top + 74, PURPLE);
        if (activeGroup != null) {
            graphics.text(font, activeGroup.members().size() + " Mitglieder", chatX + 14, top + 94, MUTED);
            int partyY = top + 64;
            graphics.fill(chatRight - 210, partyY, chatRight - 110, partyY + 26, 0xFF39284B);
            graphics.text(font, "Party hosten", chatRight - 199, partyY + 9, WHITE);
            graphics.fill(chatRight - 104, partyY, chatRight - 8, partyY + 26, 0xFF39284B);
            graphics.text(font, "Beitreten", chatRight - 94, partyY + 9, WHITE);
        }
        int messageY = top + 126;
        if (activeGroup != null) {
            List<ChatService.GroupMessage> conversationMessages = messages.stream()
                    .filter(message -> message.groupId().equals(selectedGroup))
                    .toList();
            int maxVisibleMessages = Math.max(1, (panelHeight - 220) / 22);
            int firstVisibleMessage = Math.max(0, conversationMessages.size() - maxVisibleMessages);
            for (int i = firstVisibleMessage; i < conversationMessages.size(); i++) {
                ChatService.GroupMessage message = conversationMessages.get(i);
                String line = message.username() + ": " + message.text();
                graphics.text(font, font.plainSubstrByWidth(line, chatRight - chatX - 28),
                        chatX + 14, messageY, WHITE);
                messageY += 22;
            }
        }
        graphics.fill(chatX, top + panelHeight - 72, chatRight, top + panelHeight - 20, 0xFF272033);
        graphics.text(font, chatInput.isEmpty() ? "Nachricht..." : chatInput, chatX + 10,
                top + panelHeight - 55, chatInput.isEmpty() ? MUTED : WHITE);
        graphics.text(font, "Zurück zum Chat", left + 28, top + panelHeight - 10, MUTED);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(920, width - 28);
        int panelHeight = Math.min(620, height - 28);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int listWidth = 250;
        int listRight = left + 20 + listWidth;
        int chatX = listRight + 24;
        int chatRight = left + panelWidth - 20;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();

        if (inside(mouseX, mouseY, left + 20, top + panelHeight - 32, listWidth, 24)) {
            minecraft.gui.setScreen(new FriendChatScreen());
            return true;
        }
        if (inside(mouseX, mouseY, listRight - 82, top + 62, 78, 28)) {
            createMode = !createMode;
            groupNameFocused = false;
            selectedMembers.clear();
            return true;
        }
        if (createMode) {
            for (int i = 0; i < friends.size(); i++) {
                int y = top + 102 + i * 27;
                if (!inside(mouseX, mouseY, left + 28, y - 4, listWidth - 36, 25)) continue;
                String uuid = friends.get(i).uuid();
                if (selectedMembers.contains(uuid)) selectedMembers.remove(uuid);
                else if (selectedMembers.size() < 8) selectedMembers.add(uuid);
                return true;
            }
            if (inside(mouseX, mouseY, left + 28, top + panelHeight - 96, listWidth - 36, 32)) {
                groupNameFocused = true;
                chatInputFocused = false;
                return true;
            }
            if (inside(mouseX, mouseY, left + 28, top + panelHeight - 56, listWidth - 36, 28)) {
                createGroup();
                return true;
            }
            return false;
        }
        for (int i = 0; i < groups.size(); i++) {
            int y = top + 102 + i * 34;
            if (!inside(mouseX, mouseY, left + 28, y - 4, listWidth - 36, 30)) continue;
            String groupId = groups.get(i).id();
            selectedGroup = groupId;
            ChatService.get().setActiveGroup(groupId);
            CompletableFuture.runAsync(() -> {
                try {
                    ChatService.get().markGroupRead(groupId);
                    Minecraft.getInstance().execute(() -> refresh());
                } catch (Exception exception) {
                    Minecraft.getInstance().execute(() -> status = "Ungelesene Nachrichten nicht synchronisiert");
                }
            });
            return true;
        }
        if (selectedGroup != null && inside(mouseX, mouseY, chatRight - 210, top + 64, 100, 26)) {
            createParty();
            return true;
        }
        if (selectedGroup != null && inside(mouseX, mouseY, chatRight - 104, top + 64, 96, 26)) {
            joinParty();
            return true;
        }
        if (inside(mouseX, mouseY, chatX, top + panelHeight - 72, chatRight - chatX, 52)) {
            chatInputFocused = true;
            groupNameFocused = false;
            return true;
        }
        return false;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            minecraft.gui.setScreen(new FriendChatScreen());
            return true;
        }
        if (event.key() == InputConstants.KEY_RETURN) {
            if (groupNameFocused) createGroup();
            else if (chatInputFocused) sendChat();
            return true;
        }
        if (event.key() == InputConstants.KEY_BACKSPACE) {
            if (groupNameFocused && !groupName.isEmpty())
                groupName = groupName.substring(0, groupName.offsetByCodePoints(groupName.length(), -1));
            else if (chatInputFocused && !chatInput.isEmpty())
                chatInput = chatInput.substring(0, chatInput.offsetByCodePoints(chatInput.length(), -1));
            return true;
        }
        return super.keyPressed(event);
    }

    @Override
    public boolean charTyped(CharacterEvent event) {
        if (groupNameFocused && groupName.length() < 32 && event.isAllowedChatCharacter())
            groupName += event.codepointAsString();
        else if (chatInputFocused && chatInput.length() < 500 && event.isAllowedChatCharacter())
            chatInput += event.codepointAsString();
        else return super.charTyped(event);
        return true;
    }

    private void createGroup() {
        String name = groupName.trim();
        if (name.isEmpty() || selectedMembers.isEmpty()) {
            status = "Name und mindestens ein Freund erforderlich";
            return;
        }
        List<String> members = List.copyOf(selectedMembers);
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.Group group = ChatService.get().createGroup(name, members);
                Minecraft.getInstance().execute(() -> {
                    groupName = "";
                    createMode = false;
                    selectedGroup = group.id();
                    ChatService.get().setActiveGroup(selectedGroup);
                    status = "Gruppe erstellt";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Gruppe konnte nicht erstellt werden");
            }
        });
    }

    private void sendChat() {
        if (selectedGroup == null || chatInput.trim().isEmpty()) return;
        String group = selectedGroup;
        String value = chatInput.trim();
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.get().sendGroup(group, value);
                Minecraft.getInstance().execute(() -> {
                    chatInput = "";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Nachricht konnte nicht gesendet werden");
            }
        });
    }

    private void createParty() {
        String group = selectedGroup;
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.get().createParty(group);
                Minecraft.getInstance().execute(() -> status = "Party ist für deine Gruppe geöffnet");
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Zum Hosten zuerst einem Server beitreten");
            }
        });
    }

    private void joinParty() {
        String group = selectedGroup;
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.Party party = ChatService.get().joinParty(group);
                Minecraft.getInstance().execute(() -> {
                    if (party.joinAddress().length() > 70 || !ServerAddress.isValidAddress(party.joinAddress())) {
                        status = "Ungültige Serveradresse der Party";
                        return;
                    }
                    ServerAddress address = ServerAddress.parseString(party.joinAddress());
                    ServerData server = new ServerData(party.owner() + "'s Party",
                            party.joinAddress(), ServerData.Type.OTHER);
                    ConnectScreen.startConnecting(this, Minecraft.getInstance(), address, server, false, null);
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Keine aktive Party in dieser Gruppe");
            }
        });
    }

    private ChatService.Group selectedGroup() {
        if (selectedGroup == null) return null;
        return groups.stream().filter(group -> group.id().equals(selectedGroup)).findFirst().orElse(null);
    }

    private static boolean inside(int mouseX, int mouseY, int x, int y, int width, int height) {
        return mouseX >= x && mouseX <= x + width && mouseY >= y && mouseY <= y + height;
    }
}

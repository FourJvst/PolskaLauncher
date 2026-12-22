package de.polskalauncher;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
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

public final class FriendChatScreen extends Screen {
    private static final int PURPLE = 0xFFB36CFF;
    private static final int MUTED = 0xFFAAA2B8;
    private static final int WHITE = 0xFFF4F0FA;
    private List<ChatService.Friend> friends = List.of();
    private List<ChatService.Friend> requests = List.of();
    private Map<String, Integer> unreadCounts = Map.of();
    private final List<ChatService.Message> messages = new ArrayList<>();
    private final AtomicBoolean refreshPending = new AtomicBoolean();
    private String selectedFriend;
    private String selectedFriendName;
    private String friendName = "";
    private String chatInput = "";
    private boolean friendNameFocused;
    private boolean chatInputFocused;
    private long cursor;
    private int tickCount;
    private String status = "Chat wird verbunden...";

    public FriendChatScreen() {
        super(Component.literal("ZERO CLIENT Chat"));
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void tick() {
        if (++tickCount >= 100) {
            tickCount = 0;
            refresh();
        }
    }

    @Override
    protected void init() {
        ChatService.get().clearActiveConversation();
        refresh();
    }

    @Override
    public void removed() {
        ChatService.get().clearActiveConversation();
    }

    private void refresh() {
        if (!refreshPending.compareAndSet(false, true)) return;
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.Snapshot snapshot = ChatService.get().snapshot(cursor);
                Minecraft.getInstance().execute(() -> {
                    friends = snapshot.friends();
                    friends = friends.stream()
                            .sorted(Comparator.comparing(ChatService.Friend::favorite).reversed()
                                    .thenComparing(ChatService.Friend::username, String.CASE_INSENSITIVE_ORDER))
                            .toList();
                    requests = snapshot.requests();
                    unreadCounts = snapshot.unreadCounts();
                    for (ChatService.Message message : snapshot.messages()) {
                        if (message.id() > cursor) cursor = message.id();
                        if (messages.stream().noneMatch(existing -> existing.id() == message.id()))
                            messages.add(message);
                    }
                    status = "Verbunden";
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Chat nicht erreichbar");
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
        graphics.fill(left, top, left + panelWidth, top + panelHeight, 0xF015101D);
        graphics.fill(left, top, left + panelWidth, top + 3, PURPLE);
        graphics.text(font, "ZERO CLIENT Chat", left + 20, top + 18, WHITE);
        graphics.text(font, status, left + panelWidth - 180, top + 18, MUTED);

        int listWidth = 230;
        graphics.fill(left + 20, top + 58, left + listWidth, top + panelHeight - 20, 0xFF211B2B);
        graphics.text(font, "FREUNDE", left + 34, top + 72, PURPLE);
        graphics.text(font, "Gruppen", left + listWidth - 76, top + 72, PURPLE);
        for (int i = 0; i < friends.size(); i++) {
            ChatService.Friend friend = friends.get(i);
            int y = top + 98 + i * 34;
            if (friend.uuid().equals(selectedFriend)) graphics.fill(left + 28, y - 4, left + listWidth - 8, y + 26, 0xFF3A2850);
            String presence = friend.online() ? "  online" : "";
            graphics.text(font, friend.username() + presence, left + 34, y, WHITE);
            int unread = unreadCounts.getOrDefault(friend.uuid(), 0);
            if (unread > 0) graphics.text(font, Integer.toString(unread), left + listWidth - 66, y, 0xFFFF9DA7);
            graphics.text(font, friend.favorite() ? "★" : "☆", left + listWidth - 40, y, PURPLE);
        }
        graphics.text(font, "ANFRAGEN", left + 34, top + 310, PURPLE);
        for (int i = 0; i < requests.size(); i++) {
            ChatService.Friend request = requests.get(i);
            int y = top + 335 + i * 30;
            graphics.text(font, request.username(), left + 34, y, WHITE);
            graphics.text(font, "✓", left + listWidth - 58, y, PURPLE);
            graphics.text(font, "×", left + listWidth - 30, y, 0xFFFF9DA7);
        }

        int chatX = left + listWidth + 36;
        int chatWidth = panelWidth - listWidth - 56;
        graphics.fill(chatX, top + 58, left + panelWidth - 20, top + panelHeight - 20, 0xFF18131F);
        graphics.text(font, selectedFriendName == null ? "Freund auswählen" : selectedFriendName,
                chatX + 14, top + 74, PURPLE);
        ChatService.Friend activeFriend = selectedFriend();
        if (activeFriend != null && activeFriend.online() && activeFriend.joinAddress() != null)
            graphics.text(font, activeFriend.joinAddress(), chatX + 14, top + 92, MUTED);
        if (canJoinSelectedFriend()) {
            int joinX = left + panelWidth - 132;
            int joinY = top + 64;
            graphics.fill(joinX, joinY, joinX + 100, joinY + 26, 0xFF39284B);
            graphics.text(font, "▶ Beitreten", joinX + 12, joinY + 9, WHITE);
        }
        int messageY = top + 122;
        List<ChatService.Message> conversationMessages = messages.stream()
                .filter(message -> selectedFriend != null && (message.sender().equals(selectedFriend) ||
                        message.recipient().equals(selectedFriend)))
                .toList();
        int maxVisibleMessages = Math.max(1, (panelHeight - 220) / 22);
        int firstVisibleMessage = Math.max(0, conversationMessages.size() - maxVisibleMessages);
        for (int i = firstVisibleMessage; i < conversationMessages.size(); i++) {
            ChatService.Message message = conversationMessages.get(i);
            boolean incoming = message.sender().equals(selectedFriend);
            String line = (incoming ? "Freund: " : "Du: ") + message.text();
            graphics.text(font, font.plainSubstrByWidth(line, chatWidth - 28), chatX + 14, messageY, WHITE);
            messageY += 22;
        }

        graphics.fill(chatX, top + panelHeight - 72, left + panelWidth - 20, top + panelHeight - 20, 0xFF272033);
        graphics.text(font, chatInput.isEmpty() ? "Nachricht..." : chatInput, chatX + 10, top + panelHeight - 55, chatInput.isEmpty() ? MUTED : WHITE);
        graphics.fill(left + 28, top + panelHeight - 68, left + listWidth - 8, top + panelHeight - 38, 0xFF272033);
        graphics.text(font, friendName.isEmpty() ? "Spielername..." : friendName, left + 36, top + panelHeight - 57,
                friendName.isEmpty() ? MUTED : WHITE);
        graphics.text(font, "Hinzufügen", left + listWidth - 86, top + panelHeight - 57, PURPLE);
    }

    @Override
    public boolean mouseClicked(MouseButtonEvent event, boolean doubleClick) {
        if (event.button() != InputConstants.MOUSE_BUTTON_LEFT) return false;
        int panelWidth = Math.min(920, width - 28);
        int panelHeight = Math.min(620, height - 28);
        int left = (width - panelWidth) / 2;
        int top = (height - panelHeight) / 2;
        int listWidth = 230;
        int mouseX = (int) event.x();
        int mouseY = (int) event.y();
        for (int i = 0; i < friends.size(); i++) {
            int y = top + 98 + i * 34;
            ChatService.Friend friend = friends.get(i);
            if (inside(mouseX, mouseY, left + listWidth - 48, y - 4, 24, 30)) {
                toggleFavorite(friend);
                return true;
            }
            if (inside(mouseX, mouseY, left + 28, y - 4, listWidth - 84, 30)) {
                selectedFriend = friend.uuid();
                selectedFriendName = friend.username();
                unreadCounts = new HashMap<>(unreadCounts);
                unreadCounts.put(friend.uuid(), 0);
                ChatService.get().setActiveConversation(friend.uuid());
                CompletableFuture.runAsync(() -> {
                    try {
                        ChatService.get().markRead(friend.uuid());
                    } catch (Exception exception) {
                        Minecraft.getInstance().execute(() -> status = "Ungelesene Nachrichten nicht synchronisiert");
                    }
                });
                return true;
            }
        }
        if (inside(mouseX, mouseY, left + listWidth - 84, top + 62, 76, 24)) {
            minecraft.gui.setScreen(new GroupChatScreen());
            return true;
        }
        for (int j = 0; j < requests.size(); j++) {
            int requestY = top + 335 + j * 30;
            if (inside(mouseX, mouseY, left + listWidth - 66, requestY - 4, 24, 24)) {
                respond(requests.get(j), true);
                return true;
            }
            if (inside(mouseX, mouseY, left + listWidth - 38, requestY - 4, 24, 24)) {
                respond(requests.get(j), false);
                return true;
            }
        }
        if (canJoinSelectedFriend() &&
                inside(mouseX, mouseY, left + panelWidth - 132, top + 64, 100, 26)) {
            joinSelectedFriend();
            return true;
        }
        if (inside(mouseX, mouseY, left + 28, top + panelHeight - 68, listWidth - 36, 30)) {
            friendNameFocused = true;
            chatInputFocused = false;
            return true;
        }
        if (inside(mouseX, mouseY, left + listWidth - 96, top + panelHeight - 68, 88, 30)) {
            requestFriend();
            return true;
        }
        int chatX = left + listWidth + 36;
        if (inside(mouseX, mouseY, chatX, top + panelHeight - 72, panelWidth - listWidth - 56, 52)) {
            chatInputFocused = true;
            friendNameFocused = false;
            return true;
        }
        return false;
    }

    @Override
    public boolean keyPressed(KeyEvent event) {
        if (event.key() == InputConstants.KEY_ESCAPE) {
            minecraft.gui.setScreen(null);
            return true;
        }
        if (event.key() == InputConstants.KEY_RETURN) {
            if (friendNameFocused) requestFriend();
            else if (chatInputFocused) sendChat();
            return true;
        }
        if (event.key() == InputConstants.KEY_BACKSPACE) {
            if (friendNameFocused && !friendName.isEmpty())
                friendName = friendName.substring(0, friendName.offsetByCodePoints(friendName.length(), -1));
            if (chatInputFocused && !chatInput.isEmpty())
                chatInput = chatInput.substring(0, chatInput.offsetByCodePoints(chatInput.length(), -1));
            return true;
        }
        return super.keyPressed(event);
    }

    @Override
    public boolean charTyped(CharacterEvent event) {
        if (friendNameFocused && friendName.length() < 16 && event.isAllowedChatCharacter())
            friendName += event.codepointAsString();
        else if (chatInputFocused && chatInput.length() < 500 && event.isAllowedChatCharacter())
            chatInput += event.codepointAsString();
        else return super.charTyped(event);
        return true;
    }

    private void requestFriend() {
        String value = friendName.trim();
        if (value.isEmpty()) return;
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.get().request(value);
                Minecraft.getInstance().execute(() -> {
                    friendName = "";
                    status = "Anfrage gesendet";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Anfrage fehlgeschlagen");
            }
        });
    }

    private void toggleFavorite(ChatService.Friend friend) {
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.get().setFavorite(friend.uuid(), !friend.favorite());
                Minecraft.getInstance().execute(() -> {
                    status = friend.favorite() ? "Favorit entfernt" : "Favorit gespeichert";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Favorit konnte nicht gespeichert werden");
            }
        });
    }

    private void sendChat() {
        if (selectedFriend == null || chatInput.trim().isEmpty()) return;
        String recipient = selectedFriend;
        String value = chatInput.trim();
        CompletableFuture.runAsync(() -> {
            try {
                ChatService.get().send(recipient, value);
                Minecraft.getInstance().execute(() -> {
                    chatInput = "";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Nachricht fehlgeschlagen");
            }
        });
    }

    private void respond(ChatService.Friend request, boolean accept) {
        CompletableFuture.runAsync(() -> {
            try {
                if (accept) ChatService.get().accept(request.uuid());
                else ChatService.get().reject(request.uuid());
                Minecraft.getInstance().execute(() -> {
                    status = accept ? "Anfrage angenommen" : "Anfrage abgelehnt";
                    refresh();
                });
            } catch (Exception exception) {
                Minecraft.getInstance().execute(() -> status = "Anfrage fehlgeschlagen");
            }
        });
    }

    private boolean canJoinSelectedFriend() {
        ChatService.Friend friend = selectedFriend();
        return friend != null && friend.online() && friend.joinAddress() != null &&
                friend.joinAddress().length() <= 70 && ServerAddress.isValidAddress(friend.joinAddress());
    }

    private ChatService.Friend selectedFriend() {
        if (selectedFriend == null) return null;
        return friends.stream().filter(friend -> friend.uuid().equals(selectedFriend))
                .findFirst().orElse(null);
    }

    private void joinSelectedFriend() {
        ChatService.Friend friend = selectedFriend();
        if (friend == null || !canJoinSelectedFriend()) {
            status = "Kein beitretbarer Server verfügbar";
            return;
        }
        ServerAddress address = ServerAddress.parseString(friend.joinAddress());
        ServerData server = new ServerData(friend.username() + "'s Server",
                friend.joinAddress(), ServerData.Type.OTHER);
        ConnectScreen.startConnecting(this, Minecraft.getInstance(), address, server, false, null);
    }

    private static boolean inside(int mouseX, int mouseY, int x, int y, int width, int height) {
        return mouseX >= x && mouseX <= x + width && mouseY >= y && mouseY <= y + height;
    }
}

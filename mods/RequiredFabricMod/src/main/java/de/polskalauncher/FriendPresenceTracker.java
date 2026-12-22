package de.polskalauncher;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

final class FriendPresenceTracker {
    private final Map<String, ChatService.Friend> previousFriends = new HashMap<>();
    private boolean initialized;

    List<ChatService.PresenceNotification> update(List<ChatService.Friend> friends) {
        Map<String, ChatService.Friend> currentFriends = new HashMap<>();
        List<ChatService.PresenceNotification> changes = new ArrayList<>();
        for (ChatService.Friend friend : friends) {
            ChatService.Friend previous = previousFriends.get(friend.uuid());
            if (initialized && previous != null && previous.online() != friend.online())
                changes.add(new ChatService.PresenceNotification(friend.username(), friend.online()));
            currentFriends.put(friend.uuid(), friend);
        }
        previousFriends.clear();
        previousFriends.putAll(currentFriends);
        initialized = true;
        return changes;
    }
}

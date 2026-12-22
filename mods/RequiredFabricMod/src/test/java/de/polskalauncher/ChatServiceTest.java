package de.polskalauncher;

import java.util.HashMap;
import java.util.List;
import java.util.Map;

public final class ChatServiceTest {
    public static void main(String[] args) {
        var body = ChatService.serializeBody(Map.of("since", 42L, "token", "session"));
        if (!body.get("since").getAsJsonPrimitive().isNumber() || body.get("since").getAsLong() != 42)
            throw new AssertionError("Chat polling cursor must be sent as a JSON number.");

        var heartbeat = new HashMap<String, Object>();
        heartbeat.put("joinAddress", null);
        if (!ChatService.serializeBody(heartbeat).get("joinAddress").isJsonNull())
            throw new AssertionError("A null join address must clear the current session address.");

        var tracker = new FriendPresenceTracker();
        var friendOnline = new ChatService.Friend("friend-1", "Spieler", true, null);
        if (!tracker.update(List.of(friendOnline)).isEmpty())
            throw new AssertionError("The initial friend status snapshot must not show notifications.");
        var wentOffline = tracker.update(List.of(new ChatService.Friend("friend-1", "Spieler", false, null)));
        if (wentOffline.size() != 1 || !wentOffline.getFirst().username().equals("Spieler") ||
                wentOffline.getFirst().online())
            throw new AssertionError("A friend going offline must create one offline notification.");
        var wentOnline = tracker.update(List.of(friendOnline));
        if (wentOnline.size() != 1 || !wentOnline.getFirst().online())
            throw new AssertionError("A friend coming online must create one online notification.");
        if (!tracker.update(List.of(friendOnline)).isEmpty())
            throw new AssertionError("Unchanged friend status must not create another notification.");

        System.out.println("Chat service serialization and friend presence transitions verified.");
    }
}

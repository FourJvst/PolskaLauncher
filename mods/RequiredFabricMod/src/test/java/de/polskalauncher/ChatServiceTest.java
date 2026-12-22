package de.polskalauncher;

import java.util.HashMap;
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

        System.out.println("Chat service JSON preserves numeric cursors and null join addresses.");
    }
}

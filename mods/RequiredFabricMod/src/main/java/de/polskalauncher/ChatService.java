package de.polskalauncher;

import com.google.gson.JsonArray;
import com.google.gson.Gson;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.mojang.logging.LogUtils;
import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Duration;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CompletionException;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicBoolean;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import org.slf4j.Logger;

public final class ChatService {
    private static final Logger LOGGER = LogUtils.getLogger();
    private static final Gson GSON = new Gson();
    private static final URI SERVICE = URI.create("https://polska-badge-server.onrender.com/");
    private static final URI JOIN = URI.create("https://sessionserver.mojang.com/session/minecraft/join");
    private static final long HEARTBEAT_INTERVAL_MILLIS = 20_000L;
    private static final long FRIEND_POLL_INTERVAL_MILLIS = 5_000L;
    private static final HttpClient HTTP = HttpClient.newBuilder()
            .connectTimeout(Duration.ofSeconds(15)).build();
    private final AtomicBoolean presenceRequestPending = new AtomicBoolean();
    private final AtomicBoolean presenceFailureReported = new AtomicBoolean();
    private final FriendPresenceTracker friendPresence = new FriendPresenceTracker();
    private final ConcurrentLinkedQueue<PresenceNotification> presenceNotifications = new ConcurrentLinkedQueue<>();
    private static ChatService instance;

    private String uuid;
    private String token;
    private long nextPresenceHeartbeatAt;
    private long nextFriendPollAt;

    private ChatService() {}

    public static synchronized ChatService get() {
        if (instance == null) instance = new ChatService();
        return instance;
    }

    public synchronized Snapshot snapshot(long since) throws IOException, InterruptedException {
        ensureRegistered();
        heartbeat();
        JsonObject friends = post("friends/list", Map.of("uuid", uuid, "token", token));
        JsonObject poll = post("chat/poll", Map.of("uuid", uuid, "token", token, "since", since));
        List<Friend> currentFriends = readFriends(friends.getAsJsonArray("friends"));
        recordFriendPresence(currentFriends);
        return new Snapshot(currentFriends,
                readFriends(friends.getAsJsonArray("requests")),
                readMessages(poll.getAsJsonArray("messages")));
    }

    public void tickPresence() {
        long now = System.currentTimeMillis();
        if (now < nextFriendPollAt ||
                !presenceRequestPending.compareAndSet(false, true)) return;
        nextFriendPollAt = now + FRIEND_POLL_INTERVAL_MILLIS;
        boolean sendHeartbeat = now >= nextPresenceHeartbeatAt;
        if (sendHeartbeat) nextPresenceHeartbeatAt = now + HEARTBEAT_INTERVAL_MILLIS;
        CompletableFuture.runAsync(() -> {
            try {
                synchronized (this) {
                    ensureRegistered();
                    if (sendHeartbeat) heartbeat();
                    JsonObject friends = post("friends/list", Map.of("uuid", uuid, "token", token));
                    recordFriendPresence(readFriends(friends.getAsJsonArray("friends")));
                }
                presenceFailureReported.set(false);
            } catch (InterruptedException exception) {
                Thread.currentThread().interrupt();
                throw new CompletionException(exception);
            } catch (IOException exception) {
                throw new CompletionException(exception);
            } finally {
                presenceRequestPending.set(false);
            }
        }).exceptionally(exception -> {
            if (presenceFailureReported.compareAndSet(false, true))
                LOGGER.warn("ZERO CLIENT-Freundesstatus konnte nicht aktualisiert werden", exception);
            return null;
        });
    }

    public PresenceNotification pollPresenceNotification() {
        return presenceNotifications.poll();
    }

    private void recordFriendPresence(List<Friend> friends) {
        presenceNotifications.addAll(friendPresence.update(friends));
    }

    public synchronized void request(String username) throws IOException, InterruptedException {
        ensureRegistered();
        post("friends/request", Map.of("uuid", uuid, "token", token, "username", username));
    }

    public synchronized void accept(String requester) throws IOException, InterruptedException {
        ensureRegistered();
        post("friends/accept", Map.of("uuid", uuid, "token", token, "requester", requester));
    }

    public synchronized void reject(String requester) throws IOException, InterruptedException {
        ensureRegistered();
        post("friends/reject", Map.of("uuid", uuid, "token", token, "requester", requester));
    }

    public synchronized void remove(String friend) throws IOException, InterruptedException {
        ensureRegistered();
        post("friends/remove", Map.of("uuid", uuid, "token", token, "friend", friend));
    }

    public synchronized void send(String recipient, String text) throws IOException, InterruptedException {
        ensureRegistered();
        post("chat/send", Map.of("uuid", uuid, "token", token, "recipient", recipient, "text", text));
    }

    private void ensureRegistered() throws IOException, InterruptedException {
        if (uuid != null && token != null) return;
        var user = Minecraft.getInstance().getUser();
        String username = user.getName();
        String profile = user.getProfileId().toString().replace("-", "");
        String accessToken = user.getAccessToken();
        JsonObject challenge = post("challenge", Map.of("username", username));
        String ticket = challenge.get("ticket").getAsString();
        String serverId = challenge.get("serverId").getAsString();
        JsonObject join = new JsonObject();
        join.addProperty("accessToken", accessToken);
        join.addProperty("selectedProfile", profile);
        join.addProperty("serverId", serverId);
        HttpResponse<String> joined = HTTP.send(HttpRequest.newBuilder(JOIN)
                        .timeout(Duration.ofSeconds(30))
                        .header("Content-Type", "application/json")
                        .POST(HttpRequest.BodyPublishers.ofString(join.toString())).build(),
                HttpResponse.BodyHandlers.ofString());
        if (joined.statusCode() != 204)
            throw new IOException("Minecraft-Anmeldung konnte nicht bestätigt werden.");
        JsonObject verified = post("verify", Map.of("ticket", ticket));
        uuid = verified.get("uuid").getAsString();
        token = verified.get("token").getAsString();
    }

    private void heartbeat() throws IOException, InterruptedException {
        var client = Minecraft.getInstance();
        var server = client.getCurrentServer();
        String serverName = server == null ? null :
                server.name == null || server.name.isBlank() ? server.ip : server.name;
        if (serverName != null && (serverName.length() > 70 ||
                !serverName.equals(serverName.trim()) || serverName.matches(".*[\\x00-\\x1f\\x7f].*")))
            serverName = null;
        String joinAddress = server == null ? null : server.ip;
        if (joinAddress != null && (joinAddress.length() > 70 ||
                !ServerAddress.isValidAddress(joinAddress)))
            joinAddress = null;
        Map<String, Object> body = new HashMap<>();
        body.put("uuid", uuid);
        body.put("token", token);
        body.put("server", serverName);
        body.put("joinAddress", joinAddress);
        post("heartbeat", body);
    }

    private JsonObject post(String path, Map<String, ?> body) throws IOException, InterruptedException {
        JsonObject json = serializeBody(body);
        HttpRequest request = HttpRequest.newBuilder(URI.create(SERVICE + path))
                .timeout(Duration.ofSeconds(90))
                .header("Content-Type", "application/json")
                .POST(HttpRequest.BodyPublishers.ofString(json.toString())).build();
        HttpResponse<String> response = HTTP.send(request, HttpResponse.BodyHandlers.ofString());
        if (response.statusCode() < 200 || response.statusCode() >= 300)
            throw new IOException("Chat-Dienst antwortete mit HTTP " + response.statusCode());
        return JsonParser.parseString(response.body()).getAsJsonObject();
    }

    static JsonObject serializeBody(Map<String, ?> body) {
        JsonObject json = new JsonObject();
        body.forEach((key, value) -> json.add(key, GSON.toJsonTree(value)));
        return json;
    }

    private static List<Friend> readFriends(JsonArray array) {
        List<Friend> result = new ArrayList<>();
        if (array == null) return result;
        for (var element : array) {
            JsonObject item = element.getAsJsonObject();
            String joinAddress = item.has("join_address") && !item.get("join_address").isJsonNull()
                    ? item.get("join_address").getAsString() : null;
            result.add(new Friend(item.get("uuid").getAsString(), item.get("username").getAsString(),
                    item.has("online") && item.get("online").getAsBoolean(), joinAddress));
        }
        return result;
    }

    private static List<Message> readMessages(JsonArray array) {
        List<Message> result = new ArrayList<>();
        if (array == null) return result;
        for (var element : array) {
            JsonObject item = element.getAsJsonObject();
            result.add(new Message(item.get("id").getAsLong(), item.get("sender").getAsString(),
                    item.get("recipient").getAsString(), item.get("text").getAsString()));
        }
        return result;
    }

    public record Friend(String uuid, String username, boolean online, String joinAddress) {}
    public record Message(long id, String sender, String recipient, String text) {}
    public record Snapshot(List<Friend> friends, List<Friend> requests, List<Message> messages) {}
    public record PresenceNotification(String username, boolean online) {}
}

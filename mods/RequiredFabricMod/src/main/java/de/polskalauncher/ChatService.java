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
    private final ConcurrentLinkedQueue<ClientNotification> socialNotifications = new ConcurrentLinkedQueue<>();
    private static ChatService instance;

    private String uuid;
    private String token;
    private long nextPresenceHeartbeatAt;
    private long nextFriendPollAt;
    private Map<String, String> previousRequests = Map.of();
    private Map<String, Integer> previousPrivateUnread = Map.of();
    private Map<String, Integer> previousGroupUnread = Map.of();
    private boolean requestTrackerInitialized;
    private boolean unreadTrackerInitialized;
    private volatile String activeConversation;
    private volatile String activeGroup;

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
        JsonObject unread = post("chat/unread", Map.of("uuid", uuid, "token", token));
        JsonObject groups = post("groups/list", Map.of("uuid", uuid, "token", token));
        List<Friend> currentFriends = readFriends(friends.getAsJsonArray("friends"));
        recordFriendPresence(currentFriends);
        return new Snapshot(currentFriends,
                readFriends(friends.getAsJsonArray("requests")),
                readMessages(poll.getAsJsonArray("messages")),
                readUnread(unread.getAsJsonArray("unread")),
                readGroups(groups.getAsJsonArray("groups")));
    }

    public synchronized GroupSnapshot groupSnapshot(long since) throws IOException, InterruptedException {
        ensureRegistered();
        heartbeat();
        JsonObject friends = post("friends/list", Map.of("uuid", uuid, "token", token));
        JsonObject groups = post("groups/list", Map.of("uuid", uuid, "token", token));
        JsonObject poll = post("groups/chat/poll", Map.of("uuid", uuid, "token", token, "since", since));
        List<Friend> currentFriends = readFriends(friends.getAsJsonArray("friends"));
        recordFriendPresence(currentFriends);
        return new GroupSnapshot(currentFriends, readGroups(groups.getAsJsonArray("groups")),
                readGroupMessages(poll.getAsJsonArray("messages")));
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
                    List<Friend> currentFriends = readFriends(friends.getAsJsonArray("friends"));
                    List<Friend> requests = readFriends(friends.getAsJsonArray("requests"));
                    recordFriendPresence(currentFriends);
                    recordRequests(requests);
                    Map<String, Integer> privateUnread = readUnread(post("chat/unread",
                            Map.of("uuid", uuid, "token", token)).getAsJsonArray("unread"));
                    List<Group> groups = readGroups(post("groups/list",
                            Map.of("uuid", uuid, "token", token)).getAsJsonArray("groups"));
                    recordUnreadNotifications(privateUnread, unreadGroups(groups), currentFriends, groups);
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

    public ClientNotification pollSocialNotification() {
        return socialNotifications.poll();
    }

    public void setActiveConversation(String friendUuid) {
        activeConversation = friendUuid;
    }

    public void setActiveGroup(String groupId) {
        activeGroup = groupId;
    }

    public void clearActiveConversation() {
        activeConversation = null;
        activeGroup = null;
    }

    private void recordFriendPresence(List<Friend> friends) {
        presenceNotifications.addAll(friendPresence.update(friends));
    }

    private void recordRequests(List<Friend> requests) {
        Map<String, String> current = new HashMap<>();
        for (Friend request : requests) current.put(request.uuid(), request.username());
        if (requestTrackerInitialized) {
            current.forEach((id, username) -> {
                if (!previousRequests.containsKey(id))
                    socialNotifications.add(new ClientNotification("Neue Freundschaftsanfrage von " + username, false));
            });
        }
        previousRequests = Map.copyOf(current);
        requestTrackerInitialized = true;
    }

    private void recordUnreadNotifications(Map<String, Integer> privateUnread,
                                           Map<String, Integer> groupUnread,
                                           List<Friend> friends, List<Group> groups) {
        if (!unreadTrackerInitialized) {
            previousPrivateUnread = Map.copyOf(privateUnread);
            previousGroupUnread = Map.copyOf(groupUnread);
            unreadTrackerInitialized = true;
            return;
        }
        Map<String, String> friendNames = new HashMap<>();
        for (Friend friend : friends) friendNames.put(friend.uuid(), friend.username());
        for (Map.Entry<String, Integer> entry : privateUnread.entrySet()) {
            if (entry.getValue() <= previousPrivateUnread.getOrDefault(entry.getKey(), 0) ||
                    entry.getKey().equals(activeConversation)) continue;
            String username = friendNames.getOrDefault(entry.getKey(), "einem Freund");
            socialNotifications.add(new ClientNotification("Neue Nachricht von " + username, true));
        }
        Map<String, String> groupNames = new HashMap<>();
        for (Group group : groups) groupNames.put(group.id(), group.name());
        for (Map.Entry<String, Integer> entry : groupUnread.entrySet()) {
            if (entry.getValue() <= previousGroupUnread.getOrDefault(entry.getKey(), 0) ||
                    entry.getKey().equals(activeGroup)) continue;
            socialNotifications.add(new ClientNotification(
                    "Neue Nachricht in " + groupNames.getOrDefault(entry.getKey(), "einer Gruppe"), true));
        }
        previousPrivateUnread = Map.copyOf(privateUnread);
        previousGroupUnread = Map.copyOf(groupUnread);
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

    public synchronized void setFavorite(String friend, boolean favorite) throws IOException, InterruptedException {
        ensureRegistered();
        post("friends/favorite", Map.of("uuid", uuid, "token", token, "friend", friend, "favorite", favorite));
    }

    public synchronized void send(String recipient, String text) throws IOException, InterruptedException {
        ensureRegistered();
        post("chat/send", Map.of("uuid", uuid, "token", token, "recipient", recipient, "text", text));
    }

    public synchronized void markRead(String friend) throws IOException, InterruptedException {
        ensureRegistered();
        post("chat/read", Map.of("uuid", uuid, "token", token, "friend", friend));
    }

    public synchronized Group createGroup(String name, List<String> members) throws IOException, InterruptedException {
        ensureRegistered();
        JsonObject result = post("groups/create",
                Map.of("uuid", uuid, "token", token, "name", name, "members", members));
        List<String> allMembers = new ArrayList<>(members.size() + 1);
        allMembers.add(uuid);
        allMembers.addAll(members);
        return new Group(result.get("id").getAsString(), result.get("name").getAsString(), uuid,
                List.copyOf(allMembers), 0);
    }

    public synchronized void sendGroup(String group, String text) throws IOException, InterruptedException {
        ensureRegistered();
        post("groups/chat/send", Map.of("uuid", uuid, "token", token, "group", group, "text", text));
    }

    public synchronized void markGroupRead(String group) throws IOException, InterruptedException {
        ensureRegistered();
        post("groups/chat/read", Map.of("uuid", uuid, "token", token, "group", group));
    }

    public synchronized void createParty(String group) throws IOException, InterruptedException {
        ensureRegistered();
        post("party/create", Map.of("uuid", uuid, "token", token, "group", group));
    }

    public synchronized Party joinParty(String group) throws IOException, InterruptedException {
        ensureRegistered();
        JsonObject result = post("party/join", Map.of("uuid", uuid, "token", token, "group", group));
        return new Party(result.get("joinAddress").getAsString(), result.get("owner").getAsString());
    }

    public synchronized AchievementMetrics achievements() throws IOException, InterruptedException {
        ensureRegistered();
        JsonObject metrics = post("achievements", Map.of("uuid", uuid, "token", token))
                .getAsJsonObject("metrics");
        return new AchievementMetrics(metric(metrics, "playtimeSeconds"), metric(metrics, "friendsAdded"),
                metric(metrics, "messagesSent"), metric(metrics, "groupsCreated"),
                metric(metrics, "partiesCreated"));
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
                    item.has("online") && item.get("online").getAsBoolean(), joinAddress,
                    item.has("favorite") && item.get("favorite").getAsBoolean()));
        }
        return result;
    }

    private static Map<String, Integer> readUnread(JsonArray array) {
        Map<String, Integer> result = new HashMap<>();
        if (array == null) return result;
        for (var element : array) {
            JsonObject item = element.getAsJsonObject();
            result.put(item.get("friend_uuid").getAsString(), Math.max(0, item.get("unread").getAsInt()));
        }
        return result;
    }

    private static List<Group> readGroups(JsonArray array) {
        List<Group> result = new ArrayList<>();
        if (array == null) return result;
        for (var element : array) {
            JsonObject item = element.getAsJsonObject();
            List<String> members = new ArrayList<>();
            for (var member : item.getAsJsonArray("members")) members.add(member.getAsString());
            result.add(new Group(item.get("id").getAsString(), item.get("name").getAsString(),
                    item.get("owner_uuid").getAsString(), members,
                    Math.max(0, item.get("unread_count").getAsInt())));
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

    private static List<GroupMessage> readGroupMessages(JsonArray array) {
        List<GroupMessage> result = new ArrayList<>();
        if (array == null) return result;
        for (var element : array) {
            JsonObject item = element.getAsJsonObject();
            result.add(new GroupMessage(item.get("id").getAsLong(), item.get("group_id").getAsString(),
                    item.get("sender").getAsString(), item.get("username").getAsString(),
                    item.get("text").getAsString()));
        }
        return result;
    }

    private static Map<String, Integer> unreadGroups(List<Group> groups) {
        Map<String, Integer> result = new HashMap<>();
        for (Group group : groups) result.put(group.id(), group.unreadCount());
        return result;
    }

    private static long metric(JsonObject metrics, String name) {
        return metrics.has(name) && !metrics.get(name).isJsonNull()
                ? Math.max(0, metrics.get(name).getAsLong()) : 0;
    }

    public record Friend(String uuid, String username, boolean online, String joinAddress, boolean favorite) {
        public Friend(String uuid, String username, boolean online, String joinAddress) {
            this(uuid, username, online, joinAddress, false);
        }
    }
    public record Message(long id, String sender, String recipient, String text) {}
    public record Group(String id, String name, String ownerUuid, List<String> members, int unreadCount) {}
    public record GroupMessage(long id, String groupId, String sender, String username, String text) {}
    public record Party(String joinAddress, String owner) {}
    public record AchievementMetrics(long playtimeSeconds, long friendsAdded, long messagesSent,
                                     long groupsCreated, long partiesCreated) {}
    public record ClientNotification(String text, boolean playSound) {}
    public record Snapshot(List<Friend> friends, List<Friend> requests, List<Message> messages,
                           Map<String, Integer> unreadCounts, List<Group> groups) {}
    public record GroupSnapshot(List<Friend> friends, List<Group> groups, List<GroupMessage> messages) {}
    public record PresenceNotification(String username, boolean online) {}
}

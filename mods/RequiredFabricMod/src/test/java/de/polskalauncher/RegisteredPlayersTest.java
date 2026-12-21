package de.polskalauncher;

import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.HexFormat;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicReference;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

public final class RegisteredPlayersTest {
    public static void main(String[] args) throws Exception {
        check(BadgeLabels.confirmed(0).equals(List.of()), "no badge");
        check(BadgeLabels.confirmed(1).equals(List.of("POLSKA")), "regular badge only");
        check(BadgeLabels.confirmed(2).equals(List.of("UNC")), "UNC badge only");
        check(BadgeLabels.confirmed(3).equals(List.of("UNC")), "UNC replaces the regular badge");
        check(BadgeLabels.confirmed(4).equals(List.of("PolskaAdmin")), "admin badge only");
        check(BadgeLabels.confirmed(5).equals(List.of("PolskaAdmin")), "admin replaces the regular badge");
        check(BadgeLabels.confirmed(6).equals(List.of("PolskaAdmin")), "admin takes precedence over UNC");
        check(BadgeLabels.confirmed(7).equals(List.of("PolskaAdmin")), "only the highest-priority badge is shown");
        check(BadgeLabels.confirmed(8).isEmpty(), "unknown bits do not grant badges");
        byte[] secret = new byte[32];
        UUID[] players = new UUID[8];
        for (int i = 0; i < players.length; i++) players[i] = UUID.randomUUID();
        var firstChallenge = new CountDownLatch(1);
        var releaseFirst = new CountDownLatch(1);
        var invalidSent = new CountDownLatch[7];
        for (int i = 0; i < invalidSent.length; i++) invalidSent[i] = new CountDownLatch(1);
        var releaseInvalid = new Semaphore(0);
        var flipped = new AtomicBoolean();
        var failure = new AtomicReference<Throwable>();

        try (ServerSocket server = new ServerSocket(0, 10, java.net.InetAddress.getByName("127.0.0.1"))) {
            Thread mock = new Thread(() -> {
                try {
                    for (int attempt = 0; !server.isClosed(); attempt++) {
                        try (Socket socket = server.accept()) {
                            socket.setSoTimeout(3000);
                            var input = new BufferedReader(new InputStreamReader(socket.getInputStream(), StandardCharsets.US_ASCII));
                            var output = new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.US_ASCII));
                            String challenge = input.readLine();
                            check(challenge != null && challenge.matches("[0-9a-f]{64}"), "challenge");
                            if (attempt == 0) {
                                firstChallenge.countDown();
                                check(releaseFirst.await(3, TimeUnit.SECONDS), "first release");
                                output.write("0".repeat(64) + "\n");
                                output.flush();
                                continue;
                            }
                            byte[] bytes = HexFormat.of().parseHex(challenge);
                            output.write(proof(secret, bytes, "server") + "\n");
                            output.flush();
                            check(proof(secret, bytes, "client").equals(input.readLine()), "client proof");
                            String request = input.readLine();
                            check(request != null && request.matches("[0-9a-f]{32}(,[0-9a-f]{32}){0,63}"), "request format");
                            String[] ids = request.split(",");
                            if (attempt <= invalidSent.length) {
                                check(ids.length == players.length, "retried batch");
                                String valid = "7,".repeat(ids.length - 1) + "7";
                                String response = switch (attempt) {
                                    case 1 -> "7";
                                    case 2 -> valid.substring(0, valid.length() - 1) + "8";
                                    case 3 -> valid.substring(0, valid.length() - 1) + "9";
                                    case 4 -> valid.substring(0, valid.length() - 1) + "-";
                                    case 5 -> valid.substring(0, 1) + ";" + valid.substring(2);
                                    case 6 -> valid.substring(0, valid.length() - 1) + "a";
                                    default -> valid + "0";
                                };
                                output.write(response + "\n");
                                output.flush();
                                invalidSent[attempt - 1].countDown();
                                check(releaseInvalid.tryAcquire(3, TimeUnit.SECONDS), "invalid release");
                                continue;
                            }
                            StringBuilder response = new StringBuilder();
                            for (String id : ids) {
                                if (!response.isEmpty()) response.append(',');
                                int index = 0;
                                while (index < players.length && !id.equals(players[index].toString().replace("-", ""))) index++;
                                check(index < players.length, "known UUID");
                                response.append(flipped.get() ? 7 - index : index);
                            }
                            output.write(response + "\n");
                            output.flush();
                        }
                    }
                } catch (Throwable exception) {
                    if (!server.isClosed()) failure.set(exception);
                }
            }, "badge-test-server");
            mock.setDaemon(true);
            mock.start();

            var client = new RegisteredPlayers(server.getLocalPort(), secret, 1500, 100);
            long start = System.nanoTime();
            check(client.lookup(players[0]) == 0, "initially unknown");
            check(firstChallenge.await(3, TimeUnit.SECONDS), "first connection");
            for (UUID player : players) check(client.lookup(player) == 0, "initially unknown batch");
            check(TimeUnit.NANOSECONDS.toMillis(System.nanoTime() - start) < 1000, "nonblocking lookup");
            releaseFirst.countDown();
            for (CountDownLatch sent : invalidSent) {
                check(sent.await(3, TimeUnit.SECONDS), "malformed response");
                Thread.sleep(150);
                for (UUID player : players) check(client.lookup(player) == 0, "invalid response must not authorize any badge");
                releaseInvalid.release();
            }
            waitFor(() -> client.lookup(players[7]) == 7, "successful retry");
            for (int i = 0; i < players.length; i++) check(client.lookup(players[i]) == i, "mask " + i);
            flipped.set(true);
            check(client.lookup(players[5]) == 5, "unexpired cached mask");
            Thread.sleep(1600);
            check(client.lookup(players[5]) == 0, "expired mask must fail closed");
            waitFor(() -> client.lookup(players[5]) == 2, "refreshed mask");
            if (failure.get() != null) throw new AssertionError("mock server", failure.get());
        }
        System.out.println("RegisteredPlayersTest passed");
    }

    private static String proof(byte[] secret, byte[] challenge, String role) throws Exception {
        Mac mac = Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(secret, "HmacSHA256"));
        mac.update(role.getBytes(StandardCharsets.US_ASCII));
        return HexFormat.of().formatHex(mac.doFinal(challenge));
    }

    private static void waitFor(java.util.function.BooleanSupplier condition, String message) throws Exception {
        long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(3);
        while (!condition.getAsBoolean()) {
            if (System.nanoTime() > deadline) throw new AssertionError(message);
            Thread.sleep(10);
        }
    }

    private static void check(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }
}

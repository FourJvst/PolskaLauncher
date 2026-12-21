package de.polskalauncher;

import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.HexFormat;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

public final class RegisteredPlayers {
    private static final int MAX_ENTRIES = 2048;
    private static final int MAX_BATCH = 64;
    private static final RegisteredPlayers INSTANCE = fromEnvironment();

    private record Entry(int badges, long expiresAt) {}

    private final Object lock = new Object();
    private final Map<UUID, Entry> cache = new LinkedHashMap<>(16, 0.75f, true);
    private final LinkedHashSet<UUID> pending = new LinkedHashSet<>();
    private final int port;
    private final byte[] secret;
    private final long ttlNanos;
    private final long retryMillis;

    RegisteredPlayers(int port, byte[] secret, long ttlMillis, long retryMillis) {
        this.port = port;
        this.secret = secret.clone();
        this.ttlNanos = ttlMillis * 1_000_000L;
        this.retryMillis = retryMillis;
        Thread worker = new Thread(this::run, "PolskaLauncher-Badge");
        worker.setDaemon(true);
        worker.start();
    }

    public static int badges(UUID id) {
        return INSTANCE == null || id == null ? 0 : INSTANCE.lookup(id);
    }

    private static RegisteredPlayers fromEnvironment() {
        String portText = System.getenv("POLSKALAUNCHER_BADGE_PORT");
        String token = System.getenv("POLSKALAUNCHER_BADGE_TOKEN");
        if (portText == null && token == null) return null;
        try {
            int port = Integer.parseInt(portText);
            byte[] secret = HexFormat.of().parseHex(token);
            if (port < 1 || port > 65535 || secret.length != 32) throw new IllegalArgumentException();
            return new RegisteredPlayers(port, secret, 30_000, 3_000);
        } catch (IllegalArgumentException | NullPointerException exception) {
            System.err.println("[PolskaLauncher] Ungültige Konfiguration für die Badge-Verbindung");
            return null;
        }
    }

    int lookup(UUID id) {
        synchronized (lock) {
            Entry entry = cache.get(id);
            if (entry != null && System.nanoTime() - entry.expiresAt() < 0) return entry.badges();
            if (entry != null) cache.remove(id);
            if (pending.size() < MAX_ENTRIES && pending.add(id)) lock.notifyAll();
            return 0;
        }
    }

    private void run() {
        boolean reported = false;
        while (!Thread.currentThread().isInterrupted()) {
            List<UUID> batch = new ArrayList<>(MAX_BATCH);
            try {
                synchronized (lock) {
                    while (pending.isEmpty()) lock.wait();
                    var iterator = pending.iterator();
                    while (iterator.hasNext() && batch.size() < MAX_BATCH) {
                        batch.add(iterator.next());
                        iterator.remove();
                    }
                }
                int[] results = query(batch);
                synchronized (lock) {
                    long expiresAt = System.nanoTime() + ttlNanos;
                    for (int i = 0; i < batch.size(); i++) {
                        cache.put(batch.get(i), new Entry(results[i], expiresAt));
                        pending.remove(batch.get(i));
                    }
                    while (cache.size() > MAX_ENTRIES) cache.remove(cache.keySet().iterator().next());
                }
                reported = false;
            } catch (IOException | GeneralSecurityException | IllegalArgumentException exception) {
                if (!reported) {
                    System.err.println("[PolskaLauncher] Badge-Verbindung fehlgeschlagen: " + exception.getMessage());
                    reported = true;
                }
                synchronized (lock) {
                    for (UUID id : batch) {
                        if (pending.size() < MAX_ENTRIES) pending.add(id);
                    }
                }
                try {
                    Thread.sleep(retryMillis);
                } catch (InterruptedException interrupted) {
                    Thread.currentThread().interrupt();
                }
            } catch (InterruptedException exception) {
                Thread.currentThread().interrupt();
            }
        }
    }

    private int[] query(List<UUID> batch) throws IOException, GeneralSecurityException {
        try (Socket socket = new Socket()) {
            socket.connect(new InetSocketAddress("127.0.0.1", port), 2000);
            socket.setSoTimeout(20000);
            var input = new BufferedReader(new InputStreamReader(socket.getInputStream(), StandardCharsets.US_ASCII));
            var output = new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.US_ASCII));
            byte[] challenge = new byte[32];
            new SecureRandom().nextBytes(challenge);
            output.write(HexFormat.of().formatHex(challenge));
            output.write('\n');
            output.flush();
            String serverProof = readLine(input, 64);
            if (serverProof.length() != 64 || !MessageDigest.isEqual(
                    HexFormat.of().parseHex(serverProof), proof(challenge, "server"))) {
                throw new IOException("Launcher-Verbindung konnte nicht authentifiziert werden");
            }
            output.write(HexFormat.of().formatHex(proof(challenge, "client")));
            output.write('\n');
            for (int i = 0; i < batch.size(); i++) {
                if (i > 0) output.write(',');
                output.write(batch.get(i).toString().replace("-", ""));
            }
            output.write('\n');
            output.flush();
            String response = readLine(input, batch.size() * 2 - 1);
            if (response.length() != batch.size() * 2 - 1) throw new IOException("Ungültige Badge-Antwort");
            int[] results = new int[batch.size()];
            for (int i = 0; i < batch.size(); i++) {
                char value = response.charAt(i * 2);
                if ((value < '0' || value > '7') || (i > 0 && response.charAt(i * 2 - 1) != ',')) {
                    throw new IOException("Ungültige Badge-Antwort");
                }
                results[i] = value - '0';
            }
            return results;
        }
    }

    private byte[] proof(byte[] challenge, String role) throws GeneralSecurityException {
        Mac mac = Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(secret, "HmacSHA256"));
        mac.update(role.getBytes(StandardCharsets.US_ASCII));
        return mac.doFinal(challenge);
    }

    private static String readLine(BufferedReader input, int limit) throws IOException {
        var result = new StringBuilder(limit);
        while (true) {
            int value = input.read();
            if (value == '\n') return result.toString();
            if (value < 0 || result.length() == limit) throw new IOException("Ungültige Launcher-Antwort");
            result.append((char) value);
        }
    }
}

package de.polskalauncher;

import java.io.BufferedWriter;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.HexFormat;
import java.util.concurrent.atomic.AtomicReference;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

public final class ServerPresence {
    private static final AtomicReference<String> SERVER = new AtomicReference<>("");
    private static final String PORT = System.getenv("POLSKALAUNCHER_PRESENCE_PORT");
    private static final String TOKEN = System.getenv("POLSKALAUNCHER_PRESENCE_TOKEN");

    static {
        if (PORT != null && TOKEN != null) {
            Thread worker = new Thread(ServerPresence::run, "PolskaLauncher-Serverstatus");
            worker.setDaemon(true);
            worker.start();
        }
    }

    private ServerPresence() {}

    public static void setServer(String server) {
        if (PORT != null && TOKEN != null) {
            if (server != null && server.equals(SERVER.get())) return;
            SERVER.set(server == null ? "" : server.codePoints()
                    .filter(codePoint -> !Character.isISOControl(codePoint))
                    .limit(120)
                    .collect(StringBuilder::new, StringBuilder::appendCodePoint, StringBuilder::append).toString());
        }
    }

    private static void run() {
        final int port;
        try {
            port = Integer.parseInt(PORT);
            if (port < 1 || port > 65535) throw new NumberFormatException("Port außerhalb des gültigen Bereichs");
        } catch (NumberFormatException exception) {
            System.err.println("[PolskaLauncher] Ungültiger Port für den Serverstatus: " + exception.getMessage());
            return;
        }

        boolean reported = false;
        while (!Thread.currentThread().isInterrupted()) {
            try (Socket socket = new Socket()) {
                socket.connect(new InetSocketAddress("127.0.0.1", port), 2000);
                socket.setSoTimeout(5000);
                var input = new BufferedReader(new InputStreamReader(socket.getInputStream(), StandardCharsets.US_ASCII));
                var output = new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.US_ASCII));
                byte[] challenge = new byte[32];
                new SecureRandom().nextBytes(challenge);
                output.write(HexFormat.of().formatHex(challenge));
                output.write('\n');
                output.flush();
                String serverProof = readProof(input);
                if (serverProof == null || serverProof.length() != 64 ||
                        !MessageDigest.isEqual(HexFormat.of().parseHex(serverProof), proof(challenge, "server"))) {
                    throw new IOException("Launcher-Verbindung konnte nicht authentifiziert werden");
                }
                output.write(HexFormat.of().formatHex(proof(challenge, "client")));
                output.write('\n');
                while (!Thread.currentThread().isInterrupted()) {
                    String encoded = Base64.getEncoder().encodeToString(SERVER.get().getBytes(StandardCharsets.UTF_8));
                    output.write(encoded);
                    output.write('\n');
                    output.flush();
                    reported = false;
                    Thread.sleep(1000);
                }
            } catch (IOException | GeneralSecurityException | IllegalArgumentException exception) {
                if (!reported) {
                    System.err.println("[PolskaLauncher] Serverstatus-Verbindung unterbrochen: " + exception.getMessage());
                    reported = true;
                }
                try {
                    Thread.sleep(3000);
                } catch (InterruptedException interrupted) {
                    Thread.currentThread().interrupt();
                }
            } catch (InterruptedException exception) {
                Thread.currentThread().interrupt();
            }
        }

    }

    private static byte[] proof(byte[] challenge, String role) throws GeneralSecurityException {
        Mac mac = Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(HexFormat.of().parseHex(TOKEN), "HmacSHA256"));
        mac.update(role.getBytes(StandardCharsets.US_ASCII));
        return mac.doFinal(challenge);
    }

    private static String readProof(BufferedReader input) throws IOException {
        var result = new StringBuilder(64);
        for (int i = 0; i <= 64; i++) {
            int value = input.read();
            if (value == '\n') return result.toString();
            if (value < 0 || i == 64) throw new IOException("Ungültige Launcher-Bestätigung");
            result.append((char) value);
        }
        throw new IOException("Ungültige Launcher-Bestätigung");
    }
}

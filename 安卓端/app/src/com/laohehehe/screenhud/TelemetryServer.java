package com.laohehehe.screenhud;

import android.os.SystemClock;
import android.util.Base64;
import android.util.Log;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketException;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * TCP listener for the ScreenHUD protocol (see Protocol.md in the repository root).
 * Each newline-delimited UTF-8 JSON line is parsed into a Frame and delivered to the listener.
 */
public final class TelemetryServer {

    public interface Listener {
        void onFrame(Frame frame);
        void onClientsChanged(int clients);
        void onError(String message);
    }

    public static final int DEFAULT_PORT = 9000;
    private static final int MAX_LINE_BYTES = 2 * 1024 * 1024;
    private static final String TAG = "ScreenHUD";

    private final int port;
    private final Listener listener;
    private final CopyOnWriteArrayList<Socket> clients = new CopyOnWriteArrayList<>();
    private final Object writeLock = new Object();
    private final ExecutorService commandExecutor = Executors.newSingleThreadExecutor(runnable -> {
        Thread thread = new Thread(runnable, "screenhud-commands");
        thread.setDaemon(true);
        return thread;
    });
    private volatile Socket activeSocket;
    private volatile boolean running;
    private volatile int clientCount;
    private volatile ServerSocket serverSocket;
    private Thread acceptThread;

    public TelemetryServer(int port, Listener listener) {
        this.port = port;
        this.listener = listener;
    }

    public void start() {
        if (running) return;
        running = true;
        acceptThread = new Thread(this::acceptLoop, "screenhud-accept");
        acceptThread.setDaemon(true);
        acceptThread.start();
    }

    public void stop() {
        running = false;
        ServerSocket ss = serverSocket;
        if (ss != null) {
            try { ss.close(); } catch (IOException ignored) { }
        }
        for (Socket s : clients) {
            try { s.close(); } catch (IOException ignored) { }
        }
        clients.clear();
        activeSocket = null;
        commandExecutor.shutdownNow();
        if (acceptThread != null) acceptThread.interrupt();
        updateClientCount();
    }

    /**
     * Sends a media-control command back to the Windows sender over the active connection.
     * Protocol (see Protocol.md): {"type":"command","action":"media.previous|media.playPause|media.next"}
     */
    public boolean sendCommand(String action) {
        if (!("media.previous".equals(action) || "media.playPause".equals(action) || "media.next".equals(action))) {
            return false;
        }
        final Socket socket = activeSocket;
        if (socket == null || socket.isClosed() || !socket.isConnected()) return false;
        final byte[] payload = ("{\"type\":\"command\",\"action\":\"" + action + "\"}\n")
                .getBytes(StandardCharsets.UTF_8);
        commandExecutor.execute(() -> {
            try {
                OutputStream out = socket.getOutputStream();
                synchronized (writeLock) {
                    out.write(payload);
                    out.flush();
                }
            } catch (IOException e) {
                Log.w(TAG, "failed to send " + action + ": " + e.getMessage());
            }
        });
        return true;
    }

    private void acceptLoop() {
        try {
            ServerSocket ss = new ServerSocket();
            ss.setReuseAddress(true);
            ss.bind(new InetSocketAddress(port), 4);
            serverSocket = ss;
            while (running) {
                final Socket socket = ss.accept();
                try { socket.setTcpNoDelay(true); } catch (SocketException ignored) { }
                clients.add(socket);
                updateClientCount();
                Thread reader = new Thread(() -> readLoop(socket), "screenhud-client");
                reader.setDaemon(true);
                reader.start();
            }
        } catch (IOException e) {
            if (running) {
                Log.e(TAG, "listen failed on port " + port, e);
                listener.onError("端口 " + port + " 监听失败：" + e.getMessage());
            }
        }
    }

    private void readLoop(Socket socket) {
        try (InputStream in = new BufferedInputStream(socket.getInputStream(), 64 * 1024)) {
            ByteArrayOutputStream line = new ByteArrayOutputStream(64 * 1024);
            CoverCache coverCache = new CoverCache();
            int b;
            while (running) {
                b = in.read();
                if (b == -1) break;
                if (b == '\n') {
                    if (line.size() > 0) {
                        byte[] raw = line.toByteArray();
                        line.reset();
                        handleLine(socket, raw, coverCache);
                    }
                } else if (b != '\r') {
                    if (line.size() >= MAX_LINE_BYTES) {
                        line.reset();
                    } else {
                        line.write(b);
                    }
                }
            }
        } catch (IOException ignored) {
        } finally {
            clients.remove(socket);
            try { socket.close(); } catch (IOException ignored) { }
            updateClientCount();
        }
    }

    private void updateClientCount() {
        int n = clients.size();
        if (n != clientCount) {
            clientCount = n;
            listener.onClientsChanged(n);
        }
    }

    private void handleLine(Socket socket, byte[] raw, CoverCache coverCache) {
        try {
            Frame frame = parse(new String(raw, StandardCharsets.UTF_8), coverCache);
            if (frame != null) {
                activeSocket = socket;
                listener.onFrame(frame);
            }
        } catch (Exception e) {
            Log.w(TAG, "ignored invalid frame: " + e.getMessage());
        }
    }

    static Frame parse(String line) throws JSONException {
        return parse(line, new CoverCache());
    }

    private static Frame parse(String line, CoverCache coverCache) throws JSONException {
        JSONObject root = new JSONObject(line);
        if (!"telemetry".equals(root.optString("type"))) return null;
        Frame f = new Frame();
        f.seq = root.optLong("seq");
        f.timestampMs = root.optLong("timestampMs");
        f.hostname = root.optString("hostname", "");
        Object background = root.opt("background");
        if (background instanceof String) {
            f.backgroundMode = (String) background;
        } else if (background instanceof JSONObject) {
            f.backgroundMode = ((JSONObject) background).optString("mode", null);
        }

        JSONObject cpu = root.optJSONObject("cpu");
        if (cpu != null) {
            f.cpuName = cpu.optString("name", "");
            f.physicalCores = cpu.optInt("physicalCores");
            f.logicalCores = cpu.optInt("logicalCores");
            f.cpuUsagePercent = cpu.optDouble("usagePercent", 0);
            JSONArray cores = cpu.optJSONArray("perCorePercent");
            if (cores != null) {
                double[] values = new double[cores.length()];
                for (int i = 0; i < values.length; i++) values[i] = cores.optDouble(i, 0);
                f.perCorePercent = values;
            }
            f.frequencyMhz = cpu.optDouble("frequencyMhz", 0);
            f.cpuTemperatureC = optDouble(cpu, "temperatureC");
        }

        JSONObject mem = root.optJSONObject("memory");
        if (mem != null) {
            f.memoryTotalBytes = mem.optLong("totalBytes");
            f.memoryUsedBytes = mem.optLong("usedBytes");
            f.memoryAvailableBytes = mem.optLong("availableBytes");
            f.memoryUsagePercent = mem.optDouble("usagePercent", 0);
        }

        JSONArray gpus = root.optJSONArray("gpus");
        if (gpus != null) {
            for (int i = 0; i < gpus.length(); i++) {
                JSONObject g = gpus.optJSONObject(i);
                if (g == null) continue;
                Frame.Gpu gpu = new Frame.Gpu();
                gpu.name = g.optString("name", "");
                gpu.vendor = g.optString("vendor", "");
                gpu.usagePercent = g.optDouble("usagePercent", 0);
                gpu.temperatureC = optDouble(g, "temperatureC");
                gpu.vramTotalBytes = optLong(g, "vramTotalBytes");
                gpu.vramUsedBytes = optLong(g, "vramUsedBytes");
                f.gpus.add(gpu);
            }
        }

        JSONObject smtc = root.optJSONObject("smtc");
        if (smtc == null) {
            coverCache.hash = "";
            coverCache.bytes = null;
        } else {
            f.smtcAvailable = smtc.optBoolean("available", false);
            if (!f.smtcAvailable) {
                coverCache.hash = "";
                coverCache.bytes = null;
            } else {
                f.smtcTitle = optString(smtc, "title");
                f.smtcArtist = optString(smtc, "artist");
                f.smtcAlbum = optString(smtc, "album");
                f.smtcStatus = optString(smtc, "playbackStatus");
                f.smtcSourceApp = optString(smtc, "sourceApp");
                Long pos = optLong(smtc, "positionMs");
                Long dur = optLong(smtc, "durationMs");
                f.smtcPositionMs = pos == null ? 0L : pos;
                f.smtcDurationMs = dur == null ? 0L : dur;
                // 发送端仅在有新封面时携带 base64；没有 base64 时沿用本连接缓存的上一张。
                // 字段缺省同样沿用（向前兼容）；显式 null 表示当前曲目没有封面。
                if (smtc.has("thumbnail")) {
                    JSONObject thumb = smtc.optJSONObject("thumbnail");
                    if (thumb == null) {
                        coverCache.hash = "";
                        coverCache.bytes = null;
                    } else {
                        String hash = thumb.optString("hash", "");
                        String b64 = thumb.optString("base64", "");
                        if (!b64.isEmpty()) {
                            try {
                                coverCache.bytes = Base64.decode(b64, Base64.DEFAULT);
                                coverCache.hash = hash;
                            } catch (IllegalArgumentException ignored) { }
                        }
                    }
                }
                if (coverCache.bytes != null) {
                    f.coverBytes = coverCache.bytes;
                    f.coverHash = coverCache.hash;
                }
            }
        }
        f.receivedAtElapsedMs = SystemClock.elapsedRealtime();
        return f;
    }

    private static Double optDouble(JSONObject o, String key) {
        if (o == null || !o.has(key) || o.isNull(key)) return null;
        double v = o.optDouble(key, Double.NaN);
        return Double.isNaN(v) ? null : v;
    }

    private static Long optLong(JSONObject o, String key) {
        if (o == null || !o.has(key) || o.isNull(key)) return null;
        return o.optLong(key);
    }

    private static String optString(JSONObject o, String key) {
        if (o == null || !o.has(key) || o.isNull(key)) return null;
        return o.optString(key, null);
    }

    /** 每条接收连接独立的封面缓存：base64 省略帧沿用上一张，直到收到新封面或显式 null。 */
    private static final class CoverCache {
        String hash = "";
        byte[] bytes;
    }
}

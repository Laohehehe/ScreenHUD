package com.laohehehe.screenhud;

import android.app.Activity;
import android.graphics.Color;
import android.os.Bundle;
import android.view.View;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;

import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.util.Collections;

/**
 * Full-screen, landscape, keep-awake display activity.
 * The status bar and navigation bar are hidden; the TCP listener runs for the lifetime of the activity.
 */
public final class MainActivity extends Activity implements TelemetryServer.Listener {

    private HudView hudView;
    private TelemetryServer server;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        Window window = getWindow();
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        window.setDecorFitsSystemWindows(false);
        WindowManager.LayoutParams lp = window.getAttributes();
        lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        window.setAttributes(lp);
        window.setStatusBarColor(Color.TRANSPARENT);
        window.setNavigationBarColor(Color.TRANSPARENT);

        hudView = new HudView(this);
        hudView.setEndpoint(localIpv4(), TelemetryServer.DEFAULT_PORT);
        setContentView(hudView);
        hideSystemBars();

        server = new TelemetryServer(TelemetryServer.DEFAULT_PORT, this);
        server.start();
        hudView.setMediaCommandListener(new HudView.MediaCommandListener() {
            @Override
            public boolean send(String action) {
                return server.sendCommand(action);
            }
        });
    }

    private void hideSystemBars() {
        WindowInsetsController controller = getWindow().getInsetsController();
        if (controller != null) {
            controller.hide(WindowInsets.Type.statusBars() | WindowInsets.Type.navigationBars());
            controller.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
        }
        View decor = getWindow().getDecorView();
        decor.setSystemUiVisibility(
                View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
                        | View.SYSTEM_UI_FLAG_FULLSCREEN
                        | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                        | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                        | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                        | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) hideSystemBars();
    }

    @Override
    protected void onResume() {
        super.onResume();
        hudView.setEndpoint(localIpv4(), TelemetryServer.DEFAULT_PORT);
        hudView.onResume();
        hideSystemBars();
    }

    @Override
    protected void onPause() {
        hudView.onPause();
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (server != null) server.stop();
        super.onDestroy();
    }

    @Override
    public void onFrame(final Frame frame) {
        runOnUiThread(new Runnable() {
            @Override public void run() { hudView.setFrame(frame); }
        });
    }

    @Override
    public void onClientsChanged(final int clients) {
        runOnUiThread(new Runnable() {
            @Override public void run() { hudView.setClientCount(clients); }
        });
    }

    @Override
    public void onError(final String message) {
        runOnUiThread(new Runnable() {
            @Override public void run() { hudView.setError(message); }
        });
    }

    /** The Wi-Fi IPv4 address of this device (the address to enter on the Windows sender). */
    private String localIpv4() {
        try {
            String fallback = null;
            for (NetworkInterface nif : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!nif.isUp() || nif.isLoopback()) continue;
                for (InetAddress addr : Collections.list(nif.getInetAddresses())) {
                    if (addr instanceof Inet4Address && !addr.isLoopbackAddress()) {
                        if (nif.getName().startsWith("wlan")) return addr.getHostAddress();
                        if (fallback == null) fallback = addr.getHostAddress();
                    }
                }
            }
            if (fallback != null) return fallback;
        } catch (Exception ignored) { }
        return "127.0.0.1";
    }
}

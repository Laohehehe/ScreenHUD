package com.laohehehe.screenhud;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RadialGradient;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.os.SystemClock;
import android.text.TextPaint;
import android.text.TextUtils;
import android.view.Choreographer;
import android.view.View;

import java.util.Calendar;
import java.util.Locale;

/**
 * The whole dashboard, drawn natively on one Canvas. The logical coordinate system is the
 * 2340x1080 landscape design (see 安卓端/design/ui-preview.html) and is scaled to the view size.
 */
public final class HudView extends View implements Choreographer.FrameCallback {

    private static final float CANVAS_W = 2340f;
    private static final float CANVAS_H = 1080f;

    private static final int C_BG = 0xFF06080B;
    private static final int C_INK = 0xFFF5F8FB;
    private static final int C_INK2 = 0xFFAAB7C7;
    private static final int C_INK3 = 0xFF738091;
    private static final int C_ACCENT = 0xFF5EEAD4;
    private static final int C_WARN = 0xFFFBBF24;
    private static final int C_STAT = 0xFFE9EFF6;
    private static final int C_LINE = 0x11FFFFFF;
    private static final int C_TRACK = 0x0CFFFFFF;
    private static final int C_DIM_DOT = 0xFF64748B;
    private static final int C_COVER_BG = 0xFF0F141A;
    private static final int C_ARTIST = 0xFFC3CEDB;
    private static final long DISCONNECT_RESET_MS = 10_000L;

    private static final String[] WEEKDAYS = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

    private final Paint fillPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint strokePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint bitmapPaint = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG);
    private final Paint glowPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path clipPath = new Path();
    private final RectF rect = new RectF();

    private final TextPaint pEyebrow;
    private final TextPaint pCpuName;
    private final TextPaint pBig;
    private final TextPaint pBigUnit;
    private final TextPaint pStatLabel;
    private final TextPaint pStatValue;
    private final TextPaint pSub;
    private final TextPaint pBigMid;
    private final TextPaint pBigMidUnit;
    private final TextPaint pPlaying;
    private final TextPaint pTitle;
    private final TextPaint pArtist;
    private final TextPaint pAlbum;
    private final TextPaint pTime;
    private final TextPaint pClock;
    private final TextPaint pDate;
    private final TextPaint pSource;
    private final TextPaint pMeta;
    private final TextPaint pMetaDim;
    private final TextPaint pWaitEyebrow;
    private final TextPaint pWaitTitle;
    private final TextPaint pWaitAddr;
    private final TextPaint pWaitPort;
    private final TextPaint pWaitSub;

    private final Shader cardCpu;
    private final Shader cardMem;
    private final Shader cardGpu;
    private final Shader cardNow;
    private final Shader coreFill;
    private final Shader memFill;
    private final Shader gpuFill;
    private final Shader progressFill;
    private final Shader glowA;
    private final Shader glowB;
    private final Shader glowC;
    private final Shader vignette;

    private Frame frame;
    private boolean hasFrame;
    private int clientCount;
    private String errorMessage;
    private String deviceIp = "127.0.0.1";
    private int port = TelemetryServer.DEFAULT_PORT;
    private long lastFrameElapsedMs;
    private boolean resumed;
    private long lastNanos;
    private long lastDrawNanos;
    private String coverHash;
    private Bitmap coverBitmap;
    private Bitmap backgroundBitmap;
    private Bitmap cardBitmap;

    private float targetCpu;
    private float targetFreqGhz;
    private float targetTemp;
    private float targetMem;
    private float targetGpu;
    private float targetGpuTemp;
    private float targetVram;
    private boolean hasCpuTemp;
    private boolean hasGpu;
    private boolean hasGpuTemp;
    private boolean hasVram;
    private float[] targetCores = new float[0];

    private float animCpu;
    private float animFreqGhz;
    private float animTemp;
    private float animMem;
    private float animGpu;
    private float animGpuTemp;
    private float animVram;
    private float[] animCores = new float[0];
    private boolean animReady;

    public HudView(Context context) {
        super(context);
        setBackground(null);

        pEyebrow = textPaint("sans-serif-medium", Typeface.NORMAL, 28f, C_INK2);
        pEyebrow.setLetterSpacing(0.14f);
        pCpuName = textPaint("sans-serif", Typeface.NORMAL, 26f, C_INK3);
        pBig = textPaint("sans-serif-light", Typeface.NORMAL, 200f, 0xFFFFFFFF);
        pBig.setLetterSpacing(-0.03f);
        pBigUnit = textPaint("sans-serif-light", Typeface.NORMAL, 60f, C_INK2);
        pStatLabel = textPaint("sans-serif", Typeface.NORMAL, 26f, C_INK3);
        pStatLabel.setLetterSpacing(0.12f);
        pStatValue = textPaint("sans-serif", Typeface.NORMAL, 44f, C_STAT);
        pSub = textPaint("sans-serif", Typeface.NORMAL, 26f, C_INK3);
        pBigMid = textPaint("sans-serif-light", Typeface.NORMAL, 116f, 0xFFFFFFFF);
        pBigMid.setLetterSpacing(-0.03f);
        pBigMidUnit = textPaint("sans-serif-light", Typeface.NORMAL, 34.8f, C_INK2);
        pPlaying = textPaint("sans-serif", Typeface.NORMAL, 28f, C_ACCENT);
        pTitle = textPaint("sans-serif", Typeface.BOLD, 60f, 0xFFFFFFFF);
        pArtist = textPaint("sans-serif", Typeface.NORMAL, 42f, C_ARTIST);
        pAlbum = textPaint("sans-serif", Typeface.NORMAL, 32f, C_INK3);
        pTime = textPaint("sans-serif", Typeface.NORMAL, 28f, C_INK2);
        pClock = textPaint("sans-serif-light", Typeface.NORMAL, 172f, 0xFFFFFFFF);
        pClock.setLetterSpacing(-0.025f);
        pDate = textPaint("sans-serif", Typeface.NORMAL, 40f, C_INK2);
        pDate.setLetterSpacing(0.04f);
        pSource = textPaint("sans-serif-medium", Typeface.NORMAL, 30f, C_INK2);
        pSource.setLetterSpacing(0.2f);
        pMeta = textPaint("sans-serif", Typeface.NORMAL, 26f, C_INK2);
        pMetaDim = textPaint("sans-serif", Typeface.NORMAL, 26f, C_INK3);
        pWaitEyebrow = textPaint("sans-serif-medium", Typeface.NORMAL, 28f, C_INK3);
        pWaitEyebrow.setLetterSpacing(0.32f);
        pWaitTitle = textPaint("sans-serif-medium", Typeface.NORMAL, 58f, C_INK);
        pWaitTitle.setLetterSpacing(0.08f);
        pWaitAddr = textPaint("sans-serif-light", Typeface.NORMAL, 92f, 0xFFFFFFFF);
        pWaitPort = textPaint("sans-serif-light", Typeface.NORMAL, 92f, C_INK3);
        pWaitSub = textPaint("sans-serif", Typeface.NORMAL, 28f, C_INK3);
        pWaitSub.setLetterSpacing(0.08f);

        cardCpu = cardShader(620f, 72f, 900f, 564f);
        cardMem = cardShader(620f, 660f, 438f, 348f);
        cardGpu = cardShader(1082f, 660f, 438f, 348f);
        cardNow = cardShader(1568f, 72f, 700f, 936f);

        coreFill = new LinearGradient(0f, 403f, 0f, 593f,
                new int[] { 0xFF8CF5E7, 0xFF2DD4BF, 0x6B2DD4BF },
                new float[] { 0f, 0.62f, 1f }, Shader.TileMode.CLAMP);
        memFill = new LinearGradient(661f, 0f, 1017f, 0f,
                new int[] { 0xFF2DD4BF, 0xFF8CF5E7 },
                new float[] { 0f, 1f }, Shader.TileMode.CLAMP);
        gpuFill = new LinearGradient(1123f, 0f, 1479f, 0f,
                new int[] { 0xFF38BDF8, 0xFF7DD3FC },
                new float[] { 0f, 1f }, Shader.TileMode.CLAMP);
        progressFill = new LinearGradient(1613f, 0f, 2223f, 0f,
                new int[] { 0xFF2DD4BF, 0xFF8CF5E7 },
                new float[] { 0f, 1f }, Shader.TileMode.CLAMP);

        glowA = new RadialGradient(0f, 0f, 1f,
                new int[] { 0x2B2DD4BF, 0x002DD4BF }, new float[] { 0f, 0.62f }, Shader.TileMode.CLAMP);
        glowB = new RadialGradient(0f, 0f, 1f,
                new int[] { 0x1F60A5FA, 0x0060A5FA }, new float[] { 0f, 0.58f }, Shader.TileMode.CLAMP);
        glowC = new RadialGradient(0f, 0f, 1f,
                new int[] { 0x1A6366F1, 0x006366F1 }, new float[] { 0f, 0.62f }, Shader.TileMode.CLAMP);
        vignette = new RadialGradient(0f, 0f, 1f,
                new int[] { 0x00000000, 0x00000000, 0x52000000 },
                new float[] { 0f, 0.62f, 1f }, Shader.TileMode.CLAMP);
    }

    // ------------------------------------------------------------------ public API

    public void setEndpoint(String ip, int newPort) {
        if (ip != null && !ip.isEmpty()) deviceIp = ip;
        port = newPort;
        invalidate();
    }

    public void setClientCount(int count) {
        clientCount = count;
        invalidate();
    }

    public void setError(String message) {
        errorMessage = message;
        invalidate();
    }

    public void setFrame(Frame f) {
        if (f == null) return;
        frame = f;
        hasFrame = true;
        lastFrameElapsedMs = SystemClock.elapsedRealtime();

        targetCpu = clamp(f.cpuUsagePercent, 0f, 100f);
        targetFreqGhz = (float) (f.frequencyMhz / 1000.0);
        hasCpuTemp = f.cpuTemperatureC != null;
        if (hasCpuTemp) targetTemp = clamp(f.cpuTemperatureC.floatValue(), -40f, 150f);
        targetMem = clamp(f.memoryUsagePercent, 0f, 100f);

        if (!f.gpus.isEmpty()) {
            Frame.Gpu gpu = f.gpus.get(0);
            hasGpu = true;
            targetGpu = clamp((float) gpu.usagePercent, 0f, 100f);
            hasGpuTemp = gpu.temperatureC != null;
            if (hasGpuTemp) targetGpuTemp = clamp(gpu.temperatureC.floatValue(), -40f, 150f);
            hasVram = gpu.vramTotalBytes != null && gpu.vramUsedBytes != null && gpu.vramTotalBytes > 0L;
            if (hasVram) targetVram = clamp(gpu.vramUsedBytes * 100.0 / gpu.vramTotalBytes, 0f, 100f);
        } else {
            hasGpu = false;
            hasGpuTemp = false;
            hasVram = false;
        }

        int n = f.perCorePercent == null ? 0 : f.perCorePercent.length;
        if (targetCores.length != n) {
            float[] oldAnim = animCores;
            targetCores = new float[n];
            animCores = new float[n];
            for (int i = 0; i < n && i < oldAnim.length; i++) animCores[i] = oldAnim[i];
        }
        for (int i = 0; i < n; i++) targetCores[i] = clamp((float) f.perCorePercent[i], 0f, 100f);

        if (f.smtcAvailable) {
            if (f.coverBytes != null && f.coverBytes.length > 0) {
                String h = f.coverHash == null ? "" : f.coverHash;
                if (coverBitmap == null || !h.equals(coverHash)) {
                    try {
                        Bitmap bmp = BitmapFactory.decodeByteArray(f.coverBytes, 0, f.coverBytes.length);
                        if (bmp != null) {
                            coverBitmap = bmp;
                            coverHash = h;
                        }
                    } catch (Throwable ignored) { }
                }
            } else {
                coverBitmap = null;
                coverHash = null;
            }
        } else {
            coverBitmap = null;
            coverHash = null;
        }

        errorMessage = null;
        if (!animReady) {
            animCpu = targetCpu;
            animFreqGhz = targetFreqGhz;
            animTemp = targetTemp;
            animMem = targetMem;
            animGpu = targetGpu;
            animGpuTemp = targetGpuTemp;
            animVram = targetVram;
            System.arraycopy(targetCores, 0, animCores, 0, targetCores.length);
            animReady = true;
        }
        invalidate();
    }

    public void onResume() {
        resumed = true;
        lastNanos = 0L;
        lastDrawNanos = 0L;
        Choreographer.getInstance().postFrameCallback(this);
    }

    public void onPause() {
        resumed = false;
        Choreographer.getInstance().removeFrameCallback(this);
    }

    @Override
    public void doFrame(long frameTimeNanos) {
        if (!resumed) return;
        long now = System.nanoTime();
        float dt = lastNanos == 0L ? 0f : Math.min(0.1f, (float) ((now - lastNanos) / 1_000_000_000.0));
        lastNanos = now;
        float k = dt <= 0f ? 1f : 1f - (float) Math.exp(-dt / 0.14);
        animCpu += (targetCpu - animCpu) * k;
        animFreqGhz += (targetFreqGhz - animFreqGhz) * k;
        animTemp += (targetTemp - animTemp) * k;
        animMem += (targetMem - animMem) * k;
        animGpu += (targetGpu - animGpu) * k;
        animGpuTemp += (targetGpuTemp - animGpuTemp) * k;
        animVram += (targetVram - animVram) * k;
        int n = Math.min(animCores.length, targetCores.length);
        for (int i = 0; i < n; i++) animCores[i] += (targetCores[i] - animCores[i]) * k;

        // No frames for 10s: leave the dashboard and go back to the waiting screen. The TCP
        // listener keeps running, so the next frame shows the dashboard again automatically.
        if (hasFrame && SystemClock.elapsedRealtime() - lastFrameElapsedMs > DISCONNECT_RESET_MS) {
            resetToWaiting();
        }

        // Throttle redraws: 20fps while values are settling (under a second after each frame),
        // 4fps while the dashboard is idle (so the clock seconds tick), 10fps for the waiting pulse.
        boolean settling = isSettling();
        long intervalNanos = !hasFrame ? 100_000_000L : (settling ? 50_000_000L : 250_000_000L);
        if (now - lastDrawNanos >= intervalNanos) {
            lastDrawNanos = now;
            invalidate();
        }
        Choreographer.getInstance().postFrameCallback(this);
    }

    private void resetToWaiting() {
        hasFrame = false;
        frame = null;
        animReady = false;
        if (coverBitmap != null) coverBitmap.recycle();
        coverBitmap = null;
        coverHash = null;
        errorMessage = null;
        lastDrawNanos = 0L;
        invalidate();
    }

    private boolean isSettling() {
        if (Math.abs(targetCpu - animCpu) > 0.1f) return true;
        if (Math.abs(targetFreqGhz - animFreqGhz) > 0.01f) return true;
        if (Math.abs(targetTemp - animTemp) > 0.2f) return true;
        if (Math.abs(targetMem - animMem) > 0.05f) return true;
        if (Math.abs(targetGpu - animGpu) > 0.1f) return true;
        if (Math.abs(targetGpuTemp - animGpuTemp) > 0.2f) return true;
        if (Math.abs(targetVram - animVram) > 0.1f) return true;
        int n = Math.min(animCores.length, targetCores.length);
        for (int i = 0; i < n; i++) {
            if (Math.abs(targetCores[i] - animCores[i]) > 0.2f) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ drawing

    @Override
    protected void onSizeChanged(int w, int h, int oldw, int oldh) {
        super.onSizeChanged(w, h, oldw, oldh);
        if (w <= 0 || h <= 0) return;
        // Static layers rendered once: the background (always shown) and the four cards
        // (shown only after telemetry has arrived).
        if (backgroundBitmap != null) backgroundBitmap.recycle();
        if (cardBitmap != null) cardBitmap.recycle();
        backgroundBitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888);
        Canvas bg = new Canvas(backgroundBitmap);
        bg.scale(w / CANVAS_W, h / CANVAS_H);
        drawBackground(bg);
        cardBitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888);
        Canvas cards = new Canvas(cardBitmap);
        cards.scale(w / CANVAS_W, h / CANVAS_H);
        drawCards(cards);
    }

    private void drawCards(Canvas c) {
        drawCard(c, 620f, 72f, 900f, 564f, cardCpu);
        drawCard(c, 620f, 660f, 438f, 348f, cardMem);
        drawCard(c, 1082f, 660f, 438f, 348f, cardGpu);
        drawCard(c, 1568f, 72f, 700f, 936f, cardNow);
    }

    @Override
    protected void onDraw(Canvas canvas) {
        float sx = getWidth() / CANVAS_W;
        float sy = getHeight() / CANVAS_H;
        Frame f = frame;
        boolean dashboard = hasFrame && f != null;
        boolean haveCache = backgroundBitmap != null && cardBitmap != null;
        if (haveCache) {
            canvas.drawBitmap(backgroundBitmap, 0f, 0f, null);
            if (dashboard) canvas.drawBitmap(cardBitmap, 0f, 0f, null);
        }
        canvas.save();
        canvas.scale(sx, sy);
        if (!haveCache) {
            drawBackground(canvas);
            if (dashboard) drawCards(canvas);
        }
        if (dashboard) {
            drawDashboard(canvas, f);
        } else {
            drawWaiting(canvas);
        }
        canvas.restore();
    }

    private void drawBackground(Canvas c) {
        c.drawColor(C_BG);
        drawGlow(c, 187f, -162f, 1250f, 900f, glowA);
        drawGlow(c, 2293f, -54f, 1100f, 780f, glowB);
        drawGlow(c, 1287f, 1350f, 1300f, 900f, glowC);
        drawGlow(c, 1170f, 540f, 1170f, 540f, vignette);
    }

    private void drawGlow(Canvas c, float cx, float cy, float rx, float ry, Shader shader) {
        c.save();
        c.translate(cx, cy);
        c.scale(rx, ry);
        glowPaint.setShader(shader);
        // draw a rectangle so CLAMP extends the last stop across the whole canvas (no hard ellipse edge)
        c.drawRect(-4f, -4f, 4f, 4f, glowPaint);
        c.restore();
    }

    private void drawCard(Canvas c, float x, float y, float w, float h, Shader shader) {
        fillPaint.setShader(shader);
        fillPaint.setAlpha(255);
        c.drawRoundRect(x, y, x + w, y + h, 48f, 48f, fillPaint);
        fillPaint.setShader(null);
        strokePaint.setShader(null);
        strokePaint.setStyle(Paint.Style.STROKE);
        strokePaint.setStrokeWidth(1f);
        strokePaint.setColor(C_LINE);
        c.drawRoundRect(x + 0.5f, y + 0.5f, x + w - 0.5f, y + h - 0.5f, 47.5f, 47.5f, strokePaint);
    }

    private void drawDashboard(Canvas c, Frame f) {
        drawLeftColumn(c, f);
        drawCpuCard(c, f);
        drawMemoryCard(c, f);
        drawGpuCard(c, f);
        drawNowPlaying(c, f);
    }

    private void drawLeftColumn(Canvas c, Frame f) {
        boolean fresh = clientCount > 0 && (SystemClock.elapsedRealtime() - lastFrameElapsedMs) < 3500L;
        float dotX = 79f;
        float dotY = 106f;
        fillPaint.setShader(null);
        if (fresh) {
            fillPaint.setColor(0x105EEAD4);
            c.drawCircle(dotX, dotY, 19f, fillPaint);
            fillPaint.setColor(0x1F5EEAD4);
            c.drawCircle(dotX, dotY, 13f, fillPaint);
            fillPaint.setColor(C_ACCENT);
        } else {
            fillPaint.setColor(C_DIM_DOT);
        }
        c.drawCircle(dotX, dotY, 7f, fillPaint);

        String host = f.hostname == null ? "" : f.hostname.toUpperCase(Locale.ROOT);
        if (host.isEmpty()) host = "PC";
        drawText(c, pSource, host, 102f, 118f);

        Calendar cal = Calendar.getInstance();
        String clock = two(cal.get(Calendar.HOUR_OF_DAY)) + ":" + two(cal.get(Calendar.MINUTE)) + ":"
                + two(cal.get(Calendar.SECOND));
        // HH:mm:ss no longer fits at 172px inside the left column: shrink it to fit the width.
        pClock.setTextSize(172f);
        float clockWidth = pClock.measureText(clock);
        float maxClockWidth = 516f;
        if (clockWidth > maxClockWidth) {
            pClock.setTextSize(172f * maxClockWidth / clockWidth);
        }
        drawText(c, pClock, clock, 72f, 322f);
        String date = (cal.get(Calendar.MONTH) + 1) + "月" + cal.get(Calendar.DAY_OF_MONTH) + "日 "
                + WEEKDAYS[cal.get(Calendar.DAY_OF_WEEK) - 1];
        drawText(c, pDate, date, 72f, 400f);
    }

    private void drawCpuCard(Canvas c, Frame f) {
        drawText(c, pEyebrow, "CPU", 669f, 143f);
        drawEllipsizedRight(c, pCpuName, f.cpuName == null ? "" : f.cpuName, 1471f, 147f, 600f);

        String pct = Integer.toString(Math.round(animCpu));
        drawText(c, pBig, pct, 669f, 348f);
        drawText(c, pBigUnit, "%", 669f + pBig.measureText(pct) + 6f, 348f);

        drawStat(c, "频率", String.format(Locale.US, "%.2f GHz", animFreqGhz), 1471f, 256f, C_STAT);
        if (hasCpuTemp) {
            int color = animTemp >= 80f ? C_WARN : C_STAT;
            drawStat(c, "温度", Math.round(animTemp) + " °C", 1471f, 331f, color);
        } else {
            drawStat(c, "温度", "—", 1471f, 331f, C_INK3);
        }

        int n = animCores.length;
        if (n > 0) {
            float chartX = 669f;
            float chartW = 802f;
            float chartTop = 403.1f;
            float chartBottom = 593.1f;
            float chartH = chartBottom - chartTop;
            float gap = n > 20 ? 4f : 12f;
            float barW = (chartW - gap * (n - 1)) / n;
            if (barW < 2f) {
                gap = 1f;
                barW = (chartW - gap * (n - 1)) / n;
            }
            float radius = Math.min(10f, barW * 0.35f);
            fillPaint.setShader(null);
            for (int i = 0; i < n; i++) {
                float x = chartX + i * (barW + gap);
                rect.set(x, chartTop, x + barW, chartBottom);
                fillPaint.setColor(C_TRACK);
                c.drawRoundRect(rect, radius, radius, fillPaint);
                float frac = clamp(animCores[i], 0f, 100f) / 100f;
                float fh = Math.max(4f, chartH * frac);
                rect.set(x, chartBottom - fh, x + barW, chartBottom);
                fillPaint.setShader(coreFill);
                fillPaint.setAlpha(255);
                c.drawRoundRect(rect, Math.min(9f, barW * 0.3f), Math.min(9f, barW * 0.3f), fillPaint);
                fillPaint.setShader(null);
            }
        }
    }

    private void drawStat(Canvas c, String label, String value, float rightX, float baseline, int valueColor) {
        pStatValue.setColor(valueColor);
        float valueW = pStatValue.measureText(value);
        drawTextRight(c, pStatValue, value, rightX, baseline);
        drawTextRight(c, pStatLabel, label, rightX - valueW - 18f, baseline);
    }

    private void drawMemoryCard(Canvas c, Frame f) {
        drawText(c, pEyebrow, "内存", 661f, 727f);
        String total = gb(f.memoryUsedBytes) + " / " + gb(f.memoryTotalBytes) + " GB";
        drawEllipsizedRight(c, pSub, total, 1017f, 727f, 230f);

        String pct = String.format(Locale.US, "%.1f", animMem);
        drawText(c, pBigMid, pct, 661f, 850f);
        drawText(c, pBigMidUnit, "%", 661f + pBigMid.measureText(pct) + 4f, 850f);

        fillPaint.setShader(null);
        rect.set(661f, 961.1f, 1017f, 971.1f);
        fillPaint.setColor(C_TRACK);
        c.drawRoundRect(rect, 5f, 5f, fillPaint);
        float fillW = 356f * clamp(animMem, 0f, 100f) / 100f;
        if (fillW > 0.5f) {
            rect.set(661f, 961.1f, 661f + fillW, 971.1f);
            fillPaint.setShader(memFill);
            fillPaint.setAlpha(255);
            c.drawRoundRect(rect, 5f, 5f, fillPaint);
            fillPaint.setShader(null);
        }
    }

    private void drawGpuCard(Canvas c, Frame f) {
        drawText(c, pEyebrow, "GPU", 1123f, 726f);
        Frame.Gpu gpu = f.gpus.isEmpty() ? null : f.gpus.get(0);
        fillPaint.setShader(null);
        if (gpu != null) {
            drawEllipsizedRight(c, pSub, trimGpuName(gpu.name), 1479f, 726f, 250f);

            String pct = Integer.toString(Math.round(animGpu));
            drawText(c, pBigMid, pct, 1123f, 850f);
            drawText(c, pBigMidUnit, "%", 1123f + pBigMid.measureText(pct) + 4f, 850f);

            rect.set(1123f, 908.1f, 1479f, 918.1f);
            fillPaint.setColor(C_TRACK);
            c.drawRoundRect(rect, 5f, 5f, fillPaint);
            float fillW = 356f * clamp(animGpu, 0f, 100f) / 100f;
            if (fillW > 0.5f) {
                rect.set(1123f, 908.1f, 1123f + fillW, 918.1f);
                fillPaint.setShader(gpuFill);
                fillPaint.setAlpha(255);
                c.drawRoundRect(rect, 5f, 5f, fillPaint);
                fillPaint.setShader(null);
            }

            if (hasGpuTemp) {
                drawText(c, pMeta, Math.round(animGpuTemp) + " °C", 1123f, 967f);
            } else {
                drawText(c, pMeta, "— °C", 1123f, 967f);
            }
            if (hasVram && gpu.vramTotalBytes != null && gpu.vramUsedBytes != null) {
                String vram = gb(gpu.vramUsedBytes) + " / " + gb(gpu.vramTotalBytes) + " GB";
                drawTextRight(c, pMetaDim, vram, 1479f, 967f);
                drawTextRight(c, pMeta, "显存", 1479f - pMetaDim.measureText(vram) - 8f, 967f);
            }
        } else {
            drawEllipsizedRight(c, pSub, "未检测到", 1479f, 726f, 250f);
            drawText(c, pBigMid, "—", 1123f, 850f);
            rect.set(1123f, 908.1f, 1479f, 918.1f);
            fillPaint.setColor(C_TRACK);
            c.drawRoundRect(rect, 5f, 5f, fillPaint);
        }
    }

    private void drawNowPlaying(Canvas c, Frame f) {
        drawText(c, pEyebrow, "正在播放", 1613f, 142f);

        boolean available = f.smtcAvailable;
        boolean fresh = clientCount > 0 && (SystemClock.elapsedRealtime() - lastFrameElapsedMs) < 3500L;
        boolean playing = available && fresh && "Playing".equalsIgnoreCase(f.smtcStatus == null ? "" : f.smtcStatus);
        String stateText = available ? statusText(f.smtcStatus) : "暂无播放";
        float rightX = 2223f;
        float textLeft = rightX - pPlaying.measureText(stateText);
        float dotX = textLeft - 18f;
        float dotY = 132f;

        fillPaint.setShader(null);
        pPlaying.setColor(available && fresh ? C_ACCENT : C_INK3);
        if (playing) {
            fillPaint.setColor(0x1F5EEAD4);
            c.drawCircle(dotX, dotY, 11f, fillPaint);
            fillPaint.setColor(C_ACCENT);
        } else {
            fillPaint.setColor(C_INK3);
        }
        c.drawCircle(dotX, dotY, 6f, fillPaint);
        drawTextRight(c, pPlaying, stateText, rightX, 142f);

        float cx = 1668f;
        float cy = 179.5f;
        float cs = 500f;
        if (available && coverBitmap != null) {
            c.save();
            clipPath.reset();
            clipPath.addRoundRect(cx, cy, cx + cs, cy + cs, 36f, 36f, Path.Direction.CW);
            c.clipPath(clipPath);
            rect.set(cx, cy, cx + cs, cy + cs);
            c.drawBitmap(coverBitmap, null, rect, bitmapPaint);
            c.restore();
            strokePaint.setShader(null);
            strokePaint.setStyle(Paint.Style.STROKE);
            strokePaint.setStrokeWidth(1f);
            strokePaint.setColor(0x14FFFFFF);
            c.drawRoundRect(cx, cy, cx + cs, cy + cs, 36f, 36f, strokePaint);
        } else {
            fillPaint.setShader(null);
            fillPaint.setColor(C_COVER_BG);
            c.drawRoundRect(cx, cy, cx + cs, cy + cs, 36f, 36f, fillPaint);
        }

        String title = available
                ? (f.smtcTitle == null || f.smtcTitle.isEmpty() ? "未知标题" : f.smtcTitle)
                : "暂无播放";
        drawEllipsizedLeft(c, pTitle, title, 1613f, 768f, 610f);
        if (available) {
            drawEllipsizedLeft(c, pArtist, f.smtcArtist == null ? "" : f.smtcArtist, 1613f, 834f, 610f);
            drawEllipsizedLeft(c, pAlbum, f.smtcAlbum == null ? "" : f.smtcAlbum, 1613f, 888f, 610f);
        }

        long duration = available ? f.smtcDurationMs : 0L;
        long position = 0L;
        if (available) {
            position = f.smtcPositionMs;
            if (playing) position += SystemClock.elapsedRealtime() - lastFrameElapsedMs;
        }
        if (duration > 0L) position = Math.max(0L, Math.min(duration, position));

        fillPaint.setShader(null);
        rect.set(1613f, 910.1f, 2223f, 918.1f);
        fillPaint.setColor(C_TRACK);
        c.drawRoundRect(rect, 4f, 4f, fillPaint);
        if (duration > 0L) {
            float frac = (float) position / (float) duration;
            float fw = 610f * clamp(frac, 0f, 1f);
            if (fw > 0.5f) {
                rect.set(1613f, 910.1f, 1613f + fw, 918.1f);
                fillPaint.setShader(progressFill);
                fillPaint.setAlpha(255);
                c.drawRoundRect(rect, 4f, 4f, fillPaint);
                fillPaint.setShader(null);
            }
        }
        drawText(c, pTime, fmtTime(position), 1613f, 960f);
        drawTextRight(c, pTime, fmtTime(duration), 2223f, 960f);
    }

    private void drawWaiting(Canvas c) {
        long t = SystemClock.elapsedRealtime();
        float pulse = (t % 2200L) / 2200f;
        float radius = 15f + 12f * pulse;
        fillPaint.setShader(null);
        fillPaint.setColor(0x0F5EEAD4);
        c.drawCircle(1170f, 378f, radius + 10f, fillPaint);
        fillPaint.setColor(C_ACCENT);
        c.drawCircle(1170f, 378f, 8f, fillPaint);

        drawTextCenter(c, pWaitEyebrow, "SCREENHUD", 1170f, 470f);
        if (errorMessage != null) {
            pWaitTitle.setColor(C_WARN);
            drawTextCenter(c, pWaitTitle, "监听失败", 1170f, 566f);
            pWaitTitle.setColor(C_INK);
            CharSequence out = TextUtils.ellipsize(errorMessage, pWaitSub, 1700f, TextUtils.TruncateAt.END);
            c.drawText(out, 0, out.length(), 1170f - pWaitSub.measureText(out, 0, out.length()) / 2f, 636f, pWaitSub);
            drawAddressLine(c, 728f);
        } else {
            drawTextCenter(c, pWaitTitle, "等待电脑连接", 1170f, 566f);
            drawAddressLine(c, 688f);
            drawTextCenter(c, pWaitSub, "在 Windows 端填入此地址", 1170f, 764f);
        }
    }

    private void drawAddressLine(Canvas c, float baseline) {
        String ip = deviceIp == null ? "" : deviceIp;
        String suffix = ":" + port;
        float ipW = pWaitAddr.measureText(ip);
        float portW = pWaitPort.measureText(suffix);
        float start = 1170f - (ipW + portW) / 2f;
        c.drawText(ip, start, baseline, pWaitAddr);
        c.drawText(suffix, start + ipW, baseline, pWaitPort);
    }

    // ------------------------------------------------------------------ helpers

    private static TextPaint textPaint(String family, int style, float size, int color) {
        TextPaint p = new TextPaint(Paint.ANTI_ALIAS_FLAG | Paint.SUBPIXEL_TEXT_FLAG);
        p.setTypeface(Typeface.create(family, style));
        p.setTextSize(size);
        p.setColor(color);
        p.setTextAlign(Paint.Align.LEFT);
        return p;
    }

    private static Shader cardShader(float x, float y, float w, float h) {
        return new LinearGradient(x, y, x + w * 0.42f, y + h * 0.91f,
                new int[] { 0x0FFFFFFF, 0x06FFFFFF, 0x04FFFFFF },
                new float[] { 0f, 0.55f, 1f }, Shader.TileMode.CLAMP);
    }

    private static void drawText(Canvas c, TextPaint p, String s, float x, float baseline) {
        if (s == null || s.isEmpty()) return;
        p.setTextAlign(Paint.Align.LEFT);
        c.drawText(s, x, baseline, p);
    }

    private static void drawTextRight(Canvas c, TextPaint p, String s, float right, float baseline) {
        if (s == null || s.isEmpty()) return;
        p.setTextAlign(Paint.Align.LEFT);
        c.drawText(s, right - p.measureText(s), baseline, p);
    }

    private static void drawTextCenter(Canvas c, TextPaint p, String s, float cx, float baseline) {
        if (s == null || s.isEmpty()) return;
        p.setTextAlign(Paint.Align.LEFT);
        c.drawText(s, cx - p.measureText(s) / 2f, baseline, p);
    }

    private static void drawEllipsizedLeft(Canvas c, TextPaint p, String s, float x, float baseline, float maxWidth) {
        if (s == null || s.isEmpty()) return;
        CharSequence out = TextUtils.ellipsize(s, p, maxWidth, TextUtils.TruncateAt.END);
        p.setTextAlign(Paint.Align.LEFT);
        c.drawText(out, 0, out.length(), x, baseline, p);
    }

    private static void drawEllipsizedRight(Canvas c, TextPaint p, String s, float right, float baseline, float maxWidth) {
        if (s == null || s.isEmpty()) return;
        CharSequence out = TextUtils.ellipsize(s, p, maxWidth, TextUtils.TruncateAt.END);
        p.setTextAlign(Paint.Align.LEFT);
        c.drawText(out, 0, out.length(), right - p.measureText(out, 0, out.length()), baseline, p);
    }

    private static String trimGpuName(String name) {
        if (name == null) return "";
        String s = name.replaceFirst("^NVIDIA GeForce ", "");
        s = s.replaceAll(" Laptop GPU$", " Laptop");
        s = s.replaceAll(" GPU$", "");
        return s.trim();
    }

    private static String statusText(String status) {
        if (status == null) return "未播放";
        switch (status) {
            case "Playing": return "播放中";
            case "Paused": return "已暂停";
            case "Stopped": return "已停止";
            case "Closed": return "未播放";
            case "Opened": return "已打开";
            case "Changing": return "切换中";
            default: return status;
        }
    }

    private static String gb(long bytes) {
        return String.format(Locale.US, "%.1f", bytes / 1_000_000_000.0);
    }

    private static String fmtTime(long ms) {
        long total = Math.max(0L, ms / 1000L);
        long m = total / 60L;
        long s = total % 60L;
        return (m < 10 ? "0" : "") + m + ":" + (s < 10 ? "0" : "") + s;
    }

    private static String two(int value) {
        return value < 10 ? "0" + value : Integer.toString(value);
    }

    private static float clamp(double value, float min, float max) {
        if (Double.isNaN(value) || Double.isInfinite(value)) return min;
        return (float) Math.max(min, Math.min(max, value));
    }
}

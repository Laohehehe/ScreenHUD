package com.laohehehe.screenhud;

import java.util.ArrayList;
import java.util.List;

/** One telemetry frame parsed from a single NDJSON line. */
public final class Frame {

    public static final class Gpu {
        public String name = "";
        public String vendor = "";
        public double usagePercent;
        public Double temperatureC;
        public Long vramTotalBytes;
        public Long vramUsedBytes;
    }

    public long seq;
    public long timestampMs;
    public long receivedAtElapsedMs;
    public String hostname = "";
    /** Background style from the Windows sender: "fluid" (default) or "static"; null when absent. */
    public String backgroundMode;

    public String cpuName = "";
    public int physicalCores;
    public int logicalCores;
    public double cpuUsagePercent;
    public double[] perCorePercent = new double[0];
    public double frequencyMhz;
    public Double cpuTemperatureC;

    public long memoryTotalBytes;
    public long memoryUsedBytes;
    public long memoryAvailableBytes;
    public double memoryUsagePercent;

    public final List<Gpu> gpus = new ArrayList<>();

    public boolean smtcAvailable;
    public String smtcTitle;
    public String smtcArtist;
    public String smtcAlbum;
    public String smtcStatus;
    public String smtcSourceApp;
    public long smtcPositionMs;
    public long smtcDurationMs;
    public String coverHash;
    public byte[] coverBytes;
}

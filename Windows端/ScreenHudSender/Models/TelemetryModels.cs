using System.Text.Json.Serialization;

namespace ScreenHudSender.Models;

/// <summary>每秒发送一帧的完整负载（NDJSON 的一行）。</summary>
public sealed class TelemetryPayload
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
    [JsonPropertyName("type")] public string Type { get; set; } = "telemetry";
    [JsonPropertyName("seq")] public long Seq { get; set; }
    [JsonPropertyName("timestampMs")] public long TimestampMs { get; set; }
    [JsonPropertyName("hostname")] public string Hostname { get; set; } = "";
    [JsonPropertyName("background")] public string Background { get; set; } = "fluid";
    [JsonPropertyName("cpu")] public CpuInfo Cpu { get; set; } = new();
    [JsonPropertyName("memory")] public MemoryInfo Memory { get; set; } = new();
    [JsonPropertyName("gpus")] public List<GpuInfo> Gpus { get; set; } = new();
    [JsonPropertyName("smtc")] public SmtcInfo Smtc { get; set; } = new();
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = new();
}

public sealed class CpuInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("physicalCores")] public int PhysicalCores { get; set; }
    [JsonPropertyName("logicalCores")] public int LogicalCores { get; set; }
    [JsonPropertyName("usagePercent")] public double UsagePercent { get; set; }
    [JsonPropertyName("perCorePercent")] public double[] PerCorePercent { get; set; } = Array.Empty<double>();
    [JsonPropertyName("frequencyMhz")] public double FrequencyMhz { get; set; }
    [JsonPropertyName("temperatureC")] public double? TemperatureC { get; set; }
}

public sealed class MemoryInfo
{
    [JsonPropertyName("totalBytes")] public long TotalBytes { get; set; }
    [JsonPropertyName("usedBytes")] public long UsedBytes { get; set; }
    [JsonPropertyName("availableBytes")] public long AvailableBytes { get; set; }
    [JsonPropertyName("usagePercent")] public double UsagePercent { get; set; }
}

public sealed class GpuInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("vendor")] public string Vendor { get; set; } = "";
    [JsonPropertyName("usagePercent")] public double? UsagePercent { get; set; }
    [JsonPropertyName("temperatureC")] public double? TemperatureC { get; set; }
    [JsonPropertyName("vramTotalBytes")] public long? VramTotalBytes { get; set; }
    [JsonPropertyName("vramUsedBytes")] public long? VramUsedBytes { get; set; }
    [JsonPropertyName("engines")] public Dictionary<string, double>? Engines { get; set; }
}

public sealed class SmtcInfo
{
    [JsonPropertyName("available")] public bool Available { get; set; }
    [JsonPropertyName("sourceApp")] public string? SourceApp { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("artist")] public string? Artist { get; set; }
    [JsonPropertyName("album")] public string? Album { get; set; }
    [JsonPropertyName("playbackStatus")] public string? PlaybackStatus { get; set; }
    [JsonPropertyName("positionMs")] public double? PositionMs { get; set; }
    [JsonPropertyName("durationMs")] public double? DurationMs { get; set; }
    [JsonPropertyName("thumbnail")] public ThumbnailInfo? Thumbnail { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class ThumbnailInfo
{
    [JsonPropertyName("mime")] public string Mime { get; set; } = "image/jpeg";
    [JsonPropertyName("width")] public int Width { get; set; }
    [JsonPropertyName("height")] public int Height { get; set; }
    [JsonPropertyName("hash")] public string Hash { get; set; } = "";
    [JsonPropertyName("base64")] public string Base64 { get; set; } = "";
}

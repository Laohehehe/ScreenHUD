using System.Text.Json.Serialization;

namespace ScreenHudSender.Models;

public sealed class AppSettings
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = "127.0.0.1";

    [JsonPropertyName("port")]
    public int Port { get; set; } = 9000;

    /// <summary>安卓端背景样式：fluid（默认，流体动态）或 static（静态）。</summary>
    [JsonPropertyName("background")]
    public string Background { get; set; } = "fluid";

    /// <summary>发送封面的最长边（px）：64–512，默认 128。</summary>
    [JsonPropertyName("coverClarityPx")]
    public int CoverClarityPx { get; set; } = 128;
}

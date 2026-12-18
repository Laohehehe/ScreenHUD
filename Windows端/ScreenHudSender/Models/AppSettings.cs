using System.Text.Json.Serialization;

namespace ScreenHudSender.Models;

public sealed class AppSettings
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = "127.0.0.1";

    [JsonPropertyName("port")]
    public int Port { get; set; } = 9000;
}

using System.Text.Json;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>设置持久化：%LOCALAPPDATA%\ScreenHUD\settings.json。</summary>
public static class SettingsStore
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenHUD");

    private static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    /// <summary>背景样式仅接受 static / fluid，其余一律按 fluid。</summary>
    public static string NormalizeBackground(string? background) =>
        string.Equals(background?.Trim(), "static", StringComparison.OrdinalIgnoreCase) ? "static" : "fluid";

    /// <summary>封面最长边 64–512px，并按滑块步进 16 取整。</summary>
    public static int NormalizeCoverClarity(int value)
    {
        value = Math.Clamp(value, 64, 512);
        var rounded = (int)Math.Round((value - 64) / 16.0, MidpointRounding.AwayFromZero) * 16 + 64;
        return Math.Clamp(rounded, 64, 512);
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (settings is not null)
                {
                    if (string.IsNullOrWhiteSpace(settings.Host))
                    {
                        settings.Host = "127.0.0.1";
                    }

                    if (settings.Port < 1 || settings.Port > 65535)
                    {
                        settings.Port = 9000;
                    }

                    settings.Background = NormalizeBackground(settings.Background);
                    settings.CoverClarityPx = NormalizeCoverClarity(settings.CoverClarityPx);
                    return settings;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("读取设置失败: " + ex.Message);
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DataDirectory);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsPath, json);
    }
}

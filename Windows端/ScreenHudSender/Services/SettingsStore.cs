using System.Text.Json;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>设置持久化：%LOCALAPPDATA%\ScreenHUD\settings.json。</summary>
public static class SettingsStore
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenHUD");

    private static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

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

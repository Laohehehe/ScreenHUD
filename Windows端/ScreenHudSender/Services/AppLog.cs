using System.Text;

namespace ScreenHudSender.Services;

/// <summary>极简本地日志（%LOCALAPPDATA%\ScreenHUD\screenhud.log），用于排查隐藏到托盘时的运行情况。</summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static string LogPath => Path.Combine(SettingsStore.DataDirectory, "screenhud.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.DataDirectory);
                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // 日志失败不影响主功能
        }
    }
}

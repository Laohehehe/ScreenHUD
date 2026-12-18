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
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.DataDirectory);
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch (Exception ex)
        {
            // 主日志写不进时，把失败原因写到临时目录，避免任务计划等环境下静默丢失日志。
            try
            {
                var fallback = Path.Combine(Path.GetTempPath(), "ScreenHUD-log-fallback.log");
                File.AppendAllText(
                    fallback,
                    line + $"  [AppLog write failed: {ex.GetType().Name}: {ex.Message} | path={LogPath} | dataDir={SettingsStore.DataDirectory}]" + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch
            {
                // 回退日志也失败就放弃
            }
        }
    }
}

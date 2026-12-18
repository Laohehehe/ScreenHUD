using System.Diagnostics;
using Microsoft.Win32;

namespace ScreenHudSender.Services;

/// <summary>
/// 开机自启：程序要求管理员权限，HKCU Run 会在登录时弹 UAC 或无法静默启动，
/// 因此改用任务计划程序创建「登录触发 + 最高权限」的任务（任务名 ScreenHUD）。
/// 旧版本写在 HKCU\...\Run 的值会在启动或切换开关时迁移/清理。
/// </summary>
public static class AutoStartManager
{
    public const string TaskName = "ScreenHUD";
    private const string LegacyRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LegacyValueName = "ScreenHUD";

    public static bool IsEnabled()
    {
        try
        {
            return RunSchtasks("/Query", "/TN", TaskName) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                throw new InvalidOperationException("无法确定当前程序的可执行文件路径。");
            }
            var result = CreateLogonTask(exePath);
            if (result != 0)
            {
                throw new InvalidOperationException($"创建开机自启任务失败（schtasks 退出码 {result}）。");
            }
            RemoveLegacyRunValue();
            AppLog.Info("已创建开机自启任务（登录触发，最高权限）：" + exePath);
        }
        else
        {
            var result = RunSchtasks("/Delete", "/TN", TaskName, "/F");
            RemoveLegacyRunValue();
            if (result != 0 && IsEnabled())
            {
                throw new InvalidOperationException($"删除开机自启任务失败（schtasks 退出码 {result}）。");
            }
            AppLog.Info("已删除开机自启任务");
        }
    }

    /// <summary>旧版用 HKCU Run 自启：发现旧值时迁移为任务计划程序任务并删除旧值。</summary>
    public static void MigrateLegacyIfNeeded()
    {
        try
        {
            if (ReadLegacyRunValue() is null)
            {
                return;
            }
            if (IsEnabled())
            {
                RemoveLegacyRunValue();
                return;
            }
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return;
            }
            if (CreateLogonTask(exePath) == 0)
            {
                RemoveLegacyRunValue();
                AppLog.Info("已将旧版 HKCU Run 开机自启迁移为任务计划程序任务（最高权限）");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("迁移旧版开机自启失败: " + ex.Message);
        }
    }

    private static int CreateLogonTask(string exePath) =>
        RunSchtasks(
            "/Create", "/TN", TaskName,
            "/TR", $"\"{exePath}\" --minimized",
            "/SC", "ONLOGON",
            "/RL", "HIGHEST",
            "/F");

    private static string? ReadLegacyRunValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath);
            return key?.GetValue(LegacyValueName) as string;
        }
        catch
        {
            return null;
        }
    }

    private static void RemoveLegacyRunValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath, writable: true);
            key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            AppLog.Warn("清理旧版 HKCU Run 自启值失败: " + ex.Message);
        }
    }

    private static int RunSchtasks(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 schtasks.exe。");
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        if (!process.WaitForExit(15000))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }
            throw new TimeoutException("schtasks.exe 执行超时。");
        }
        return process.ExitCode;
    }
}

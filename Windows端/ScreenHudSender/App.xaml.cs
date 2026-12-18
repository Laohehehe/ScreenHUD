using ScreenHudSender.Services;
using Microsoft.UI.Xaml;

namespace ScreenHudSender;

/// <summary>
/// 应用程序入口。支持 <c>--minimized</c>：开机自启时以托盘形态启动（不显示主窗口）并自动开始发送。
/// </summary>
public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var startMinimized = false;
        foreach (var argument in Environment.GetCommandLineArgs())
        {
            if (string.Equals(argument, "--minimized", StringComparison.OrdinalIgnoreCase))
            {
                startMinimized = true;
                break;
            }
        }

        _window = new MainWindow(startMinimized);
        if (!startMinimized)
        {
            _window.Activate();
        }
        else
        {
            AppLog.Info("以 --minimized 启动（托盘模式，自动开始发送）");
        }
    }
}

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using ScreenHudSender.Models;
using ScreenHudSender.Services;
using Windows.Graphics;
using Windows.Storage.Streams;

namespace ScreenHudSender;

public sealed partial class MainWindow : Window
{
    private const string DefaultFooterHint = "关闭或最小化窗口会隐藏到系统托盘；退出请用托盘菜单或右侧按钮。";

    private AppSettings _settings = new();
    private TelemetryService? _service;
    private bool _reallyClosing;
    private bool _exiting;
    private bool _trayHintShown;
    private bool _initializingAutoStart;
    private bool _initializingAppearance = true;
    private string _coverHash = "";
    private string _pendingCoverHash = "";
    private int _coverRequest;

    public MainWindow(bool startMinimized = false)
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        try
        {
            SystemBackdrop = new MicaBackdrop();
        }
        catch (Exception ex)
        {
            AppLog.Warn("应用 Mica 背景失败: " + ex.Message);
        }

        ConfigureWindow();
        InitializeTray();

        AppWindow.Closing += OnAppWindowClosing;
        AppWindow.Changed += OnAppWindowChanged;
        Closed += OnClosed;

        _settings = SettingsStore.Load();
        HostBox.Text = _settings.Host;
        PortBox.Value = _settings.Port;

        _initializingAppearance = true;
        BackgroundBox.SelectedIndex = string.Equals(_settings.Background, "static", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        CoverClaritySlider.Value = _settings.CoverClarityPx;
        CoverClarityValueText.Text = $"{_settings.CoverClarityPx} px";
        _initializingAppearance = false;

        AutoStartManager.MigrateLegacyIfNeeded();
        _initializingAutoStart = true;
        AutoStartCheck.IsChecked = AutoStartManager.IsEnabled();
        _initializingAutoStart = false;
        AutoStartHintText.Text = AutoStartCheck.IsChecked == true
            ? "已开启：登录 Windows 后以托盘形态启动，并按已保存的地址自动开始发送。"
            : DefaultFooterHint;

        SetStatus(ConnectionState.Stopped, "未开始", idle: true);

        if (startMinimized)
        {
            StartSending();
        }
    }

    // ---------------- 窗口 ----------------

    private void ConfigureWindow()
    {
        try
        {
            var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            var workArea = display?.WorkArea;
            var width = Math.Min(1040, workArea?.Width ?? 1040);
            var height = Math.Min(860, workArea?.Height ?? 860);
            AppWindow.Resize(new SizeInt32(width, height));
            if (workArea is RectInt32 area)
            {
                AppWindow.Move(new PointInt32(
                    area.X + Math.Max(0, (area.Width - width) / 2),
                    area.Y + Math.Max(0, (area.Height - height) / 2)));
            }

            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("配置窗口失败: " + ex.Message);
        }
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_reallyClosing)
        {
            return;
        }

        args.Cancel = true;
        sender.Hide();
        ShowTrayHintOnce();
        AppLog.Info("主窗口隐藏到托盘");
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!args.DidPresenterChange)
        {
            return;
        }
        if (sender.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
        {
            sender.Hide();
            ShowTrayHintOnce();
            AppLog.Info("主窗口最小化到托盘");
        }
    }

    private void ShowTrayHintOnce()
    {
        if (_trayHintShown)
        {
            return;
        }
        _trayHintShown = true;
        try
        {
            TrayIcon.ShowNotification("ScreenHUD 发送端仍在运行", "左键点击托盘图标可恢复主窗口，右键菜单可退出。");
        }
        catch (Exception ex)
        {
            AppLog.Warn("显示托盘通知失败: " + ex.Message);
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        try
        {
            TrayIcon.Dispose();
        }
        catch
        {
            // 退出阶段忽略清理异常
        }

        var service = _service;
        _service = null;
        if (service is not null)
        {
            try
            {
                Task.Run(async () => await service.StopAsync()).GetAwaiter().GetResult();
            }
            catch
            {
                // 退出阶段忽略清理异常
            }
        }
        AppLog.Info("程序退出");
    }

    // ---------------- 托盘 ----------------

    private void InitializeTray()
    {
        try
        {
            TrayIcon.LeftClickCommand = new RelayCommand(RestoreFromTray);
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            TrayIcon.Icon = File.Exists(iconPath)
                ? new System.Drawing.Icon(iconPath)
                : System.Drawing.SystemIcons.Application;
            if (!TrayIcon.IsCreated)
            {
                TrayIcon.ForceCreate(false);
            }
            AppLog.Info("托盘图标已创建");
        }
        catch (Exception ex)
        {
            AppLog.Warn("初始化系统托盘失败: " + ex.Message);
        }
    }

    private void RestoreFromTray()
    {
        try
        {
            AppWindow.Show();
            if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
            {
                presenter.Restore();
            }
            Activate();
        }
        catch (Exception ex)
        {
            AppLog.Warn("恢复主窗口失败: " + ex.Message);
        }
    }

    private void OnTrayShowClick(object sender, RoutedEventArgs e) => RestoreFromTray();

    private async void OnTrayExitClick(object sender, RoutedEventArgs e) => await ExitAsync();

    private async void OnExitClick(object sender, RoutedEventArgs e) => await ExitAsync();

    private async Task ExitAsync()
    {
        if (_exiting)
        {
            return;
        }
        _exiting = true;
        try
        {
            await StopSendingAsync(logStop: false);
        }
        catch (Exception ex)
        {
            AppLog.Warn("退出时停止发送失败: " + ex.Message);
        }
        _reallyClosing = true;
        try
        {
            TrayIcon.Dispose();
        }
        catch
        {
            // ignore
        }
        Close();
    }

    // ---------------- 设置 ----------------

    private bool TryReadSettings(out string host, out int port)
    {
        host = (HostBox.Text ?? string.Empty).Trim();
        port = 0;
        if (host.Length == 0)
        {
            ShowInputError("请填写接收端的 IP 地址或主机名。");
            return false;
        }
        if (host.Any(char.IsWhiteSpace))
        {
            ShowInputError("地址中不能包含空格。");
            return false;
        }
        if (double.IsNaN(PortBox.Value) || PortBox.Value < 1 || PortBox.Value > 65535 || PortBox.Value != Math.Floor(PortBox.Value))
        {
            ShowInputError("端口必须是 1–65535 之间的整数。");
            return false;
        }
        port = (int)PortBox.Value;
        ErrorText.Visibility = Visibility.Collapsed;
        return true;
    }

    private void ShowInputError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void SaveCurrentSettings(string host, int port)
    {
        try
        {
            _settings.Host = host;
            _settings.Port = port;
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Warn("保存设置失败: " + ex.Message);
        }
    }

    private void OnSaveSettingsClick(object sender, RoutedEventArgs e)
    {
        if (!TryReadSettings(out var host, out var port))
        {
            return;
        }
        try
        {
            _settings.Host = host;
            _settings.Port = port;
            SettingsStore.Save(_settings);
            SaveHintText.Text = "已保存";
            AppLog.Info($"设置已保存: {host}:{port}");
        }
        catch (Exception ex)
        {
            SaveHintText.Text = "保存失败: " + ex.Message;
            AppLog.Warn("保存设置失败: " + ex.Message);
        }
    }

    private void OnBackgroundSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializingAppearance)
        {
            return;
        }
        var mode = BackgroundBox.SelectedItem is ComboBoxItem { Tag: string tag }
            ? SettingsStore.NormalizeBackground(tag)
            : "fluid";
        if (string.Equals(_settings.Background, mode, StringComparison.Ordinal))
        {
            return;
        }
        _settings.Background = mode;
        SaveAppearanceSettings();
        _service?.UpdateAppearance(mode, _settings.CoverClarityPx);
        AppLog.Info("安卓端背景样式已切换: " + mode);
    }

    private void OnCoverClarityChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_initializingAppearance)
        {
            return;
        }
        var clarity = SettingsStore.NormalizeCoverClarity((int)Math.Round(e.NewValue));
        CoverClarityValueText.Text = $"{clarity} px";
        if (clarity == _settings.CoverClarityPx)
        {
            return;
        }
        _settings.CoverClarityPx = clarity;
        SaveAppearanceSettings();
        _service?.UpdateAppearance(_settings.Background, clarity);
        AppLog.Info("封面清晰度已切换: " + clarity + " px");
    }

    private void SaveAppearanceSettings()
    {
        try
        {
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Warn("保存安卓端个性化设置失败: " + ex.Message);
        }
    }

    private void OnAutoStartClick(object sender, RoutedEventArgs e)
    {
        if (_initializingAutoStart)
        {
            return;
        }
        var enabled = AutoStartCheck.IsChecked == true;
        try
        {
            AutoStartManager.SetEnabled(enabled);
            AutoStartHintText.Text = enabled
                ? "已开启：登录 Windows 后以托盘形态启动，并按已保存的地址自动开始发送。"
                : DefaultFooterHint;
            AppLog.Info(enabled ? "已开启开机自启" : "已关闭开机自启");
        }
        catch (Exception ex)
        {
            _initializingAutoStart = true;
            AutoStartCheck.IsChecked = !enabled;
            _initializingAutoStart = false;
            AutoStartHintText.Text = "设置开机自启失败: " + ex.Message;
            AppLog.Warn("设置开机自启失败: " + ex.Message);
        }
    }

    // ---------------- 发送控制 ----------------

    private void OnStartClick(object sender, RoutedEventArgs e) => StartSending();

    private async void OnStopClick(object sender, RoutedEventArgs e) => await StopSendingAsync();

    private void StartSending()
    {
        if (_service is { IsRunning: true })
        {
            return;
        }
        if (!TryReadSettings(out var host, out var port))
        {
            return;
        }

        SaveCurrentSettings(host, port);
        ErrorText.Visibility = Visibility.Collapsed;

        var service = new TelemetryService(host, port, _settings.Background, _settings.CoverClarityPx);
        service.FrameUpdated += OnFrameUpdated;
        service.StatusChanged += OnStatusChanged;
        _service = service;
        ClearPreview();
        SetRunningUi(true);

        try
        {
            service.Start();
        }
        catch (Exception ex)
        {
            AppLog.Error("启动发送失败: " + ex);
            _service = null;
            service.FrameUpdated -= OnFrameUpdated;
            service.StatusChanged -= OnStatusChanged;
            SetRunningUi(false);
            SetStatus(ConnectionState.Stopped, "未开始", idle: true);
            ShowInputError("启动失败: " + ex.Message);
            return;
        }

        SetStatus(ConnectionState.Connecting, $"正在连接 {host}:{port}…");
        SaveHintText.Text = "";
        AppLog.Info($"开始发送 → {host}:{port}");
    }

    private async Task StopSendingAsync(bool logStop = true)
    {
        var service = _service;
        _service = null;
        if (service is not null)
        {
            service.FrameUpdated -= OnFrameUpdated;
            service.StatusChanged -= OnStatusChanged;
            try
            {
                await service.StopAsync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("停止发送异常: " + ex.Message);
            }
        }
        SetRunningUi(false);
        SetStatus(ConnectionState.Stopped, "已停止", idle: true);
        if (logStop)
        {
            AppLog.Info("已停止发送");
        }
    }

    private void SetRunningUi(bool running)
    {
        HostBox.IsEnabled = !running;
        PortBox.IsEnabled = !running;
        SaveSettingsButton.IsEnabled = !running;
        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
    }

    private void OnStatusChanged(ConnectionState state, string message)
    {
        DispatcherQueue.TryEnqueue(() => SetStatus(state, message));
    }

    private void SetStatus(ConnectionState state, string message, bool idle = false)
    {
        StatusText.Text = message;
        var key = idle || state == ConnectionState.Stopped
            ? "StatusIdleBrush"
            : state == ConnectionState.Connected
                ? "StatusOkBrush"
                : "StatusWarnBrush";
        StatusDot.Fill = GetBrush(key);
    }

    private static Brush GetBrush(string key)
    {
        try
        {
            if (Application.Current.Resources[key] is Brush brush)
            {
                return brush;
            }
        }
        catch
        {
            // 资源不存在时退回灰色
        }
        return new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }

    private void OnFrameUpdated(TelemetryPayload payload, long sent, long dropped)
    {
        DispatcherQueue.TryEnqueue(() => UpdatePreview(payload, sent, dropped));
    }

    // ---------------- 实时预览 ----------------

    private void ClearPreview()
    {
        UpdatedText.Text = "等待数据…";
        CountersText.Text = "已发送 0 帧 · 丢弃 0 帧";
        CpuNameText.Text = "—";
        CpuUsageText.Text = "—";
        CpuBar.Value = 0;
        CpuMetaText.Text = "等待数据";
        CoreBarsPanel.Children.Clear();
        MemoryUsageText.Text = "—";
        MemoryBar.Value = 0;
        MemoryDetailText.Text = "等待数据";
        GpuNameText.Text = "—";
        GpuUsageText.Text = "—";
        GpuBar.Value = 0;
        GpuDetailText.Text = "等待数据";
        TrackTitleText.Text = "未检测到媒体会话";
        TrackArtistText.Text = "";
        TrackAlbumText.Text = "";
        TrackStateText.Text = "";
        TrackTimeText.Text = "";
        TrackSourceText.Text = "";
        TrackBar.Value = 0;
        SetCover(null, "");
        WarningsText.Visibility = Visibility.Collapsed;
    }

    private void UpdatePreview(TelemetryPayload payload, long sent, long dropped)
    {
        UpdatedText.Text = $"更新于 {DateTimeOffset.FromUnixTimeMilliseconds(payload.TimestampMs).ToLocalTime():HH:mm:ss} · 第 {payload.Seq} 帧";
        CountersText.Text = $"已发送 {sent} 帧 · 丢弃 {dropped} 帧";

        var cpu = payload.Cpu;
        CpuNameText.Text = string.IsNullOrWhiteSpace(cpu.Name)
            ? "—"
            : $"{cpu.Name} · {cpu.PhysicalCores} 核 {cpu.LogicalCores} 线程";
        CpuUsageText.Text = cpu.UsagePercent.ToString("0.0") + "%";
        CpuBar.Value = cpu.UsagePercent;
        var frequency = cpu.FrequencyMhz > 0 ? $"{cpu.FrequencyMhz:0} MHz" : "—";
        CpuMetaText.Text = $"频率 {frequency} · 温度 {FormatTemperature(cpu.TemperatureC)}";
        UpdateCoreBars(cpu.PerCorePercent);

        var memory = payload.Memory;
        MemoryUsageText.Text = memory.UsagePercent.ToString("0.0") + "%";
        MemoryBar.Value = memory.UsagePercent;
        MemoryDetailText.Text = memory.TotalBytes > 0
            ? $"{FormatBytes(memory.UsedBytes)} / {FormatBytes(memory.TotalBytes)}"
            : "等待数据";

        if (payload.Gpus.Count == 0)
        {
            GpuNameText.Text = "未检测到 GPU 传感器";
            GpuUsageText.Text = "—";
            GpuBar.Value = 0;
            GpuDetailText.Text = "传感器暂不可用";
        }
        else
        {
            var gpu = payload.Gpus[0];
            GpuNameText.Text = payload.Gpus.Count > 1 ? $"{gpu.Name}（共 {payload.Gpus.Count} 个 GPU）" : gpu.Name;
            GpuUsageText.Text = gpu.UsagePercent.HasValue ? gpu.UsagePercent.Value.ToString("0.0") + "%" : "—";
            GpuBar.Value = gpu.UsagePercent ?? 0;
            var parts = new List<string>();
            if (gpu.VramTotalBytes is > 0)
            {
                parts.Add(gpu.VramUsedBytes is > 0
                    ? $"显存 {FormatBytes(gpu.VramUsedBytes.Value)} / {FormatBytes(gpu.VramTotalBytes.Value)}"
                    : $"显存总计 {FormatBytes(gpu.VramTotalBytes.Value)}");
            }
            parts.Add($"温度 {FormatTemperature(gpu.TemperatureC)}");
            GpuDetailText.Text = string.Join(" · ", parts);
        }

        var smtc = payload.Smtc;
        if (!smtc.Available)
        {
            TrackTitleText.Text = smtc.Error is null ? "未检测到媒体会话" : "SMTC 不可用";
            TrackArtistText.Text = "";
            TrackAlbumText.Text = "";
            TrackStateText.Text = smtc.Error ?? "";
            TrackTimeText.Text = "";
            TrackSourceText.Text = "";
            TrackBar.Value = 0;
            SetCover(null, "");
        }
        else
        {
            TrackTitleText.Text = string.IsNullOrWhiteSpace(smtc.Title) ? "（无标题）" : smtc.Title;
            TrackArtistText.Text = string.IsNullOrWhiteSpace(smtc.Artist) ? "未知艺术家" : smtc.Artist;
            TrackAlbumText.Text = smtc.Album ?? "";
            TrackStateText.Text = MapPlaybackStatus(smtc.PlaybackStatus);
            var position = smtc.PositionMs ?? 0;
            var duration = smtc.DurationMs ?? 0;
            TrackTimeText.Text = duration > 0
                ? $"{FormatDuration(position)} / {FormatDuration(duration)}"
                : FormatDuration(position);
            TrackBar.Value = duration > 0 ? Math.Clamp(position / duration * 100.0, 0, 100) : 0;
            TrackSourceText.Text = ShortenSourceApp(smtc.SourceApp);
            SetCover(smtc.Thumbnail, smtc.Thumbnail?.Hash ?? "");
        }

        if (payload.Warnings.Count > 0)
        {
            WarningsText.Text = string.Join("；", payload.Warnings.Distinct());
            WarningsText.Visibility = Visibility.Visible;
        }
        else
        {
            WarningsText.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateCoreBars(double[] values)
    {
        var count = values?.Length ?? 0;
        if (count == 0)
        {
            CoreBarsPanel.Children.Clear();
            return;
        }
        if (CoreBarsPanel.Children.Count != count)
        {
            CoreBarsPanel.Children.Clear();
            for (var i = 0; i < count; i++)
            {
                var holder = new Grid { Width = 10, Height = 44, VerticalAlignment = VerticalAlignment.Bottom };
                var bar = new Border { Width = 10, Height = 2, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2) };
                holder.Children.Add(bar);
                CoreBarsPanel.Children.Add(holder);
            }
        }
        for (var i = 0; i < count && i < CoreBarsPanel.Children.Count; i++)
        {
            if (CoreBarsPanel.Children[i] is Grid holder && holder.Children[0] is Border bar)
            {
                var value = values![i];
                bar.Height = Math.Max(2, Math.Min(44, value / 100.0 * 44));
                bar.Background = CpuBar.Foreground;
            }
        }
    }

    private void SetCover(ThumbnailInfo? thumbnail, string hash)
    {
        if (thumbnail is null || string.IsNullOrEmpty(thumbnail.Base64))
        {
            _coverHash = "";
            _pendingCoverHash = "";
            _coverRequest++;
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            CoverPlaceholder.Visibility = Visibility.Visible;
            return;
        }
        if (hash == _coverHash && CoverImage.Source is not null)
        {
            return;
        }
        if (hash == _pendingCoverHash)
        {
            return;
        }
        _pendingCoverHash = hash;
        var request = ++_coverRequest;
        _ = LoadCoverAsync(thumbnail.Base64, hash, request);
    }

    private async Task LoadCoverAsync(string base64, string hash, int request)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64);
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (request != _coverRequest)
            {
                return;
            }
            CoverImage.Source = bitmap;
            CoverImage.Visibility = Visibility.Visible;
            CoverPlaceholder.Visibility = Visibility.Collapsed;
            _coverHash = hash;
        }
        catch (Exception ex)
        {
            AppLog.Warn("显示封面失败: " + ex.Message);
            if (request == _coverRequest)
            {
                _pendingCoverHash = "";
            }
        }
    }

    private static string FormatBytes(long bytes) =>
        bytes <= 0 ? "0 GB" : (bytes / 1073741824.0).ToString("0.0") + " GB";

    private static string FormatTemperature(double? temperatureC) =>
        temperatureC.HasValue ? $"{temperatureC.Value:0} °C" : "—";

    private static string FormatDuration(double milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }

    private static string MapPlaybackStatus(string? status) => status switch
    {
        "Playing" => "播放中",
        "Paused" => "已暂停",
        "Stopped" => "已停止",
        "Closed" => "已关闭",
        "Opened" => "已打开",
        "Changing" => "切换中",
        null or "" => "—",
        _ => status,
    };

    private static string ShortenSourceApp(string? sourceApp)
    {
        if (string.IsNullOrWhiteSpace(sourceApp))
        {
            return "";
        }
        var value = sourceApp;
        var bang = value.IndexOf('!');
        if (bang > 0)
        {
            value = value[..bang];
        }
        var underscore = value.IndexOf('_');
        if (underscore > 0)
        {
            value = value[..underscore];
        }
        return value;
    }
}

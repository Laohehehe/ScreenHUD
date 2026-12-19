using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>
/// 1 秒节拍器：采集一帧 → 序列化为一行 JSON → 尝试发送；即使未连接也继续采集并上报预览。
/// 每帧都发送 SMTC 字段；缩略封面的 base64 仅在封面 hash 变化或（重）连后发送一次，预览不受裁剪影响。
/// </summary>
public sealed class TelemetryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    private readonly CancellationTokenSource _cts = new();
    private readonly string _host;
    private readonly int _port;
    private TelemetryCollector? _collector;
    private TelemetrySender? _sender;
    private Task? _loopTask;
    private int _running;
    private long _sentCount;
    private long _droppedCount;
    private string? _lastSentThumbnailHash;
    private readonly SemaphoreSlim _commandGate = new(1, 1);
    private string _background;
    private int _coverClarityPx;

    public bool IsRunning => Volatile.Read(ref _running) == 1;
    public string Host => _host;
    public int Port => _port;

    public event Action<TelemetryPayload, long, long>? FrameUpdated;
    public event Action<ConnectionState, string>? StatusChanged;

    public TelemetryService(string host, int port, string background = "fluid", int coverClarityPx = 128)
    {
        _host = host;
        _port = port;
        _background = SettingsStore.NormalizeBackground(background);
        _coverClarityPx = SettingsStore.NormalizeCoverClarity(coverClarityPx);
    }

    public void Start()
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            return;
        }
        _collector = new TelemetryCollector { CoverClarityPx = Volatile.Read(ref _coverClarityPx) };
        _sender = new TelemetrySender(_host, _port);
        _sender.StateChanged += OnSenderStateChanged;
        _sender.CommandReceived += OnSenderCommandReceived;
        _sender.Start();
        _loopTask = Task.Run(() => RunAsync(_cts.Token));
    }

    /// <summary>更新安卓端个性化设置；正在发送时立即生效。</summary>
    public void UpdateAppearance(string background, int coverClarityPx)
    {
        Volatile.Write(ref _background, SettingsStore.NormalizeBackground(background));
        Volatile.Write(ref _coverClarityPx, SettingsStore.NormalizeCoverClarity(coverClarityPx));
        _collector?.CoverClarityPx = Volatile.Read(ref _coverClarityPx);
    }

    private void OnSenderCommandReceived(string action)
    {
        _ = ExecuteMediaCommandAsync(action);
    }

    private async Task ExecuteMediaCommandAsync(string action)
    {
        try
        {
            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var collector = _collector;
                var ok = collector is not null && await collector.ExecuteMediaCommandAsync(action).ConfigureAwait(false);
                AppLog.Info(ok ? $"媒体控制已执行: {action}" : $"媒体控制未执行: {action}");
            }
            finally
            {
                _commandGate.Release();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"媒体控制失败: {action} - {ex.Message}");
        }
    }

    private void OnSenderStateChanged(ConnectionState state, string message)
    {
        if (state == ConnectionState.Connected)
        {
            // 新连接/重连后的接收端没有上一张封面：下一帧补发当前封面的 base64。
            Volatile.Write(ref _lastSentThumbnailHash, null);
        }
        StatusChanged?.Invoke(state, message);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            _collector!.Initialize();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                TelemetryPayload payload;
                try
                {
                    payload = await _collector.CollectAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("采集一帧失败: " + ex.Message);
                    continue;
                }

                payload.Background = Volatile.Read(ref _background);
                var thumbnail = payload.Smtc.Thumbnail;
                var lastThumbnailHash = Volatile.Read(ref _lastSentThumbnailHash);
                var sendThumbnailBytes = thumbnail is not null &&
                    !string.Equals(thumbnail.Hash, lastThumbnailHash, StringComparison.Ordinal);

                // 预览始终拿完整封面（payload）；发送副本在没有新封面时把 base64 置空，
                // 让接收端保留同 hash 的缓存。thumbnail 的尺寸/hash 仍每帧发送。
                var outgoing = sendThumbnailBytes || thumbnail is null
                    ? payload
                    : WithEmptyThumbnailBase64(payload);
                var line = JsonSerializer.Serialize(outgoing, JsonOptions) + "\n";
                var bytes = Encoding.UTF8.GetBytes(line);
                var sent = _sender is not null && _sender.TrySend(bytes, out _);
                if (sent)
                {
                    Interlocked.Increment(ref _sentCount);
                    // 仅在实际发出后更新：发送失败/断线时下一帧继续重试封面 base64。
                    Volatile.Write(ref _lastSentThumbnailHash, thumbnail?.Hash);
                }
                else
                {
                    Interlocked.Increment(ref _droppedCount);
                }
                FrameUpdated?.Invoke(payload, Interlocked.Read(ref _sentCount), Interlocked.Read(ref _droppedCount));
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停止
        }
        catch (Exception ex)
        {
            AppLog.Error("发送循环异常: " + ex);
            StatusChanged?.Invoke(ConnectionState.Reconnecting, "发送服务异常: " + ex.Message);
        }
    }

    /// <summary>发送用副本：保留封面的尺寸/hash，但把 base64 置空（表示沿用接收端缓存）。</summary>
    private static TelemetryPayload WithEmptyThumbnailBase64(TelemetryPayload payload)
    {
        var smtc = payload.Smtc;
        return new TelemetryPayload
        {
            Schema = payload.Schema,
            Type = payload.Type,
            Seq = payload.Seq,
            TimestampMs = payload.TimestampMs,
            Hostname = payload.Hostname,
            Background = payload.Background,
            Cpu = payload.Cpu,
            Memory = payload.Memory,
            Gpus = payload.Gpus,
            Smtc = new SmtcInfo
            {
                Available = smtc.Available,
                SourceApp = smtc.SourceApp,
                Title = smtc.Title,
                Artist = smtc.Artist,
                Album = smtc.Album,
                PlaybackStatus = smtc.PlaybackStatus,
                PositionMs = smtc.PositionMs,
                DurationMs = smtc.DurationMs,
                Error = smtc.Error,
                Thumbnail = smtc.Thumbnail is null
                    ? null
                    : new ThumbnailInfo
                    {
                        Mime = smtc.Thumbnail.Mime,
                        Width = smtc.Thumbnail.Width,
                        Height = smtc.Thumbnail.Height,
                        Hash = smtc.Thumbnail.Hash,
                        Base64 = "",
                    },
            },
            Warnings = payload.Warnings,
        };
    }

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _running, 0) == 0)
        {
            return;
        }
        try
        {
            _cts.Cancel();
        }
        catch
        {
            // ignore
        }
        if (_sender is not null)
        {
            _sender.StateChanged -= OnSenderStateChanged;
            _sender.CommandReceived -= OnSenderCommandReceived;
            await _sender.StopAsync().ConfigureAwait(false);
        }
        if (_loopTask is not null)
        {
            try
            {
                await _loopTask.ConfigureAwait(false);
            }
            catch
            {
                // ignore
            }
        }
        _collector?.Dispose();
        StatusChanged?.Invoke(ConnectionState.Stopped, "已停止");
    }
}

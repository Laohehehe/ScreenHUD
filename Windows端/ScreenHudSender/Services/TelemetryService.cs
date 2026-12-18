using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>
/// 1 秒节拍器：采集一帧 → 序列化为一行 JSON → 尝试发送；即使未连接也继续采集并上报预览。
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

    public bool IsRunning => Volatile.Read(ref _running) == 1;
    public string Host => _host;
    public int Port => _port;

    public event Action<TelemetryPayload, long, long>? FrameUpdated;
    public event Action<ConnectionState, string>? StatusChanged;

    public TelemetryService(string host, int port)
    {
        _host = host;
        _port = port;
    }

    public void Start()
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            return;
        }
        _collector = new TelemetryCollector();
        _sender = new TelemetrySender(_host, _port);
        _sender.StateChanged += OnSenderStateChanged;
        _sender.Start();
        _loopTask = Task.Run(() => RunAsync(_cts.Token));
    }

    private void OnSenderStateChanged(ConnectionState state, string message) => StatusChanged?.Invoke(state, message);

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

                var line = JsonSerializer.Serialize(payload, JsonOptions) + "\n";
                var bytes = Encoding.UTF8.GetBytes(line);
                var sent = _sender is not null && _sender.TrySend(bytes, out _);
                if (sent)
                {
                    Interlocked.Increment(ref _sentCount);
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

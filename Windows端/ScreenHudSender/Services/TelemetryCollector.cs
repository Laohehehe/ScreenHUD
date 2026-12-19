using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>把 CPU、内存、GPU/温度与 SMTC 组装成每秒一帧的负载。</summary>
public sealed class TelemetryCollector : IDisposable
{
    private readonly CpuMonitor _cpu = new();
    private readonly MemoryMonitor _memory = new();
    private readonly SensorMonitor _sensors = new();
    private readonly SmtcMonitor _smtc = new();
    private long _sequence;

    /// <summary>在后台循环开始时调用：记录 CPU 初始时间片并打开 LHM 传感器。</summary>
    public void Initialize()
    {
        _cpu.Prime();
        _sensors.Open();
    }

    /// <summary>发送封面最长边（px，64–512）；由 Windows 设置界面实时更新。</summary>
    public int CoverClarityPx
    {
        get => _smtc.ThumbnailMaxSize;
        set => _smtc.ThumbnailMaxSize = value;
    }

    /// <summary>执行安卓端回传的媒体控制命令。</summary>
    public Task<bool> ExecuteMediaCommandAsync(string action) => _smtc.ExecuteCommandAsync(action);

    public async Task<TelemetryPayload> CollectAsync(CancellationToken cancellationToken)
    {
        var payload = new TelemetryPayload
        {
            Seq = ++_sequence,
            TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Hostname = Environment.MachineName,
        };

        try
        {
            payload.Cpu = _cpu.Sample();
        }
        catch (Exception ex)
        {
            payload.Warnings.Add("CPU 采集失败: " + ex.Message);
        }

        try
        {
            payload.Memory = _memory.Sample();
        }
        catch (Exception ex)
        {
            payload.Warnings.Add("内存采集失败: " + ex.Message);
        }

        SensorSnapshot? snapshot = null;
        try
        {
            snapshot = _sensors.Update();
        }
        catch (Exception ex)
        {
            payload.Warnings.Add("GPU/温度采集失败: " + ex.Message);
        }

        if (_sensors.OpenError is not null)
        {
            payload.Warnings.Add("温度传感器不可用: " + _sensors.OpenError);
        }
        else if (snapshot is not null)
        {
            payload.Cpu.TemperatureC = snapshot.CpuTemperatureC;
            payload.Gpus = snapshot.Gpus
                .Select(gpu => new GpuInfo
                {
                    Name = gpu.Name,
                    Vendor = gpu.Vendor,
                    UsagePercent = gpu.UsagePercent,
                    TemperatureC = gpu.TemperatureC,
                    VramTotalBytes = gpu.VramTotalBytes,
                    VramUsedBytes = gpu.VramUsedBytes,
                    Engines = gpu.Engines.Count > 0 ? gpu.Engines : null,
                })
                .ToList();
            if (snapshot.CpuTemperatureC is null)
            {
                payload.Warnings.Add("未读取到 CPU 温度（传感器暂不可用）");
            }
            if (snapshot.Gpus.Count == 0)
            {
                payload.Warnings.Add("未读取到 GPU 传感器");
            }
        }

        try
        {
            var smtc = await _smtc.ReadAsync(cancellationToken);
            payload.Smtc = smtc;
            if (!smtc.Available && smtc.Error is not null)
            {
                payload.Warnings.Add("SMTC 不可用: " + smtc.Error);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            payload.Smtc = new SmtcInfo { Available = false, Error = ex.Message };
            payload.Warnings.Add("SMTC 采集失败: " + ex.Message);
        }

        payload.Warnings = payload.Warnings.Distinct().ToList();
        return payload;
    }

    public void Dispose()
    {
        _cpu.Dispose();
        _sensors.Dispose();
    }
}

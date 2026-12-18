using LibreHardwareMonitor.Hardware;

namespace ScreenHudSender.Services;

public sealed class SensorSnapshot
{
    public double? CpuTemperatureC { get; set; }
    public List<GpuReading> Gpus { get; } = new();
}

public sealed class GpuReading
{
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public double? UsagePercent { get; set; }
    public double? TemperatureC { get; set; }
    public long? VramUsedBytes { get; set; }
    public long? VramTotalBytes { get; set; }
    public Dictionary<string, double> Engines { get; set; } = new();
}

/// <summary>
/// 通过 LibreHardwareMonitorLib 读取 CPU 温度与各 GPU 的负载、显存、温度。
/// 传感器不可用时只记录 OpenError，不影响其余数据发送。
/// </summary>
public sealed class SensorMonitor : IDisposable
{
    private Computer? _computer;
    private bool _disposed;

    public string? OpenError { get; private set; }
    public bool IsOpen => _computer is not null;

    public void Open()
    {
        try
        {
            var computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = false,
                IsMotherboardEnabled = false,
                IsControllerEnabled = false,
                IsNetworkEnabled = false,
                IsStorageEnabled = false,
            };
            computer.Open();
            _computer = computer;
        }
        catch (Exception ex)
        {
            OpenError = ex.Message;
            AppLog.Warn("LibreHardwareMonitor 打开失败: " + ex.Message);
        }
    }

    public SensorSnapshot Update()
    {
        var snapshot = new SensorSnapshot();
        var computer = _computer;
        if (computer is null)
        {
            return snapshot;
        }

        try
        {
            double? package = null, coreMax = null, maxCore = null;
            foreach (var hardware in computer.Hardware)
            {
                try
                {
                    hardware.Update();
                }
                catch
                {
                    // 单个硬件刷新失败不影响其他硬件
                }
                foreach (var sub in hardware.SubHardware)
                {
                    try
                    {
                        sub.Update();
                    }
                    catch
                    {
                        // ignore
                    }
                }

                if (hardware.HardwareType == HardwareType.Cpu)
                {
                    foreach (var sensor in hardware.Sensors)
                    {
                        if (sensor.SensorType != SensorType.Temperature || sensor.Value is not float value || value <= 0 || value > 200)
                        {
                            continue;
                        }
                        var name = sensor.Name;
                        if (name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                        {
                            package = Max(package, value);
                        }
                        else if (name.Equals("Core Max", StringComparison.OrdinalIgnoreCase))
                        {
                            coreMax = Max(coreMax, value);
                        }
                        else if (!name.Contains("Distance", StringComparison.OrdinalIgnoreCase) &&
                                 (name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase) ||
                                  name.StartsWith("P-Core", StringComparison.OrdinalIgnoreCase) ||
                                  name.StartsWith("E-Core", StringComparison.OrdinalIgnoreCase) ||
                                  name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase)))
                        {
                            maxCore = Max(maxCore, value);
                        }
                    }
                }
                else if (IsGpu(hardware.HardwareType))
                {
                    snapshot.Gpus.Add(ReadGpu(hardware));
                }
            }
            snapshot.CpuTemperatureC = package ?? coreMax ?? maxCore;
        }
        catch (Exception ex)
        {
            AppLog.Warn("传感器更新失败: " + ex.Message);
        }
        return snapshot;
    }

    private static GpuReading ReadGpu(IHardware hardware)
    {
        var gpu = new GpuReading
        {
            Name = hardware.Name,
            Vendor = hardware.HardwareType switch
            {
                HardwareType.GpuNvidia => "NVIDIA",
                HardwareType.GpuAmd => "AMD",
                HardwareType.GpuIntel => "Intel",
                _ => "Unknown",
            },
        };

        double? coreTemp = null, hotSpotTemp = null, memoryLoad = null, d3dDedicatedMb = null;
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.Value is not float value || float.IsNaN(value) || float.IsInfinity(value))
            {
                continue;
            }
            switch (sensor.SensorType)
            {
                case SensorType.Load:
                    if (sensor.Name == "GPU Core")
                    {
                        gpu.UsagePercent = Math.Round(value, 1);
                    }
                    else if (sensor.Name == "GPU Memory")
                    {
                        memoryLoad = value;
                    }
                    else if (sensor.Name.StartsWith("D3D ", StringComparison.Ordinal))
                    {
                        var key = MapEngine(sensor.Name[4..]);
                        gpu.Engines[key] = Math.Round(gpu.Engines.TryGetValue(key, out var current) ? current + value : value, 1);
                    }
                    break;
                case SensorType.Temperature:
                    if (sensor.Name is "GPU Core" or "GPU Temperature")
                    {
                        coreTemp = Max(coreTemp, value);
                    }
                    else if (sensor.Name == "GPU Hot Spot")
                    {
                        hotSpotTemp = Max(hotSpotTemp, value);
                    }
                    break;
                case SensorType.SmallData:
                    if (sensor.Name == "GPU Memory Used")
                    {
                        gpu.VramUsedBytes = MbToBytes(value);
                    }
                    else if (sensor.Name == "GPU Memory Total")
                    {
                        gpu.VramTotalBytes = MbToBytes(value);
                    }
                    else if (sensor.Name == "D3D Dedicated Memory Used")
                    {
                        d3dDedicatedMb = value;
                    }
                    break;
            }
        }

        gpu.TemperatureC = coreTemp ?? hotSpotTemp;
        if (gpu.VramUsedBytes is null && d3dDedicatedMb is not null)
        {
            gpu.VramUsedBytes = MbToBytes(d3dDedicatedMb.Value);
        }
        if (gpu.VramUsedBytes is null && gpu.VramTotalBytes is not null && memoryLoad is not null)
        {
            gpu.VramUsedBytes = (long)Math.Round(gpu.VramTotalBytes.Value * memoryLoad.Value / 100.0);
        }
        if (gpu.UsagePercent is null && gpu.Engines.Count > 0)
        {
            gpu.UsagePercent = gpu.Engines.Values.Max();
        }
        return gpu;
    }

    private static bool IsGpu(HardwareType type) =>
        type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

    private static string MapEngine(string raw) => raw switch
    {
        "3D" => "3D",
        "Video Decode" => "VideoDecode",
        "Video Encode" => "VideoEncode",
        "Video Processing" => "VideoProcessing",
        "Copy" => "Copy",
        "Security" => "Security",
        "Overlay" => "Overlay",
        "VR" => "VR",
        _ when raw.StartsWith("Security", StringComparison.Ordinal) => "Security",
        _ when raw.StartsWith("Optical Flow", StringComparison.Ordinal) => "OpticalFlow",
        _ => raw.Replace(" ", string.Empty),
    };

    private static double? Max(double? current, double value) =>
        current is null ? value : Math.Max(current.Value, value);

    private static long MbToBytes(double megabytes) => (long)Math.Round(megabytes * 1024.0 * 1024.0);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        try
        {
            _computer?.Close();
        }
        catch
        {
            // 退出阶段忽略清理异常
        }
        _computer = null;
    }
}

using System.Runtime.InteropServices;
using Microsoft.Win32;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

/// <summary>CPU 使用率（总/每逻辑处理器）、当前频率、核心数与型号。</summary>
public sealed class CpuMonitor
{
    private readonly int _logicalCores;
    private readonly int _physicalCores;
    private readonly string _name;
    private bool _hasPreviousTimes;
    private ulong _prevIdle, _prevKernel, _prevUser;
    private Spi[]? _previousSpi;

    public CpuMonitor()
    {
        _logicalCores = (int)Native.GetActiveProcessorCount(0xFFFF);
        if (_logicalCores <= 0 || _logicalCores > 512)
        {
            _logicalCores = Math.Max(1, Environment.ProcessorCount);
        }
        _physicalCores = CountPhysicalCores();
        _name = ReadName();
        Prime();
    }

    /// <summary>记录初始时间片，保证第一帧就是有效的 1 秒区间平均值。</summary>
    public void Prime()
    {
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _prevIdle = idle.ToUInt64();
            _prevKernel = kernel.ToUInt64();
            _prevUser = user.ToUInt64();
            _hasPreviousTimes = true;
        }
        _previousSpi = QuerySpi(_logicalCores);
    }

    public CpuInfo Sample()
    {
        var info = new CpuInfo { Name = _name, PhysicalCores = _physicalCores, LogicalCores = _logicalCores };

        if (Native.GetSystemTimes(out var idle, out var kernel, out var user) && _hasPreviousTimes)
        {
            var idleNow = idle.ToUInt64();
            var kernelNow = kernel.ToUInt64();
            var userNow = user.ToUInt64();
            var idleDelta = (double)(idleNow - _prevIdle);
            var totalDelta = (double)((kernelNow - _prevKernel) + (userNow - _prevUser));
            _prevIdle = idleNow;
            _prevKernel = kernelNow;
            _prevUser = userNow;
            if (totalDelta > 0)
            {
                info.UsagePercent = Math.Round(Math.Clamp(100.0 * (1.0 - idleDelta / totalDelta), 0, 100), 1);
            }
        }

        var current = QuerySpi(_logicalCores);
        if (current is not null && _previousSpi is not null && current.Length == _previousSpi.Length)
        {
            var perCore = new double[current.Length];
            for (var i = 0; i < current.Length; i++)
            {
                var idleDelta = current[i].IdleTime - _previousSpi[i].IdleTime;
                var totalDelta = (current[i].KernelTime + current[i].UserTime) - (_previousSpi[i].KernelTime + _previousSpi[i].UserTime);
                perCore[i] = totalDelta > 0
                    ? Math.Round(Math.Clamp(100.0 * (1.0 - (double)idleDelta / totalDelta), 0, 100), 1)
                    : 0;
            }
            info.PerCorePercent = perCore;
        }
        _previousSpi = current;

        info.FrequencyMhz = QueryAverageFrequencyMhz(_logicalCores);
        return info;
    }

    private static Spi[]? QuerySpi(int count)
    {
        try
        {
            var size = Marshal.SizeOf<Spi>() * count;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = Native.NtQuerySystemInformation(8, buffer, size, out _);
                if (status != 0)
                {
                    return null;
                }
                var result = new Spi[count];
                for (var i = 0; i < count; i++)
                {
                    result[i] = Marshal.PtrToStructure<Spi>(buffer + i * Marshal.SizeOf<Spi>());
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return null;
        }
    }

    private static double QueryAverageFrequencyMhz(int count)
    {
        try
        {
            var bufferSize = Marshal.SizeOf<Ppi>() * count;
            var buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                var status = Native.CallNtPowerInformation(11, IntPtr.Zero, 0, buffer, (uint)bufferSize);
                if (status != 0)
                {
                    return 0;
                }
                double sum = 0;
                var used = 0;
                for (var i = 0; i < count; i++)
                {
                    var ppi = Marshal.PtrToStructure<Ppi>(buffer + i * Marshal.SizeOf<Ppi>());
                    if (ppi.CurrentMhz > 0)
                    {
                        sum += ppi.CurrentMhz;
                        used++;
                    }
                }
                return used > 0 ? Math.Round(sum / used, 0) : 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return 0;
        }
    }

    private static int CountPhysicalCores()
    {
        try
        {
            uint length = 0;
            Native.GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref length);
            if (length == 0)
            {
                return 0;
            }
            var buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!Native.GetLogicalProcessorInformationEx(0, buffer, ref length))
                {
                    return 0;
                }
                var offset = 0;
                var cores = 0;
                while (offset + 8 <= (int)length)
                {
                    var relationship = Marshal.ReadInt32(buffer, offset);
                    var size = Marshal.ReadInt32(buffer, offset + 4);
                    if (relationship == 0)
                    {
                        cores++;
                    }
                    if (size <= 0)
                    {
                        break;
                    }
                    offset += size;
                }
                return cores;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return 0;
        }
    }

    private static string ReadName()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) is string value && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }
        catch
        {
            // 忽略：退回默认名称
        }
        return "Unknown CPU";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Spi
    {
        public long IdleTime, KernelTime, UserTime, DpcTime, InterruptTime;
        public uint InterruptCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Ppi
    {
        public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdleState, CurrentIdleState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low, High;
        public ulong ToUInt64() => ((ulong)High << 32) | Low;
    }

    private static class Native
    {
        [DllImport("kernel32.dll")]
        public static extern uint GetActiveProcessorCount(ushort groupNumber);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int infoClass, IntPtr info, int infoLength, out int returnLength);

        [DllImport("powrprof.dll")]
        public static extern uint CallNtPowerInformation(int infoLevel, IntPtr input, uint inputLength, IntPtr output, uint outputLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);
    }
}

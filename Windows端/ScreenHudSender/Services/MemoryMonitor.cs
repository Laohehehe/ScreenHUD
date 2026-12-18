using System.ComponentModel;
using System.Runtime.InteropServices;
using ScreenHudSender.Models;

namespace ScreenHudSender.Services;

public sealed class MemoryMonitor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public MemoryInfo Sample()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        var total = (long)status.TotalPhys;
        var available = (long)status.AvailPhys;
        var used = total - available;
        return new MemoryInfo
        {
            TotalBytes = total,
            AvailableBytes = available,
            UsedBytes = used,
            UsagePercent = total > 0 ? Math.Round(used * 100.0 / total, 1) : 0,
        };
    }
}

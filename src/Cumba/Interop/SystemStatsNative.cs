using System.Runtime.InteropServices;
using Cumba.Core.SystemStats;

namespace Cumba.Interop;

/// <summary>The processor and memory counters behind the System widget (documented, kernel32).</summary>
internal static class SystemStatsNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    /// <summary>Each FILETIME is a 64-bit count of 100 ns, low part first.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    public static CpuTimes? ReadCpu() =>
        GetSystemTimes(out var idle, out var kernel, out var user)
            ? new CpuTimes((ulong)idle, (ulong)kernel, (ulong)user)
            : null;

    public static MemoryUse? ReadMemory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref status) ? MemoryUse.FromStatus(status.ullTotalPhys, status.ullAvailPhys) : null;
    }
}

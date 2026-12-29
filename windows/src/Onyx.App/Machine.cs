using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Onyx.App;

/// <summary>How busy the PC is. Each value is from 0 to 1; the graphics card is null where NVIDIA's own library is not there.</summary>
/// <param name="Degrees">Of the graphics card, in Celsius. Null: it does not say.</param>
internal sealed record Load(double Processor, double Memory, double? Graphics, double KbPerSecond, double? Degrees = null, int Processes = 0)
{
    public static string Rate(double kb) => kb < 1000 ? $"{kb:0} KB/s" : $"{kb / 1024:0.0} MB/s";
}

/// <summary>Reads it from Windows. Not on the thread of the windows: the network cards take their time.</summary>
internal sealed class Machine
{
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Size, Load; public ulong All, Free, AllPage, FreePage, AllVirtual, FreeVirtual, More; }
    [StructLayout(LayoutKind.Sequential)] private struct Use { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct Performance { public uint Size; public nuint Commit, CommitLimit, CommitPeak, All, Free, Cache, KernelAll, KernelPaged, KernelOther, Page; public uint Handles, Processes, Threads; }
    [DllImport("kernel32.dll")] private static extern bool K32GetPerformanceInfo(ref Performance now, uint size);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(nint device, out Use use);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(nint device, int sensor, out uint degrees);

    private (long Idle, long All) before;
    private (long Bytes, long At) sent;
    private bool? card;
    private nint device;

    /// <summary>The first time it takes a moment longer: how busy something is shows only between two looks.</summary>
    public Load Now()
    {
        if (before.All == 0)
        {
            GetSystemTimes(out var free, out var system, out var others);
            before = (free, system + others);
            Network();
            Thread.Sleep(300);
        }
        GetSystemTimes(out var idle, out var kernel, out var user);
        // The kernel's time holds the idle one.
        var (rest, all) = (idle - before.Idle, kernel + user - before.All);
        var busy = all <= 0 ? 0 : Math.Clamp(1 - (double)rest / all, 0, 1);
        before = (idle, kernel + user);
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        var counts = new Performance { Size = (uint)Marshal.SizeOf<Performance>() };
        K32GetPerformanceInfo(ref counts, counts.Size);
        var (graphics, degrees) = (Card(), Heat());
        return new(busy, memory.Load / 100.0, graphics, Network(), degrees, (int)counts.Processes);
    }

    private double? Card()
    {
        try
        {
            card ??= nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out device) == 0;
            return card == true && nvmlDeviceGetUtilizationRates(device, out var use) == 0 ? use.Gpu / 100.0 : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { card = false; return null; }
    }

    private double? Heat()
    {
        // A later driver may no longer have it.
        try { return card == true && nvmlDeviceGetTemperature(device, 0, out var degrees) == 0 ? degrees : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    private double Network()
    {
        try
        {
            var bytes = NetworkInterface.GetAllNetworkInterfaces()
                // Those that Windows and other programs lay over the real one would count the same bytes twice.
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 && n.GetIPProperties().GatewayAddresses.Count > 0)
                .Sum(n => { var s = n.GetIPStatistics(); return s.BytesReceived + s.BytesSent; });
            var now = Environment.TickCount64;
            var rate = sent.At == 0 || now <= sent.At ? 0 : Math.Max(0, bytes - sent.Bytes) / 1024.0 / ((now - sent.At) / 1000.0);
            sent = (bytes, now);
            return rate;
        }
        catch (NetworkInformationException e) { Native.Log("network", e); return 0; }
    }
}

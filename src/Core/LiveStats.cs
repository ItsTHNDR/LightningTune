using System.Runtime.InteropServices;

namespace PcTuneUp;

/// <summary>
/// CPU, RAM and GPU for the tray icon's hover text. CPU and RAM are two cheap Windows calls; the GPU is read only
/// while you hover (NVIDIA's own driver library when there is one, Windows' GPU counters otherwise).
/// </summary>
public static class LiveStats
{
    [StructLayout(LayoutKind.Sequential)] struct FILETIME { public uint Low, High; public ulong V => ((ulong)High << 32) | Low; }
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    static ulong lastIdle, lastTotal;
    public static int? CpuPct { get; private set; }

    /// <summary>Call every couple of seconds: CPU % since the last call.</summary>
    public static void SampleCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return;
        ulong total = kernel.V + user.V;   // kernel time includes idle
        if (lastTotal != 0 && total > lastTotal)
        {
            double busy = 1.0 - (double)(idle.V - lastIdle) / (total - lastTotal);
            CpuPct = (int)Math.Round(Math.Clamp(busy, 0, 1) * 100);
        }
        lastIdle = idle.V;
        lastTotal = total;
    }

    public static (int Pct, double UsedGb, double TotalGb) Ram()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, 0, 0);
        double total = m.ullTotalPhys / 1073741824.0, used = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
        return ((int)m.dwMemoryLoad, used, total);
    }

    // ---- GPU: NVML (NVIDIA) ----
    [StructLayout(LayoutKind.Sequential)] struct NvUtil { public uint Gpu, Memory; }
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvUtil util);
    static IntPtr nvDevice;
    static bool nvTried, nvOk;

    static bool Nvml()
    {
        if (nvTried) return nvOk;
        nvTried = true;
        try { nvOk = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out nvDevice) == 0; }
        catch { nvOk = false; }   // no NVIDIA driver
        return nvOk;
    }

    // ---- GPU: Windows counters (any brand) ----
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint count, IntPtr buffer);
    static IntPtr pdhQuery, pdhCounter;
    static bool pdhTried;
    const uint PDH_FMT_DOUBLE = 0x200;

    static int? PdhGpu()
    {
        try
        {
            if (!pdhTried)
            {
                pdhTried = true;
                if (PdhOpenQuery(null, IntPtr.Zero, out pdhQuery) != 0 || PdhAddEnglishCounter(pdhQuery, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out pdhCounter) != 0) { pdhQuery = IntPtr.Zero; return null; }
                PdhCollectQueryData(pdhQuery);
                return null;   // a rate needs two samples
            }
            if (pdhQuery == IntPtr.Zero || PdhCollectQueryData(pdhQuery) != 0) return null;
            uint size = 0;
            PdhGetFormattedCounterArray(pdhCounter, PDH_FMT_DOUBLE, ref size, out _, IntPtr.Zero);
            if (size == 0) return null;
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(pdhCounter, PDH_FMT_DOUBLE, ref size, out uint count, buf) != 0) return null;
                double sum = 0;
                int item = IntPtr.Size + 16;   // name pointer, then status + padding + double
                for (int i = 0; i < count; i++) sum += BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buf, i * item + IntPtr.Size + 8));
                return (int)Math.Round(Math.Clamp(sum, 0, 100));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch { return null; }
    }

    /// <summary>GPU use % and temperature (°C, NVIDIA only). Either can be null.</summary>
    public static (int? Pct, int? Temp) Gpu()
    {
        if (Nvml())
        {
            int? pct = null, temp = null;
            try { if (nvmlDeviceGetUtilizationRates(nvDevice, out var u) == 0) pct = (int)u.Gpu; } catch { }
            try { if (nvmlDeviceGetTemperature(nvDevice, 0, out var t) == 0) temp = (int)t; } catch { }
            return (pct, temp);
        }
        return (PdhGpu(), null);
    }

    /// <summary>The tray icon's hover text (Windows allows 127 characters).</summary>
    public static string TrayText(IReadOnlyList<int> diskTemps)
    {
        var (ramPct, used, total) = Ram();
        var (gpu, gpuTemp) = Gpu();
        var lines = new List<string>
        {
            Program.AppName,
            $"CPU {(CpuPct is { } c ? c + "%" : "...")}   RAM {ramPct}% ({used:0.0} of {total:0} GB)",
        };
        if (gpu != null || gpuTemp != null) lines.Add("GPU " + string.Join(", ", new[] { gpu is { } g ? g + "%" : "", gpuTemp is { } t ? t + "°C" : "" }.Where(s => s.Length > 0)));
        if (diskTemps.Count > 0) lines.Add(diskTemps.Count == 1 ? $"Disk {diskTemps[0]}°C" : $"Disks {diskTemps.Min()}-{diskTemps.Max()}°C");
        var text = string.Join("\n", lines);
        return text.Length > 127 ? text[..127] : text;
    }
}

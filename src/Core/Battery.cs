using System.Diagnostics;
using System.Xml.Linq;

namespace PcTuneUp;

public sealed record BatteryInfo(string Name, string Maker, string Chemistry, long DesignMWh, long FullMWh, int? Cycles)
{
    /// <summary>How much it holds now compared to new, in %.</summary>
    public int Health => DesignMWh > 0 ? (int)Math.Clamp(Math.Round(100.0 * FullMWh / DesignMWh), 0, 100) : 0;
}

/// <summary>Battery wear from Windows' own battery report (powercfg /batteryreport). Laptops only.</summary>
public static class BatteryReport
{
    public static bool HasBattery
    {
        get
        {
            if (Environment.GetEnvironmentVariable("PCTUNEUP_FAKE_BATTERY") == "1") return true;   // screenshots on a desktop
            var s = SystemInformation.PowerStatus.BatteryChargeStatus;
            return !s.HasFlag(BatteryChargeStatus.NoSystemBattery) && s != BatteryChargeStatus.Unknown;
        }
    }

    public static List<BatteryInfo> Read()
    {
        if (Environment.GetEnvironmentVariable("PCTUNEUP_FAKE_BATTERY") == "1")
            return [new BatteryInfo("Primary battery", "Example", "LiP", 56000, 47040, 312)];
        var file = Path.Combine(Path.GetTempPath(), $"lt-battery-{Environment.ProcessId}.xml");
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", $"/batteryreport /xml /output \"{file}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = Process.Start(psi)!) { p.StandardOutput.ReadToEnd(); p.WaitForExit(60_000); }
            return File.Exists(file) ? Parse(File.ReadAllText(file)) : [];
        }
        catch { return []; }
        finally { try { File.Delete(file); } catch { } }
    }

    public static List<BatteryInfo> Parse(string xml)
    {
        var list = new List<BatteryInfo>();
        try
        {
            var doc = XDocument.Parse(xml);
            foreach (var b in doc.Descendants().Where(e => e.Name.LocalName == "Battery"))
            {
                string V(string n) => b.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value.Trim() ?? "";
                long L(string n) => long.TryParse(V(n), out var x) ? x : 0;
                int? cycles = int.TryParse(V("CycleCount"), out var c) && c > 0 ? c : null;
                list.Add(new BatteryInfo(V("Id") is { Length: > 0 } id ? id : "Battery", V("Manufacturer"), V("Chemistry"), L("DesignCapacity"), L("FullChargeCapacity"), cycles));
            }
        }
        catch { }
        return list;
    }

    /// <summary>Windows' full HTML battery report, opened in the browser.</summary>
    public static void OpenFullReport()
    {
        var file = Path.Combine(Path.GetTempPath(), "LightningTune battery report.html");
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", $"/batteryreport /output \"{file}\"") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)!) p.WaitForExit(60_000);
            if (File.Exists(file)) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch { }
    }
}

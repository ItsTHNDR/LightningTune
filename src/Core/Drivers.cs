using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcTuneUp;

public sealed class DriverUpdate
{
    public required string Id { get; init; }          // Windows Update id, used to find it again at install time
    public required string Name { get; init; }
    public string Class { get; init; } = "";
    public string Manufacturer { get; init; } = "";
    public string Model { get; init; } = "";
    public DateTime? Date { get; init; }
    public long Size { get; init; }
    public string? NewVersion { get; init; }
    public string? Installed { get; set; }
    /// <summary>Hardware id the driver is for (matches a Device Manager problem device).</summary>
    public string HardwareId { get; init; } = "";
}

public sealed record DriverInstallResult(string Id, bool Ok, int Code);

/// <summary>Driver updates Windows Update has for this PC (same list as Settings > Windows Update > Optional updates).</summary>
public static class Drivers
{
    const string Query = "IsInstalled=0 and Type='Driver' and IsHidden=0";

    static dynamic NewSession() => Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;

    /// <summary>Asks Windows Update (takes ~10-60 s). Run on an STA thread. Read only.</summary>
    public static List<DriverUpdate> Search()
    {
        dynamic session = NewSession();
        dynamic result = session.CreateUpdateSearcher().Search(Query);
        var list = new List<DriverUpdate>();
        foreach (dynamic u in result.Updates)
        {
            string title = u.Title ?? "";
            DateTime? date = null;
            try { date = (DateTime)u.DriverVerDate; } catch { }
            list.Add(new DriverUpdate
            {
                Id = (string)u.Identity.UpdateID,
                Name = CleanName(title),
                Class = PrettyClass(Str(() => u.DriverClass)),
                Manufacturer = Str(() => u.DriverManufacturer),
                Model = Str(() => u.DriverModel),
                HardwareId = Str(() => u.DriverHardwareID),
                Date = date,
                Size = (long)(decimal)u.MaxDownloadSize,
                NewVersion = VersionIn(title),
            });
        }
        return list;
    }

    static string Str(Func<object?> get) { try { return get()?.ToString() ?? ""; } catch { return ""; } }

    /// <summary>Downloads and installs the picked updates. Needs admin. Run on an STA thread.</summary>
    public static (List<DriverInstallResult> Results, bool RebootNeeded) Install(IReadOnlyCollection<string> ids)
    {
        dynamic session = NewSession();
        dynamic found = session.CreateUpdateSearcher().Search(Query);
        dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        var order = new List<string>();
        foreach (dynamic u in found.Updates)
        {
            string id = u.Identity.UpdateID;
            if (!ids.Contains(id)) continue;
            if (!(bool)u.EulaAccepted) u.AcceptEula();
            coll.Add(u);
            order.Add(id);
        }
        var results = ids.Where(i => !order.Contains(i)).Select(i => new DriverInstallResult(i, false, -1)).ToList();   // gone since the scan
        if (order.Count == 0) return (results, false);

        dynamic dl = session.CreateUpdateDownloader();
        dl.Updates = coll;
        dl.Download();
        dynamic inst = session.CreateUpdateInstaller();
        inst.Updates = coll;
        dynamic res = inst.Install();
        for (int i = 0; i < order.Count; i++)
        {
            int code = (int)res.GetUpdateResult(i).ResultCode;   // 2 = succeeded, 3 = succeeded with errors
            results.Add(new DriverInstallResult(order[i], code is 2 or 3, code));
        }
        return (results, (bool)res.RebootRequired);
    }

    /// <summary>Installed driver version per device name (for "old → new"). Read only.</summary>
    public static Dictionary<string, string> InstalledVersions()
    {
        var json = PowerShell.Run("ConvertTo-Json -Compress -InputObject @(Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.DeviceName -and $_.DriverVersion } | Select-Object DeviceName, DriverVersion)");
        return ParseInstalled(json);
    }

    public static Dictionary<string, string> ParseInstalled(string json)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return map;
        using var doc = JsonDocument.Parse(json);
        foreach (var e in doc.RootElement.EnumerateArray())
            if (e.GetProperty("DeviceName").GetString() is { } n && e.GetProperty("DriverVersion").GetString() is { } v)
                map.TryAdd(n.Trim(), v.Trim());
        return map;
    }

    static readonly Regex VersionRx = new(@"\d+(\.\d+){1,3}");

    /// <summary>The driver version in a Windows Update title: "Intel ... Update (24.90.0.3)" or "Intel - Bluetooth - 24.90.0.3".</summary>
    public static string? VersionIn(string title)
    {
        var m = Regex.Match(title, @"\((\d+(\.\d+){1,3})\)\s*$");
        if (m.Success) return m.Groups[1].Value;
        var parts = title.Split(" - ");
        return parts.Length > 1 && VersionRx.Match(parts[^1].Trim()) is { Success: true } v && v.Value == parts[^1].Trim() ? v.Value : null;
    }

    /// <summary>Title without the trailing version.</summary>
    public static string CleanName(string title)
    {
        var t = Regex.Replace(title, @"\s*\(\d+(\.\d+){1,3}\)\s*$", "");
        var parts = t.Split(" - ");
        if (parts.Length > 1 && VersionIn(t) != null) t = string.Join(" - ", parts[..^1]);
        return t.Trim();
    }

    public static string PrettyClass(string c) => c.ToLowerInvariant() switch
    {
        "display" => "Graphics", "net" => "Network", "media" => "Sound", "hidclass" => "Input", "bluetooth" => "Bluetooth",
        "otherhardware" => "Other hardware", "system" => "System", "firmware" => "Firmware", "usb" => "USB",
        "scsiadapter" or "hdc" => "Storage", "printer" => "Printer", "camera" or "image" => "Camera", "monitor" => "Monitor",
        "" => "Driver", _ => c,
    };
}

/// <summary>A device with a yellow warning in Device Manager. Same-named ones get grouped (InstanceIds holds all of them).</summary>
public sealed record ProblemDevice(string Name, string InstanceId, string Class, int Code, List<string> HardwareIds)
{
    public List<string> InstanceIds { get; init; } = [InstanceId];
    public int Count => InstanceIds.Count;

    /// <summary>Made by software (ROOT\ or SWD\), not real hardware. Usually left behind by an uninstalled app (Intel XTU and the like).</summary>
    public bool Leftover => InstanceId.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || InstanceId.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Device Manager side: devices that aren't working, and its "scan for hardware changes" fix.</summary>
public static class DeviceManager
{
    /// <summary>Devices with a problem code. Read only. Skips ones you turned off (22) and unplugged ones (45).</summary>
    public static List<ProblemDevice> Problems() => Parse(PowerShell.Run(
        "ConvertTo-Json -Compress -Depth 3 -InputObject @(Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode<>0' | " +
        "Where-Object { $_.Present -ne $false } | Select-Object Name, DeviceID, PNPClass, ConfigManagerErrorCode, HardwareID)"));

    /// <summary>One row per kind of device: same name, code and type count as one ("x8").</summary>
    public static List<ProblemDevice> Group(List<ProblemDevice> list) => list
        .GroupBy(p => (p.Name.ToLowerInvariant(), p.Code, p.Class, p.Leftover))
        .Select(g => g.First() with { InstanceIds = g.Select(p => p.InstanceId).ToList(), HardwareIds = g.SelectMany(p => p.HardwareIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList() })
        .ToList();

    public static List<ProblemDevice> Parse(string json)
    {
        var list = new List<ProblemDevice>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            string S(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            int code = e.TryGetProperty("ConfigManagerErrorCode", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;
            if (code is 0 or 22 or 45) continue;
            var ids = new List<string>();
            if (e.TryGetProperty("HardwareID", out var h))
            {
                if (h.ValueKind == JsonValueKind.Array) ids.AddRange(h.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!));
                else if (h.ValueKind == JsonValueKind.String) ids.Add(h.GetString()!);
            }
            var id = S("DeviceID");
            if (id.Length == 0) continue;
            list.Add(new ProblemDevice(S("Name") is { Length: > 0 } n ? n : "Unknown device", id, Drivers.PrettyClass(S("PNPClass")), code, ids));
        }
        return list;
    }

    /// <summary>What Device Manager's problem code means, in plain words.</summary>
    public static string Explain(int code) => code switch
    {
        1 => "isn't set up right",
        3 => "its driver may be broken",
        10 => "can't start",
        12 => "is fighting another device for resources",
        14 => "needs a restart",
        18 or 19 => "its driver needs reinstalling",
        24 => "isn't working right",
        28 => "has no driver",
        31 or 37 or 39 or 40 or 41 => "its driver couldn't load",
        32 => "its driver service is turned off",
        43 => "stopped and reported a problem",
        48 => "its driver is blocked",
        52 => "its driver isn't signed",
        _ => "has a problem",
    };

    /// <summary>
    /// Device Manager's "scan for hardware changes" on one device: Windows looks again and installs the best driver
    /// it has for it (driver store, plus Windows Update if allowed). Needs admin. Returns the device's code afterwards.
    /// </summary>
    public static int? Fix(string instanceId)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("pnputil.exe", $"/scan-devices /instanceid \"{instanceId}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(120_000);
        }
        catch { }
        Thread.Sleep(3000);   // give Windows a moment to install
        return CodeOf(instanceId);
    }

    public static int? CodeOf(string instanceId)
    {
        var id = instanceId.Replace("'", "''");
        var text = PowerShell.Run($"$d = Get-CimInstance Win32_PnPEntity | Where-Object {{ $_.DeviceID -eq '{id}' }}; if ($d) {{ $d.ConfigManagerErrorCode }}").Trim();
        return int.TryParse(text, out var c) ? c : null;
    }
}

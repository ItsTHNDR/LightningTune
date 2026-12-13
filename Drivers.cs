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

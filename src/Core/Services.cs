using System.Text.Json;

namespace PcTuneUp;

public sealed record ServiceInfo(string Name, string Display, string StartMode, string State, string Title, string Note);

/// <summary>Windows services most people can turn off. Off = Disabled + stopped; on = how it was before (saved), else Manual.</summary>
public static class TweakServices
{
    public static readonly (string Name, string Title, string Note)[] Known =
    [
        ("Fax", "Fax", "Sends and gets faxes"),
        ("DiagTrack", "Telemetry", "Sends usage data to Microsoft"),
        ("dmwappushservice", "Device management push", "Work and school device management messages"),
        ("WerSvc", "Error reporting", "Sends crash reports to Microsoft"),
        ("MapsBroker", "Downloaded maps", "Updates offline maps for the Maps app"),
        ("RetailDemo", "Store demo mode", "For PCs on display in shops"),
        ("lfsvc", "Location", "Tells apps where you are, turn off if you never use location"),
        ("PhoneSvc", "Phone service", "Calls through Phone Link"),
        ("wisvc", "Windows Insider", "Only for Insider preview builds"),
        ("WpcMonSvc", "Parental controls", "Family safety limits"),
        ("SEMgrSvc", "Payments and NFC", "Tap to pay, rare on PCs"),
        ("icssvc", "Mobile hotspot", "Sharing this PC's internet"),
        ("RemoteRegistry", "Remote registry", "Lets other PCs change this one's registry"),
        ("TrkWks", "Link tracking", "Fixes shortcuts to files on other PCs in a network"),
        ("WMPNetworkSvc", "Media Player sharing", "Shares your music library on the network"),
        ("Spooler", "Printing", "Print spooler, turn off only if you have no printer"),
        ("XblAuthManager", "Xbox sign-in", "Needed by Game Pass and Xbox games"),
        ("XblGameSave", "Xbox cloud saves", "Needed by Game Pass and Xbox games"),
        ("XboxNetApiSvc", "Xbox networking", "Xbox party chat and multiplayer"),
        ("XboxGipSvc", "Xbox accessories", "Xbox controller settings and updates"),
    ];

    /// <summary>The known ones on this PC (Get-CimInstance Win32_Service, read only).</summary>
    public static List<ServiceInfo> List()
    {
        var filter = string.Join(" OR ", Known.Select(k => $"Name='{k.Name}'"));
        var json = PowerShell.Run($"Get-CimInstance Win32_Service -Filter \"{filter}\" | Select-Object Name, DisplayName, StartMode, State | ConvertTo-Json -Compress", 60_000);
        return Parse(json);
    }

    public static List<ServiceInfo> Parse(string json)
    {
        var list = new List<ServiceInfo>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
        foreach (var e in items)
        {
            string S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var k = Known.FirstOrDefault(x => x.Name.Equals(S("Name"), StringComparison.OrdinalIgnoreCase));
            if (k.Name == null) continue;
            list.Add(new ServiceInfo(k.Name, S("DisplayName"), S("StartMode"), S("State"), k.Title, k.Note));
        }
        return list.OrderBy(s => Array.FindIndex(Known, k => k.Name == s.Name)).ToList();
    }

    public static bool IsOn(ServiceInfo s) => !s.StartMode.Equals("Disabled", StringComparison.OrdinalIgnoreCase);

    /// <summary>Printers that aren't Windows' own PDF/XPS/OneNote/Fax ones.</summary>
    public static bool HasRealPrinter()
    {
        try
        {
            foreach (string p in System.Drawing.Printing.PrinterSettings.InstalledPrinters)
                if (!(p.Contains("PDF", StringComparison.OrdinalIgnoreCase) || p.Contains("XPS", StringComparison.OrdinalIgnoreCase)
                      || p.Contains("OneNote", StringComparison.OrdinalIgnoreCase) || p.Equals("Fax", StringComparison.OrdinalIgnoreCase)))
                    return true;
        }
        catch { return true; }   // can't tell: assume there is one
        return false;
    }

    /// <summary>"Auto" from Win32_Service = Set-Service's "Automatic".</summary>
    public static string ModeFor(string startMode) => startMode.ToLowerInvariant() switch
    {
        "auto" or "automatic" => "Automatic",
        "disabled" => "Manual",   // was already off before we saved anything: on = Manual
        _ => "Manual",
    };

    /// <summary>Turns it off (Disabled, stopped) or back on. Needs admin. Returns null when it worked.</summary>
    public static string? Set(ServiceInfo s, bool on)
    {
        var saved = AppSettings.Current.ServiceModes;
        string script;
        if (!on)
        {
            if (IsOn(s)) { saved[s.Name] = ModeFor(s.StartMode); AppSettings.Current.Save(); }
            script = $"Set-Service -Name '{s.Name}' -StartupType Disabled -ErrorAction Stop; Stop-Service -Name '{s.Name}' -Force -ErrorAction SilentlyContinue";
        }
        else
        {
            string mode = saved.GetValueOrDefault(s.Name) ?? "Manual";
            script = $"Set-Service -Name '{s.Name}' -StartupType {mode} -ErrorAction Stop" + (mode == "Automatic" ? $"; Start-Service -Name '{s.Name}' -ErrorAction SilentlyContinue" : "");
        }
        var outp = PowerShell.Run($"try {{ {script}; 'OK' }} catch {{ 'Error: ' + $_.Exception.Message }}", 60_000);
        var last = outp.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
        return last == "OK" ? null : last.StartsWith("Error: ") ? last[7..] : "Windows didn't say why";
    }
}

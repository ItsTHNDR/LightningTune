using System.Text.Json;

namespace PcTuneUp;

/// <summary>A Store app Windows came with. Removing it is for you only and it can come back from the Microsoft Store.</summary>
public sealed record BloatApp(string Package, string FullName, string Name, string Note, bool SomeUseIt, string Version);

/// <summary>Known preinstalled apps (Store packages), matched by package name. Nothing Windows needs to run is on the list.</summary>
public static class Bloat
{
    // (package name or prefix*, friendly name, note, some people use it)
    public static readonly (string Package, string Name, string Note, bool SomeUseIt)[] Known =
    [
        ("king.com.*", "King games", "Candy Crush and friends", false),
        ("Microsoft.BingNews", "News", "Microsoft Start news feed", false),
        ("Microsoft.BingWeather", "Weather", "Weather app", true),
        ("Microsoft.BingSports", "Sports", "Sports scores", false),
        ("Microsoft.BingFinance", "Money", "Stocks and finance news", false),
        ("Microsoft.BingSearch", "Bing Search", "Bing search box add-on", false),
        ("Microsoft.GetHelp", "Get Help", "Microsoft support chat", false),
        ("Microsoft.Getstarted", "Tips", "Windows tips", false),
        ("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection", "Card games with ads", false),
        ("Microsoft.People", "People", "Old contacts app", false),
        ("Microsoft.SkypeApp", "Skype", "Skype is shut down", false),
        ("Microsoft.ZuneVideo", "Movies & TV", "Old video player", false),
        ("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office hub)", "Ad for Office, not Office itself", false),
        ("Microsoft.Todos", "Microsoft To Do", "To-do list", true),
        ("Clipchamp.Clipchamp", "Clipchamp", "Video editor", true),
        ("Microsoft.549981C3F5F10", "Cortana", "Old assistant", false),
        ("MicrosoftTeams", "Teams (personal)", "Chat app", true),
        ("MSTeams", "Teams", "Chat app", true),
        ("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Sends feedback to Microsoft", false),
        ("Microsoft.WindowsMaps", "Maps", "Offline maps", false),
        ("Microsoft.MixedReality.Portal", "Mixed Reality Portal", "For VR headsets", false),
        ("Microsoft.PowerAutomateDesktop", "Power Automate", "Automation tool", false),
        ("Microsoft.YourPhone", "Phone Link", "Connects your phone", true),
        ("Microsoft.GamingApp", "Xbox app", "Game Pass and Xbox store", true),
        ("Microsoft.XboxApp", "Xbox Console Companion", "Old Xbox app", false),
        ("Microsoft.XboxGamingOverlay", "Game Bar", "Win+G, game clips and FPS counter", true),
        ("Microsoft.XboxSpeechToTextOverlay", "Xbox speech to text", "Game chat captions", false),
        ("Microsoft.Microsoft3DViewer", "3D Viewer", "Opens 3D files", false),
        ("Microsoft.Print3D", "Print 3D", "3D printing", false),
        ("Microsoft.MSPaint", "Paint 3D", "Not the normal Paint", false),
        ("Microsoft.3DBuilder", "3D Builder", "3D models", false),
        ("Microsoft.OneConnect", "Mobile Plans", "Carrier data plans", false),
        ("Microsoft.Messaging", "Messaging", "Old SMS app", false),
        ("Microsoft.Wallet", "Wallet", "Old payments app", false),
        ("Microsoft.WindowsCommunicationsApps", "Mail and Calendar", "Old mail app", true),
        ("Microsoft.OutlookForWindows", "Outlook (new)", "Mail app", true),
        ("Microsoft.Windows.DevHome", "Dev Home", "Developer dashboard", false),
        ("Microsoft.Copilot", "Copilot", "AI chat app", true),
        ("Microsoft.Office.OneNote", "OneNote for Windows 10", "Old OneNote", true),
        ("Microsoft.WindowsSoundRecorder", "Sound Recorder", "Records audio", true),
        ("Microsoft.WindowsAlarms", "Clock", "Alarms and timers", true),
        ("Microsoft.ZuneMusic", "Media Player", "Plays music and videos", true),
        ("Disney.37853FC22B2CE", "Disney+", "Preinstalled ad app", false),
        ("AmazonVideo.PrimeVideo", "Prime Video", "Preinstalled ad app", false),
        ("BytedancePte.Ltd.TikTok", "TikTok", "Preinstalled ad app", false),
        ("Facebook.*", "Facebook / Instagram", "Preinstalled ad app", false),
        ("*.Netflix", "Netflix", "Preinstalled ad app", true),
        ("*.LinkedInforWindows", "LinkedIn", "Preinstalled ad app", false),
    ];

    public static (string Name, string Note, bool SomeUseIt)? Match(string package)
    {
        foreach (var k in Known)
        {
            bool hit = k.Package.StartsWith('*') ? package.EndsWith(k.Package[1..], StringComparison.OrdinalIgnoreCase)
                : k.Package.EndsWith('*') ? package.StartsWith(k.Package[..^1], StringComparison.OrdinalIgnoreCase)
                : package.Equals(k.Package, StringComparison.OrdinalIgnoreCase);
            if (hit) return (k.Name, k.Note, k.SomeUseIt);
        }
        return null;
    }

    /// <summary>The known ones installed for you right now (Get-AppxPackage, read only).</summary>
    public static List<BloatApp> List()
    {
        var json = PowerShell.Run("Get-AppxPackage | Where-Object { -not $_.IsFramework -and $_.SignatureKind -ne 'System' } | Select-Object Name, PackageFullName, Version | ConvertTo-Json -Compress", 120_000);
        return Parse(json);
    }

    public static List<BloatApp> Parse(string json)
    {
        var list = new List<BloatApp>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
        foreach (var e in items)
        {
            string S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var name = S("Name");
            if (Match(name) is not { } m) continue;
            if (list.Any(x => x.Package == name)) continue;
            list.Add(new BloatApp(name, S("PackageFullName"), m.Name, m.Note, m.SomeUseIt, S("Version")));
        }
        return list.OrderBy(x => x.SomeUseIt).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Removes it for you (Remove-AppxPackage). Returns null when it worked, else why not.</summary>
    public static string? Remove(BloatApp a)
    {
        var name = a.FullName.Replace("'", "''");
        var outp = PowerShell.Run($"try {{ Remove-AppxPackage -Package '{name}' -ErrorAction Stop; 'OK' }} catch {{ 'Error: ' + $_.Exception.Message }}", 300_000).Trim();
        var last = outp.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
        return last == "OK" ? null : last.StartsWith("Error: ") ? last[7..] : "Windows didn't say why";
    }
}

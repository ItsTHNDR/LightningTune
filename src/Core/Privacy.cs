using System.Diagnostics;
using Microsoft.Win32;

namespace PcTuneUp;

/// <summary>Cleaner > Privacy: traces of what you did (recent files, Run box, searches, clipboard). Counted in items, not bytes. Never auto-cleaned.</summary>
public static class PrivacyItems
{
    public static IEnumerable<JunkItem> All() =>
    [
        new RecentFilesItem { Name = "Recent files list", Note = "Recent files in Explorer and the lists on taskbar icons", Category = JunkCategory.Privacy, DefaultOn = false },
        new RegistryListItem { Name = "Run box history", Note = "What you typed in Win+R", Category = JunkCategory.Privacy, DefaultOn = false,
            Key = "Run box history", SubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU" },
        new RegistryListItem { Name = "Explorer address bar", Note = "Paths you typed in Explorer's address bar", Category = JunkCategory.Privacy, DefaultOn = false,
            Key = "Explorer address bar", SubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths" },
        new RegistryListItem { Name = "Explorer search history", Note = "What you searched for in Explorer", Category = JunkCategory.Privacy, DefaultOn = false,
            Key = "Explorer search history", SubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery" },
        new ClipboardItem { Name = "Clipboard", Note = "What you copied, and the Win+V history (pinned items stay)", Category = JunkCategory.Privacy, DefaultOn = false },
        new DnsCacheItem { Name = "DNS cache", Note = "Websites this PC looked up recently", Category = JunkCategory.Privacy, DefaultOn = false },
    ];
}

public sealed class RecentFilesItem : JunkItem
{
    public override bool ShowsCount => true;
    static IEnumerable<string> Files()
    {
        var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        foreach (var dir in new[] { recent, Path.Combine(recent, "AutomaticDestinations"), Path.Combine(recent, "CustomDestinations") })
        {
            if (!Directory.Exists(dir)) continue;
            string[] files;
            try { files = Directory.GetFiles(dir); } catch { continue; }
            foreach (var f in files) if (!f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)) yield return f;
        }
    }

    public override long Measure()
    {
        var files = Files().ToList();
        LastCount = files.Count;
        return files.Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
    }

    protected override void CleanCore(CleanResult r)
    {
        foreach (var f in Files())
        {
            try { long n = new FileInfo(f).Length; File.Delete(f); r.FreedBytes += n; r.Cleared++; }
            catch { r.FilesInUse++; }
        }
    }
}

/// <summary>A history list kept as values in one registry key (Run box, typed paths, searches). Just you, no admin.</summary>
public sealed class RegistryListItem : JunkItem
{
    public required string SubKey { get; init; }
    public override bool ShowsCount => true;

    string[] Entries()
    {
        using var k = Registry.CurrentUser.OpenSubKey(SubKey);
        if (k == null) return [];
        return k.GetValueNames().Where(n => n.Length > 0 && !n.Equals("MRUList", StringComparison.OrdinalIgnoreCase) && !n.Equals("MRUListEx", StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public override long Measure() { LastCount = Entries().Length; return 0; }

    protected override void CleanCore(CleanResult r)
    {
        using var k = Registry.CurrentUser.OpenSubKey(SubKey, writable: true);
        if (k == null) return;
        foreach (var n in k.GetValueNames()) { try { k.DeleteValue(n, false); if (n is not ("MRUList" or "MRUListEx" or "")) r.Cleared++; } catch { } }
        foreach (var sub in k.GetSubKeyNames()) { try { k.DeleteSubKeyTree(sub, false); } catch { } }   // searches keep per-folder lists in subkeys
    }
}

public sealed class ClipboardItem : JunkItem
{
    public override bool ShowsCount => true;
    public override long Measure()
    {
        try { LastCount = Clipboard.GetDataObject()?.GetFormats().Length > 0 ? 1 : 0; } catch { LastCount = 0; }
        return 0;
    }

    protected override void CleanCore(CleanResult r)
    {
        try { if (Clipboard.GetDataObject()?.GetFormats().Length > 0) r.Cleared++; Clipboard.Clear(); } catch { }
        // Win+V history: Windows' own call, only reachable from PowerShell 5 without extra packages
        try { PowerShell.Run("[void][Windows.ApplicationModel.DataTransfer.Clipboard,Windows.ApplicationModel.DataTransfer,ContentType=WindowsRuntime]::ClearHistory()", 20_000); } catch { }
    }
}

public sealed class DnsCacheItem : JunkItem
{
    public override bool ShowsCount => true;
    public override long Measure()
    {
        try
        {
            var outp = Run("/displaydns");
            LastCount = outp.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Record Name", StringComparison.OrdinalIgnoreCase)).Select(l => l[(l.IndexOf(':') + 1)..].Trim()).Distinct().Count();
        }
        catch { LastCount = 0; }
        return 0;
    }

    protected override void CleanCore(CleanResult r) { int n = LastCount; Run("/flushdns"); r.Cleared = n; }

    public static string Run(string args)
    {
        var psi = new ProcessStartInfo("ipconfig.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(60_000)) { try { p.Kill(); } catch { } }
        return o.Result;
    }
}

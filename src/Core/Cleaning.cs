using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcTuneUp;

public sealed class CleanResult
{
    public long FreedBytes;
    public int FilesInUse;
    public int Cleared;   // items, for Privacy
    public string? SkippedReason;
}

/// <summary>Cleaner tabs. Disk = everything that isn't a browser, GPU driver or Windows thing.</summary>
public enum JunkCategory { Disk, Browser, Driver, Windows, Privacy }

/// <summary>One kind of junk the app knows how to measure and clean.</summary>
public abstract class JunkItem
{
    public required string Name { get; init; }
    public string Note { get; init; } = "";
    public bool DefaultOn { get; init; } = true;
    /// <summary>Process names that must be closed before this gets cleaned.</summary>
    public string[] BlockedBy { get; init; } = [];
    /// <summary>Only cleanable when the app runs as admin (system folders).</summary>
    public bool RequiresAdmin { get; init; }
    /// <summary>Stable id for saved choices (defaults to Name; custom folders use their path).</summary>
    public string? Key { get; init; }
    public string Id => Key ?? Name;
    /// <summary>Which Cleaner tab it shows in.</summary>
    public JunkCategory Category { get; init; } = JunkCategory.Disk;

    /// <summary>Privacy items count entries instead of bytes (Measure sets LastCount).</summary>
    public virtual bool ShowsCount => false;
    public int LastCount { get; set; }
    public long LastSize { get; set; }
    public string? LastBlocker { get; set; }
    public bool Selected { get; set; }

    public string? RunningBlocker()
    {
        foreach (var name in BlockedBy)
        {
            var procs = Process.GetProcessesByName(name);
            bool running = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            if (running) return name;
        }
        return null;
    }

    public abstract long Measure();
    protected abstract void CleanCore(CleanResult r);

    public CleanResult Clean()
    {
        var r = new CleanResult();
        if (RequiresAdmin && !Util.IsAdmin) { r.SkippedReason = "needs admin"; return r; }
        var blocker = RunningBlocker();
        if (blocker != null) { r.SkippedReason = $"{blocker} is open"; return r; }
        CleanCore(r);
        return r;
    }
}

public static class FileOps
{
    static readonly EnumerationOptions Opts = new() { IgnoreInaccessible = true, AttributesToSkip = 0 };

    public static bool IsLink(FileSystemInfo i) => (i.Attributes & FileAttributes.ReparsePoint) != 0;

    public static List<FileSystemInfo> Children(DirectoryInfo d, string filter = "*")
    {
        try { return d.EnumerateFileSystemInfos(filter, Opts).ToList(); }
        catch { return []; }
    }

    /// <summary>Size of a file or folder tree. Links (junctions, symlinks) count as 0 and are never followed.</summary>
    public static long SizeOf(FileSystemInfo i)
    {
        if (i is FileInfo f) { try { return IsLink(f) ? 0 : f.Length; } catch { return 0; } }
        if (IsLink(i)) return 0;
        long total = 0;
        foreach (var c in Children((DirectoryInfo)i)) total += SizeOf(c);
        return total;
    }

    public static DateTime NewestWrite(FileSystemInfo i)
    {
        var newest = i.LastWriteTime;
        if (i is DirectoryInfo d && !IsLink(d))
            foreach (var c in Children(d)) { var t = NewestWrite(c); if (t > newest) newest = t; }
        return newest;
    }

    public static bool ContainsExtension(FileSystemInfo i, string[] exts)
    {
        if (i is FileInfo) return exts.Contains(i.Extension, StringComparer.OrdinalIgnoreCase);
        if (IsLink(i)) return false;
        return Children((DirectoryInfo)i).Any(c => ContainsExtension(c, exts));
    }

    /// <summary>
    /// Deletes a file or folder tree. Files in use are counted and left alone.
    /// A link is removed by itself; whatever it points to is never touched.
    /// </summary>
    public static void Delete(FileSystemInfo i, CleanResult r)
    {
        if (i is FileInfo f)
        {
            try
            {
                long len = IsLink(f) ? 0 : f.Length;
                if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                f.Delete();
                r.FreedBytes += len;
            }
            catch { r.FilesInUse++; }
            return;
        }
        var d = (DirectoryInfo)i;
        if (!IsLink(d)) foreach (var c in Children(d)) Delete(c, r);
        try { d.Delete(false); } catch { /* something inside was in use */ }
    }
}

public static class PathGlob
{
    /// <summary>Expands env vars and '*' folder segments, e.g. %LOCALAPPDATA%\Google\Chrome\User Data\*\Cache.</summary>
    public static List<string> Expand(string pattern)
    {
        var parts = Environment.ExpandEnvironmentVariables(pattern).Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var current = new List<string> { parts[0] + "\\" };
        foreach (var seg in parts.Skip(1))
        {
            var next = new List<string>();
            foreach (var dir in current)
            {
                if (seg.Contains('*')) { try { next.AddRange(Directory.GetDirectories(dir, seg)); } catch { } }
                else { var p = Path.Combine(dir, seg); if (Directory.Exists(p)) next.Add(p); }
            }
            current = next;
        }
        return current;
    }
}

/// <summary>Empties the contents of cache folders (the folders themselves stay).</summary>
public sealed class FolderItem : JunkItem
{
    public required string[] Folders { get; init; }
    public string Filter { get; init; } = "*";

    List<FileSystemInfo> Entries()
    {
        var list = new List<FileSystemInfo>();
        foreach (var pattern in Folders)
            foreach (var path in PathGlob.Expand(pattern))
                list.AddRange(FileOps.Children(new DirectoryInfo(path), Filter));
        return list;
    }

    public override long Measure() => Entries().Sum(FileOps.SizeOf);
    protected override void CleanCore(CleanResult r) { foreach (var e in Entries()) FileOps.Delete(e, r); }
}

/// <summary>
/// User temp folder with safety rules: keeps Claude's folder, anything holding Blender
/// autosaves, and anything touched since boot or in the last 24 hours (likely in use).
/// </summary>
public sealed class TempItem : JunkItem
{
    public string Root { get; init; } = Path.GetTempPath();
    public DateTime? FixedCutoff { get; init; }
    public static readonly string[] KeepFolders = ["claude"];
    public static readonly string[] KeepExtensions = [".blend", ".blend1", ".blend2"];

    public DateTime Cutoff
    {
        get
        {
            if (FixedCutoff is { } c) return c;
            var boot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
            var dayAgo = DateTime.Now.AddHours(-24);
            return boot < dayAgo ? boot : dayAgo;
        }
    }

    List<FileSystemInfo> Deletable()
    {
        var root = new DirectoryInfo(Root);
        if (!root.Exists) return [];
        var cutoff = Cutoff;
        return FileOps.Children(root).Where(e =>
            !KeepFolders.Contains(e.Name, StringComparer.OrdinalIgnoreCase) &&
            FileOps.NewestWrite(e) < cutoff &&
            !FileOps.ContainsExtension(e, KeepExtensions)).ToList();
    }

    public override long Measure() => Deletable().Sum(FileOps.SizeOf);
    protected override void CleanCore(CleanResult r) { foreach (var e in Deletable()) FileOps.Delete(e, r); }
}

public sealed class RecycleBinItem : JunkItem
{
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);

    const uint NoConfirmation = 0x1, NoProgressUi = 0x2, NoSound = 0x4;

    public int LastHResult { get; private set; }

    public override long Measure()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        LastHResult = SHQueryRecycleBin(null, ref info);
        return LastHResult == 0 ? info.i64Size : 0;
    }

    protected override void CleanCore(CleanResult r)
    {
        long before = Measure();
        SHEmptyRecycleBin(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);
        r.FreedBytes = Math.Max(0, before - Measure());
    }
}

/// <summary>
/// Old files inside some folders (logs, app temp folders). Only files older than MinAge go, folders stay,
/// files in use are skipped. Folders can come from a function so slow lookups run during the scan, not before.
/// </summary>
public sealed class OldFilesItem : JunkItem
{
    public string[] Folders { get; init; } = [];
    public Func<IEnumerable<string>>? FindFolders { get; init; }
    /// <summary>Only these file types (".log"...). Null = any file.</summary>
    public string[]? Extensions { get; init; }
    public TimeSpan MinAge { get; init; } = TimeSpan.FromDays(3);
    /// <summary>Extra rule a file must pass (log files: .log, .txt, .gz and app.log.1 style).</summary>
    public Func<FileInfo, bool>? Match { get; init; }

    /// <summary>Looks like a log: .log .txt .etl .gz .old, or a rotated one like app.log.1.</summary>
    public static bool LogLike(FileInfo f) => f.Extension.ToLowerInvariant() is ".log" or ".txt" or ".etl" or ".gz" or ".old"
        || (f.Extension.Length > 1 && f.Extension.Skip(1).All(char.IsAsciiDigit) && f.Name.Contains(".log", StringComparison.OrdinalIgnoreCase));

    /// <summary>Folder names never gone into.</summary>
    public string[] SkipFolders { get; init; } = [];
    /// <summary>File types never deleted (Blender autosaves in temp folders).</summary>
    public string[] KeepExtensions { get; init; } = [];

    public IEnumerable<string> Roots() => Folders.SelectMany(PathGlob.Expand).Concat(FindFolders?.Invoke() ?? []);

    public List<FileInfo> Files()
    {
        var cutoff = DateTime.Now - MinAge;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<FileInfo>();
        void Walk(DirectoryInfo d)
        {
            foreach (var c in FileOps.Children(d))
            {
                if (FileOps.IsLink(c)) continue;
                if (c is DirectoryInfo sub) { if (!SkipFolders.Contains(sub.Name, StringComparer.OrdinalIgnoreCase)) Walk(sub); }
                else if (c is FileInfo f && f.LastWriteTime < cutoff && (Extensions == null || Extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase))
                         && !KeepExtensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase) && (Match == null || Match(f)) && seen.Add(f.FullName))
                    list.Add(f);
            }
        }
        foreach (var root in Roots()) { var d = new DirectoryInfo(root); if (d.Exists && !FileOps.IsLink(d)) Walk(d); }
        return list;
    }

    public override long Measure() => Files().Sum(f => { try { return f.Length; } catch { return 0L; } });
    protected override void CleanCore(CleanResult r) { foreach (var f in Files()) FileOps.Delete(f, r); }
}

/// <summary>Windows Update's sharing cache (Delivery Optimization). Cleaned with Windows' own command.</summary>
public sealed class DeliveryOptimizationItem : JunkItem
{
    public static string Folder => Environment.ExpandEnvironmentVariables(@"%SystemRoot%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache");

    public override long Measure()
    {
        var d = new DirectoryInfo(Folder);
        if (d.Exists) return FileOps.SizeOf(d);
        try { return long.TryParse(PowerShell.Run("(Get-DeliveryOptimizationPerfSnap -ErrorAction Stop).CacheSizeBytes").Trim(), out var n) ? n : 0; }   // folder needs admin to read
        catch { return 0; }
    }

    protected override void CleanCore(CleanResult r)
    {
        long before = Measure();
        try { PowerShell.Run("Delete-DeliveryOptimizationCache -Force -ErrorAction Stop", 300_000); } catch { }
        if (Measure() >= before)   // the command isn't there: delete the files ourselves
            foreach (var e in FileOps.Children(new DirectoryInfo(Folder))) FileOps.Delete(e, new CleanResult());
        r.FreedBytes = Math.Max(0, before - Measure());
    }
}

/// <summary>Old System Restore points. Keeps the newest one. Needs admin.</summary>
public sealed class RestorePointsItem : JunkItem
{
    /// <summary>"count usedBytes" for the system drive (count of restore points, space all of them use).</summary>
    const string Query = """
        $rp = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue); $used = 0
        try { $v = Get-CimInstance Win32_Volume -Filter "DriveLetter='$($env:SystemDrive)'"; $s = @(Get-CimInstance Win32_ShadowStorage | Where-Object { $_.Volume.DeviceID -eq $v.DeviceID }); if ($s.Count) { $used = [int64]$s[0].UsedSpace } } catch {}
        "$($rp.Count) $used"
        """;

    public static (int Count, long Used) Parse(string text)
    {
        var p = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 2 && int.TryParse(p[0], out var c) && long.TryParse(p[1], out var u) ? (c, u) : (0, 0);
    }

    static (int Count, long Used) Read() { try { return Parse(PowerShell.Run(Query)); } catch { return (0, 0); } }

    /// <summary>Space all restore points use, only when there's more than one (the newest always stays).</summary>
    public override long Measure() { if (!Util.IsAdmin) return 0; var (c, u) = Read(); return c >= 2 ? u : 0; }

    protected override void CleanCore(CleanResult r)
    {
        var before = Read();
        if (before.Count < 2) return;
        PowerShell.Run("""
            Add-Type -Namespace LightningTune -Name SR -MemberDefinition '[DllImport("srclient.dll")] public static extern int SRRemoveRestorePoint(int index);'
            $rp = @(Get-ComputerRestorePoint | Sort-Object SequenceNumber)
            if ($rp.Count -gt 1) { $rp[0..($rp.Count - 2)] | ForEach-Object { [void][LightningTune.SR]::SRRemoveRestorePoint([int]$_.SequenceNumber) } }
            """, 300_000);
        r.FreedBytes = Math.Max(0, before.Used - Read().Used);
    }
}

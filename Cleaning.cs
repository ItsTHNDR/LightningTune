using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcTuneUp;

public sealed class CleanResult
{
    public long FreedBytes;
    public int FilesInUse;
    public string? SkippedReason;
}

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

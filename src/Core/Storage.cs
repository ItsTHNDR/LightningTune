using System.IO.Enumeration;
using System.Security.Cryptography;

namespace PcTuneUp;

/// <summary>Size and file count of a folder, everything under it included.</summary>
public readonly record struct FolderStat(long Size, int Files);

/// <summary>What one walk of a drive found. Big Files, Folders, Duplicates and Empty folders all read from it.</summary>
public sealed class DriveScanResult
{
    public required string Root { get; init; }
    public long Seen { get; set; }
    public DateTime When { get; } = DateTime.Now;
    /// <summary>Biggest files, outside Windows, apps and game libraries.</summary>
    public List<BigFile> Big { get; set; } = [];
    /// <summary>Every folder on the drive, Windows included (the folder map).</summary>
    public Dictionary<string, FolderStat> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Folder -> the folders right inside it.</summary>
    public Dictionary<string, List<string>> Kids { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Files of at least 1 MB you're allowed to delete (duplicate check).</summary>
    public List<BigFile> Candidates { get; } = [];
    /// <summary>Folders with no files anywhere inside, outermost only, safe spots only.</summary>
    public List<BigFile> Empty { get; set; } = [];
}

/// <summary>
/// Walks a whole drive once. Folder sizes count everything; big files, duplicates and empty folders only come from
/// places it's safe to delete from (same skip list as Big Files, plus extra rules for empty folders).
/// </summary>
public static class DriveScan
{
    public const long DuplicateMin = 1L << 20;

    // Never offered as empty folders: Windows expects these to exist, or they're your own top folders
    static readonly HashSet<string> EmptyKeepNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".venv", "venv", "site-packages", ".vs", ".idea", "Library", "Packages", "Microsoft",
        "Desktop", "Documents", "Downloads", "Music", "Pictures", "Videos", "Favorites", "Links", "Saved Games",
        "Searches", "Contacts", "3D Objects", "OneDrive", "Start Menu", "Templates", "SendTo", "Recent",
    };
    static readonly HashSet<string> UsersKeep = new(StringComparer.OrdinalIgnoreCase) { "Default", "Public", "All Users", "Default User" };

    /// <summary>True when the folder may be offered for deleting (Big Files' skip list, checked on the whole path).</summary>
    public static bool Deletable(string root, string dir)
    {
        root = root.TrimEnd('\\');
        if (dir.Length <= root.Length) return true;
        var parts = dir[(root.Length + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        string parent = root;
        foreach (var p in parts)
        {
            if (BigFiles.SkipFolder(parent, p, root)) return false;
            parent = parent + "\\" + p;
        }
        return true;
    }

    /// <summary>
    /// Only whole app folders an uninstall left empty: AppData\Local|Roaming|LocalLow\App and Documents\App (a maker folder left empty shows as one).
    /// Empty folders inside apps that are still installed are often needed (logs, dumps, databases), so those never show.
    /// </summary>
    public static bool EmptyAllowed(string root, string dir)
    {
        root = root.TrimEnd('\\');
        if (!Deletable(root, dir) || dir.Length <= root.Length + 1) return false;
        var p = dir[(root.Length + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        if (p.Length < 4 || !Is(p[0], "Users") || UsersKeep.Contains(p[1])) return false;
        bool appData = Is(p[2], "AppData") && p.Length == 5 && (Is(p[3], "Local") || Is(p[3], "Roaming") || Is(p[3], "LocalLow"));
        bool docs = Is(p[2], "Documents") && p.Length == 4;
        if (!appData && !docs) return false;
        if (p.Skip(appData ? 4 : 3).Any(x => EmptyKeepNames.Contains(x) || Is(x, "Temp"))) return false;
        return !File.Exists(dir + ".meta");
    }

    public static DriveScanResult Scan(string root, Action<long>? progress = null, CancellationToken ct = default, int keep = 200)
    {
        root = root.TrimEnd('\\') + "\\";
        var res = new DriveScanResult { Root = root.TrimEnd('\\') };
        var self = Environment.ProcessPath ?? "";
        var heap = new PriorityQueue<BigFile, long>();
        var empty = new List<string>();
        long seen = 0;
        var opts = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };

        FolderStat Walk(string dir, bool deletable, int depth)
        {
            long size = 0;
            int files = 0;
            var subs = new List<string>();
            List<BigFile>? mine = null;
            try
            {
                var en = new FileSystemEnumerable<(string? Path, long Len, bool Dir, bool Sys, DateTime Mod)>(dir,
                    (ref FileSystemEntry e) => e.IsDirectory
                        ? (e.ToFullPath(), 0, true, false, default)
                        : e.Length >= DuplicateMin
                            ? (e.ToFullPath(), e.Length, false, (e.Attributes & FileAttributes.System) != 0, e.LastWriteTimeUtc.LocalDateTime)
                            : (null, e.Length, false, false, default), opts);
                foreach (var x in en)
                {
                    if (x.Dir) { subs.Add(x.Path!); continue; }
                    size += x.Len;
                    files++;
                    if (Interlocked.Increment(ref seen) % 5000 == 0) { progress?.Invoke(seen); ct.ThrowIfCancellationRequested(); }
                    if (x.Path == null || !deletable || x.Sys || string.Equals(x.Path, self, StringComparison.OrdinalIgnoreCase)) continue;
                    (mine ??= []).Add(new BigFile(x.Path, x.Len, x.Mod));
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            if (mine != null)
            {
                lock (res.Candidates) res.Candidates.AddRange(mine);
                foreach (var f in mine.Where(f => f.Size >= BigFiles.MinSize))
                    lock (heap) { heap.Enqueue(f, f.Size); if (heap.Count > keep) heap.Dequeue(); }
            }
            // Top few levels go in parallel: walking a drive is mostly waiting on the disk, an SSD answers many at once
            var stats = new FolderStat[subs.Count];
            bool Del(int i) => deletable && !BigFiles.SkipFolder(dir, Path.GetFileName(subs[i]), root);
            if (depth < 3 && subs.Count > 1)
                Parallel.For(0, subs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount), CancellationToken = ct },
                    i => stats[i] = Walk(subs[i], Del(i), depth + 1));
            else
                for (int i = 0; i < subs.Count; i++) stats[i] = Walk(subs[i], Del(i), depth + 1);
            foreach (var st in stats) { size += st.Size; files += st.Files; }
            var stat = new FolderStat(size, files);
            string key = dir.TrimEnd('\\');
            lock (res)
            {
                res.Folders[key] = stat;
                res.Kids[key] = subs;
                if (files == 0 && deletable) empty.Add(dir);
            }
            return stat;
        }

        try { Walk(root, true, 0); }
        catch (AggregateException ae) when (ae.Flatten().InnerExceptions.All(x => x is OperationCanceledException)) { throw new OperationCanceledException(ct); }
        progress?.Invoke(seen);
        res.Seen = seen;
        var big = new List<BigFile>(heap.Count);
        while (heap.Count > 0) big.Add(heap.Dequeue());
        big.Reverse();
        res.Big = big;

        // Outermost empty folders only (a folder whose parent is empty too goes with its parent)
        var emptySet = empty.ToHashSet(StringComparer.OrdinalIgnoreCase);
        res.Empty = empty.Where(d => !(Path.GetDirectoryName(d) is { } p && emptySet.Contains(p) && EmptyAllowed(root, p)) && EmptyAllowed(root, d))
            .Select(d => new BigFile(d, 0, SafeTime(d))).OrderBy(d => d.Path, StringComparer.OrdinalIgnoreCase).ToList();
        return res;
    }

    static DateTime SafeTime(string d) { try { return Directory.GetLastWriteTime(d); } catch { return DateTime.MinValue; } }

    /// <summary>Folders right inside this one, biggest first.</summary>
    public static List<(string Path, FolderStat Stat)> Children(DriveScanResult r, string folder)
    {
        folder = folder.TrimEnd('\\');
        if (!r.Kids.TryGetValue(folder, out var kids)) return [];
        return kids.Where(r.Folders.ContainsKey).Select(k => (k, r.Folders[k])).OrderByDescending(x => x.Item2.Size).ToList();
    }

    /// <summary>A folder with nothing in it right now (checked again before it gets removed).</summary>
    public static bool StillEmpty(string dir)
    {
        try { return Directory.Exists(dir) && !Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = 0 }).Any(); }
        catch { return false; }   // can't look inside: leave it alone
    }
}

/// <summary>Same file in more than one place: same size, same first bytes, then same full content (MD5).</summary>
public static class Duplicates
{
    public sealed record Group(long Size, string Hash, List<BigFile> Copies)
    {
        public long Wasted => Size * (Copies.Count - 1);
    }

    // Only your own stuff: media, documents, archives. Program files, libraries and project assets break apps when a copy goes.
    static readonly HashSet<string> MediaKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".flv", ".mpg", ".mpeg", ".3gp",
        ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma", ".opus",
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".heic", ".webp", ".tif", ".tiff", ".raw", ".cr2", ".nef", ".arw", ".dng", ".psd",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".epub", ".rtf",
        ".zip", ".rar", ".7z", ".tar", ".gz", ".iso", ".img",
    };
    static readonly string[] AppSpots = [@"\AppData\", @"\node_modules\", @"\Library\", @"\site-packages\", @"\.venv\", @"\venv\", @"\.nuget\", @"\.gradle\", @"\.cache\", @"\Packages\", @"\.git\"];

    public static bool InAppSpot(string path) => AppSpots.Any(s => path.Contains(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>Should this file be checked for copies? (installers only count in Downloads)</summary>
    public static bool Considered(string path)
    {
        if (InAppSpot(path)) return false;
        string ext = Path.GetExtension(path);
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".msi", StringComparison.OrdinalIgnoreCase))
            return path.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase);
        if (!MediaKinds.Contains(ext)) return false;
        return !File.Exists(path + ".meta");   // a Unity project asset
    }

    public static List<Group> Find(IEnumerable<BigFile> files, Action<string>? progress = null, CancellationToken ct = default, bool all = false)
    {
        var bySize = files.Where(f => all || Considered(f.Path)).GroupBy(f => f.Size).Where(g => g.Count() > 1).ToList();
        var groups = new List<Group>();
        int done = 0;
        foreach (var sameSize in bySize)
        {
            ct.ThrowIfCancellationRequested();
            done++;
            if (done % 50 == 0) progress?.Invoke($"Comparing files... {done:N0} of {bySize.Count:N0} sizes");
            // Quick pass on the first 64 KB, full hash only for the ones that still match
            foreach (var quick in sameSize.GroupBy(f => Hash(f.Path, 64 * 1024)).Where(g => g.Key != null && g.Count() > 1))
            {
                if (sameSize.Key <= 64 * 1024) { groups.Add(new Group(sameSize.Key, quick.Key!, quick.ToList())); continue; }
                foreach (var full in quick.GroupBy(f => Hash(f.Path, long.MaxValue, ct)).Where(g => g.Key != null && g.Count() > 1))
                    groups.Add(new Group(sameSize.Key, full.Key!, full.OrderBy(f => f.Modified).ToList()));
            }
        }
        return groups.OrderByDescending(g => g.Wasted).ToList();
    }

    public static string? Hash(string path, long maxBytes, CancellationToken ct = default)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            var buf = new byte[1 << 20];
            long left = maxBytes;
            int n;
            while (left > 0 && (n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0)
            {
                ct.ThrowIfCancellationRequested();
                md5.AppendData(buf, 0, n);
                left -= n;
            }
            return Convert.ToHexString(md5.GetHashAndReset());
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }   // locked or gone: not offered
    }

    /// <summary>The copies to remove when you hit "Tick extra copies": all but the oldest one in each group.</summary>
    public static IEnumerable<BigFile> Extras(Group g) => g.Copies.Skip(1);
}

/// <summary>One scan per drive, shared by the Storage tabs. Picking another drive or Rescan starts a new one.</summary>
public sealed class StorageState
{
    readonly Dictionary<string, Task<DriveScanResult>> scans = new(StringComparer.OrdinalIgnoreCase);
    CancellationTokenSource? cts;
    Task<DriveScanResult>? running;
    string? runningDrive;
    public string Drive { get; private set; }
    public long Seen { get; private set; }
    public event Action? DriveChanged;
    public event Action<long>? Progress;

    public StorageState()
    {
        var saved = AppSettings.Current.BigFilesDrive;
        var fixedDrives = DriveInfo.GetDrives().Where(d => { try { return d.IsReady && d.DriveType == DriveType.Fixed; } catch { return false; } }).Select(d => d.Name.TrimEnd('\\')).ToList();
        Drive = saved != null && fixedDrives.Contains(saved, StringComparer.OrdinalIgnoreCase) ? saved : Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
    }

    public void Pick(string drive)
    {
        if (string.Equals(drive, Drive, StringComparison.OrdinalIgnoreCase)) return;
        Drive = drive;
        AppSettings.Current.BigFilesDrive = drive;
        AppSettings.Current.Save();
        DriveChanged?.Invoke();
    }

    /// <summary>The scan of the picked drive; fresh = throw away the old one (Rescan, after deleting).</summary>
    public Task<DriveScanResult> Get(bool fresh = false)
    {
        if (!fresh && scans.TryGetValue(Drive, out var t) && !t.IsFaulted && !t.IsCanceled) return t;
        if (running is { IsCompleted: false }) { cts?.Cancel(); scans.Remove(runningDrive!); }   // one scan at a time
        cts = new CancellationTokenSource();
        var token = cts.Token;
        string drive = Drive;
        var task = Task.Run(() => DriveScan.Scan(drive + "\\", n => { Seen = n; Progress?.Invoke(n); }, token), token);
        scans[drive] = task;
        running = task;
        runningDrive = drive;
        return task;
    }
}

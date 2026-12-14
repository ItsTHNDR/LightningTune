using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PcTuneUp;

// ---------------- Big Files ----------------

public sealed record BigFile(string Path, long Size, DateTime Modified)
{
    public string Kind => BigFiles.KindOf(Path);
}

/// <summary>Finds the biggest files on a drive. Leaves out Windows, installed apps, games and repos, since deleting in there breaks things.</summary>
public static class BigFiles
{
    public const long MinSize = 50L << 20;

    // Top of the drive only: Windows and installed apps
    static readonly HashSet<string> RootSkip = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Recovery", "PerfLogs", "Config.Msi",
        "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS", "$GetCurrent",
    };

    // Anywhere: game libraries, Store apps, git repos, the bin itself
    static readonly HashSet<string> AnywhereSkip = new(StringComparer.OrdinalIgnoreCase)
    {
        "steamapps", "Epic Games", "XboxGames", "WindowsApps", "Riot Games", "EA Games", "Ubisoft Game Launcher",
        "GOG Games", "Battle.net", ".git", "$Recycle.Bin", "System Volume Information",
    };

    public static bool SkipFolder(string parent, string name, string root) =>
        AnywhereSkip.Contains(name)
        || (RootSkip.Contains(name) && string.Equals(parent.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    /// <summary>Walks the drive and keeps the biggest files (at least minSize). progress gets the number of files looked at.</summary>
    public static List<BigFile> Scan(string root, Action<long>? progress = null, CancellationToken ct = default, int keep = 200, long minSize = MinSize)
    {
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,   // no junction loops, no pagefile/hiberfil
        };
        long seen = 0;
        var self = Environment.ProcessPath ?? "";
        var heap = new PriorityQueue<BigFile, long>();
        var en = new FileSystemEnumerable<BigFile>(root,
            (ref FileSystemEntry e) => new BigFile(e.ToFullPath(), e.Length, e.LastWriteTimeUtc.LocalDateTime), opts)
        {
            ShouldRecursePredicate = (ref FileSystemEntry e) => !SkipFolder(e.Directory.ToString(), e.FileName.ToString(), root),
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
            {
                if (e.IsDirectory) return false;
                if (++seen % 5000 == 0) { progress?.Invoke(seen); ct.ThrowIfCancellationRequested(); }
                return e.Length >= minSize;
            },
        };
        foreach (var f in en)
        {
            if (string.Equals(f.Path, self, StringComparison.OrdinalIgnoreCase)) continue;
            heap.Enqueue(f, f.Size);
            if (heap.Count > keep) heap.Dequeue();
        }
        progress?.Invoke(seen);
        var list = new List<BigFile>(heap.Count);
        while (heap.Count > 0) list.Add(heap.Dequeue());
        list.Reverse();
        return list;
    }

    /// <summary>Files that share a folder go together (2 or more), the rest stay on their own. Biggest first.</summary>
    public static List<(string? Folder, List<BigFile> Files)> Group(IEnumerable<BigFile> files) =>
        files.GroupBy(f => System.IO.Path.GetDirectoryName(f.Path) ?? "", StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.Count() >= 2
                ? [((string?)g.Key, g.OrderByDescending(f => f.Size).ToList())]
                : g.Select(f => ((string?)null, new List<BigFile> { f })))
            .OrderByDescending(x => x.Item2.Sum(f => f.Size)).ToList();

    public static string KindOf(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".mov" or ".avi" or ".wmv" or ".webm" or ".m4v" or ".ts" or ".flv" => "Video",
        ".exe" or ".msi" or ".msix" or ".msixbundle" or ".appx" => "Program or installer",
        ".iso" or ".img" or ".vhd" or ".vhdx" or ".vmdk" or ".qcow2" => "Disk image",
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".xz" or ".bz2" => "Archive",
        ".wav" or ".flac" or ".mp3" or ".aac" or ".m4a" or ".ogg" => "Audio",
        ".psd" or ".tif" or ".tiff" or ".raw" or ".cr2" or ".nef" or ".exr" => "Image",
        ".blend" or ".blend1" or ".fbx" or ".obj" or ".aep" or ".prproj" or ".unitypackage" => "Project file",
        ".bak" or ".old" => "Backup",
        ".log" or ".etl" or ".dmp" => "Log or dump",
        var x when x.Length is < 2 or > 6 || x.Skip(1).All(char.IsDigit) => "File",
        var x => x.TrimStart('.').ToUpperInvariant() + " file",
    };
}

public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    const uint FO_DELETE = 3;
    const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_WANTNUKEWARNING = 0x4000;

    /// <summary>Sends a file to the Recycle Bin. If it's too big for the bin, Windows asks before deleting it for good.</summary>
    public static bool Send(string path, IntPtr owner = default)
    {
        if (!File.Exists(path)) return false;
        var op = new SHFILEOPSTRUCT
        {
            hwnd = owner, wFunc = FO_DELETE, pFrom = path + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_WANTNUKEWARNING,
        };
        int r = SHFileOperation(ref op);
        return r == 0 && !op.fAnyOperationsAborted && !File.Exists(path);
    }
}

// ---------------- Uninstaller ----------------

public sealed record InstalledApp(string Name, string Publisher, string Version, long Size, DateTime? Installed,
    string UninstallCommand, RegistryHive Hive, RegistryView View, string KeyName)
{
    public bool AllUsers => Hive == RegistryHive.LocalMachine;
}

/// <summary>Desktop apps from the Uninstall keys in the registry (the same list Windows Settings shows).</summary>
public static class InstalledApps
{
    const string Sub = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<InstalledApp> List()
    {
        var all = new List<InstalledApp>();
        foreach (var (hive, view) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32),
                     (RegistryHive.CurrentUser, RegistryView.Registry64),
                 })
        {
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, view);
                using var root = bk.OpenSubKey(Sub);
                if (root == null) continue;
                foreach (var name in root.GetSubKeyNames())
                {
                    try
                    {
                        using var k = root.OpenSubKey(name);
                        if (k != null && From(v => k.GetValue(v), hive, view, name) is { } app) all.Add(app);
                    }
                    catch { }
                }
            }
            catch { }
        }
        return all.GroupBy(a => (a.Name.ToLowerInvariant(), a.Version)).Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>One registry entry to an app, or null for hidden parts, Windows updates and entries with no uninstaller.</summary>
    public static InstalledApp? From(Func<string, object?> get, RegistryHive hive, RegistryView view, string keyName)
    {
        string S(string n) => get(n)?.ToString()?.Trim() ?? "";
        var name = S("DisplayName");
        var cmd = S("UninstallString");
        if (name.Length == 0 || cmd.Length == 0) return null;
        if (get("SystemComponent") is int sc && sc == 1) return null;
        if (S("ParentKeyName").Length > 0) return null;
        if (S("ReleaseType") is "Update" or "Hotfix" or "Security Update" or "Update Rollup") return null;
        if (Regex.IsMatch(name, @"\(KB\d+\)")) return null;
        long size = get("EstimatedSize") is int kb && kb > 0 ? kb * 1024L : 0;
        DateTime? date = DateTime.TryParseExact(S("InstallDate"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        return new InstalledApp(name, S("Publisher"), S("DisplayVersion"), size, date, cmd, hive, view, keyName);
    }

    /// <summary>Splits an UninstallString into program and arguments. MSI "/I" (repair) becomes "/X" (remove).</summary>
    public static (string File, string Args) SplitCommand(string cmd)
    {
        cmd = cmd.Trim();
        string file, args;
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            if (end < 0) return (cmd.Trim('"'), "");
            file = cmd[1..end];
            args = cmd[(end + 1)..].Trim();
        }
        else
        {
            int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe >= 0) { file = cmd[..(exe + 4)]; args = cmd[(exe + 4)..].Trim(); }
            else
            {
                int sp = cmd.IndexOf(' ');
                file = sp < 0 ? cmd : cmd[..sp];
                args = sp < 0 ? "" : cmd[(sp + 1)..].Trim();
            }
        }
        if (Path.GetFileNameWithoutExtension(file).Equals("msiexec", StringComparison.OrdinalIgnoreCase))
            args = Regex.Replace(args, @"(^|\s)/I\s*\{", "$1/X{", RegexOptions.IgnoreCase);
        return (file, args);
    }

    public static bool StillInstalled(InstalledApp app)
    {
        try
        {
            using var bk = RegistryKey.OpenBaseKey(app.Hive, app.View);
            using var k = bk.OpenSubKey(Sub + "\\" + app.KeyName);
            return k != null;
        }
        catch { return true; }
    }

    /// <summary>Opens the app's own uninstaller and waits for it. Returns null when it's gone, otherwise why not.</summary>
    public static async Task<string?> UninstallAsync(InstalledApp app)
    {
        var (file, args) = SplitCommand(app.UninstallCommand);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
            if (p != null) await p.WaitForExitAsync();
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "cancelled"; }
        catch (Exception e) { return "couldn't start its uninstaller (" + e.Message + ")"; }
        // Some uninstallers hand off to a copy of themselves and exit right away, so give them a minute
        for (int i = 0; i < 30 && StillInstalled(app); i++) await Task.Delay(2000);
        return StillInstalled(app) ? "still installed, maybe the uninstaller was closed" : null;
    }
}

// ---------------- Gaming mode ----------------

public sealed record RunningApp(string Path, string Name, long Ram, int Count);

/// <summary>Closes the apps you pick while you play, and opens them again after.</summary>
/// <summary>An app Gaming Mode put to sleep. StartTicks makes sure a reused process id is never woken by mistake.</summary>
public sealed record SleptApp(int Pid, string Path, long StartTicks);

public static class GamingMode
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);

    static string? ImagePath(int pid)
    {
        var h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int n = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString(0, n) : null;
        }
        finally { CloseHandle(h); }
    }

    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>Self-test only: lets a second copy of this exe count as a normal app.</summary>
    internal static string? SelfOverride;

    /// <summary>Normal apps only: not part of Windows, not Store apps (they can't be reopened from a path), not this app.</summary>
    public static bool Listable(string path, string? self = null) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith(WinDir + "\\", StringComparison.OrdinalIgnoreCase)
        && !path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(path, self ?? SelfOverride ?? Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Processes of yours (this sign-in) that pass Listable. Caller disposes them.</summary>
    static IEnumerable<(Process P, string Path)> Mine()
    {
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcesses())
        {
            string? path = null;
            try { if (p.SessionId == session && p.Id != Environment.ProcessId) path = ImagePath(p.Id); } catch { }
            if (path == null || !Listable(path)) { p.Dispose(); continue; }
            yield return (p, path);
        }
    }

    public static List<RunningApp> Running()
    {
        var groups = new Dictionary<string, (long Ram, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, path) in Mine())
            using (p)
            {
                long ram = 0;
                try { ram = p.WorkingSet64; } catch { }
                groups[path] = groups.TryGetValue(path, out var g) ? (g.Ram + ram, g.Count + 1) : (ram, 1);
            }
        return groups.Select(kv => new RunningApp(kv.Key, NameOf(kv.Key), kv.Value.Ram, kv.Value.Count)).ToList();
    }

    public static string NameOf(string path)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            var n = !string.IsNullOrWhiteSpace(v.FileDescription) ? v.FileDescription : v.ProductName;
            if (!string.IsNullOrWhiteSpace(n)) return n.Trim();
        }
        catch { }
        return Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>
    /// Closes every copy of the picked apps. Windows get a normal close first so apps can ask to save;
    /// copies with no visible window (tray, background) are ended. A window still up after that is left alone.
    /// </summary>
    public static (List<string> Closed, List<string> StillOpen) Close(IReadOnlyCollection<string> paths, int waitMs = 4000, int? onlyPid = null)
    {
        var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        var hit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, path) in Mine())
            using (p)
            {
                if (!set.Contains(path) || (onlyPid != null && p.Id != onlyPid)) continue;
                hit.Add(path);
                try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
            }
        if (hit.Count == 0) return ([], []);
        Thread.Sleep(waitMs);
        var still = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, path) in Mine())
            using (p)
            {
                if (!set.Contains(path) || (onlyPid != null && p.Id != onlyPid)) continue;
                bool window = false;
                try { window = p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle); } catch { }
                if (window) { still.Add(path); continue; }
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
        return (hit.Where(h => !still.Contains(h)).ToList(), still.Select(NameOf).ToList());
    }

    [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr h);
    [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr h);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
    const uint SuspendResume = 0x0800, SetQuota = 0x0100, QueryLimited = 0x1000;

    /// <summary>
    /// Puts every copy of the picked apps to sleep: frozen (no CPU, no network) and their memory pushed out to the
    /// page file so the game gets it. Nothing is closed, Wake brings them back right where they were.
    /// Apps running as admin can't be touched without admin, they come back in Failed.
    /// </summary>
    public static (List<SleptApp> Slept, List<string> Failed) Sleep(IReadOnlyCollection<string> paths, int? onlyPid = null)
    {
        var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        var slept = new List<SleptApp>();
        var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, path) in Mine())
            using (p)
            {
                if (!set.Contains(path) || (onlyPid != null && p.Id != onlyPid)) continue;
                var h = OpenProcess(SuspendResume | SetQuota | QueryLimited, false, p.Id);
                if (h == IntPtr.Zero) { failed.Add(NameOf(path)); continue; }
                try
                {
                    long start = 0;
                    try { start = p.StartTime.Ticks; } catch { }
                    if (NtSuspendProcess(h) == 0) { slept.Add(new SleptApp(p.Id, path, start)); EmptyWorkingSet(h); }
                    else failed.Add(NameOf(path));
                }
                finally { CloseHandle(h); }
            }
        return (slept, failed.ToList());
    }

    /// <summary>Wakes apps Sleep froze. Skips ones that are gone (checks the start time so a reused id is never touched). Returns how many apps woke.</summary>
    public static int Wake(IEnumerable<SleptApp> list)
    {
        var woke = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in list)
        {
            try
            {
                using var p = Process.GetProcessById(s.Pid);
                if (s.StartTicks != 0 && p.StartTime.Ticks != s.StartTicks) continue;
                if (!string.Equals(ImagePath(s.Pid), s.Path, StringComparison.OrdinalIgnoreCase)) continue;
                var h = OpenProcess(SuspendResume, false, s.Pid);
                if (h == IntPtr.Zero) continue;
                try { if (NtResumeProcess(h) == 0) woke.Add(s.Path); }
                finally { CloseHandle(h); }
            }
            catch { }
        }
        return woke.Count;
    }

    /// <summary>True if every thread of the process is frozen (self-test).</summary>
    public static bool IsAsleep(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            var t = p.Threads.Cast<ProcessThread>().ToList();
            return t.Count > 0 && t.All(x => x.ThreadState == System.Diagnostics.ThreadState.Wait && x.WaitReason == ThreadWaitReason.Suspended);
        }
        catch { return false; }
    }

    /// <summary>Opens the apps again (skips ones already running or gone). Returns how many were started.</summary>
    public static int Relaunch(IEnumerable<string> paths)
    {
        var running = new HashSet<string>(Running().Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (running.Contains(path) || !File.Exists(path)) continue;
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! })?.Dispose();
                n++;
            }
            catch { }
        }
        return n;
    }
}

// ---------------- Health score ----------------

/// <summary>One line on the Home tab. Level: 0 good, 1 worth fixing, 2 urgent.</summary>
public sealed record HealthCheck(string Name, string Detail, int Penalty, int Level, bool Ready);

public static class HealthScore
{
    public static int Score(IEnumerable<HealthCheck> checks) => Math.Clamp(100 - checks.Where(c => c.Ready).Sum(c => c.Penalty), 0, 100);
    public static string Label(int s) => s >= 90 ? "Great" : s >= 75 ? "Good" : s >= 50 ? "Needs a tune-up" : "Needs work";
    public static int JunkPenalty(long bytes) => bytes > 5L << 30 ? 15 : bytes > 1L << 30 ? 8 : bytes > 200L << 20 ? 3 : 0;
    public static int StartupPenalty(int on) => on > 12 ? 10 : on > 8 ? 6 : on > 5 ? 3 : 0;
    public static int AppUpdatesPenalty(int n) => Math.Min(15, n * 2);
    public static int DriverPenalty(int n) => Math.Min(10, n * 4);
    public static int ShortcutPenalty(int n) => Math.Min(5, n);
    public static HealthCheck Level(string name, string detail, int penalty, bool ready, int urgentAt = int.MaxValue) =>
        new(name, detail, penalty, penalty == 0 ? 0 : penalty >= urgentAt ? 2 : 1, ready);
}

// ---------------- What's new ----------------

public static class WhatsNew
{
    /// <summary>Show after an update, or when a newer version runs than the one seen last time.</summary>
    public static bool ShouldShow(string? lastSeen, Version current, bool justUpdated) =>
        justUpdated || (lastSeen != null && Version.TryParse(lastSeen, out var v) && v < current);

    /// <summary>Release notes markdown to plain lines; bullets flagged. Drops the "Download ... and run it" line.</summary>
    public static List<(bool Bullet, string Text)> Lines(string body)
    {
        var list = new List<(bool, string)>();
        foreach (var raw in body.Replace("\r", "").Split('\n'))
        {
            var line = Regex.Replace(raw.Trim(), @"\[([^\]]+)\]\([^)]+\)", "$1").Replace("**", "").Replace("__", "").Replace("`", "");
            if (line.Length == 0 || line.StartsWith("Download ", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith("- ") || line.StartsWith("* ")) list.Add((true, line[2..].Trim()));
            else list.Add((false, line.TrimStart('#').Trim()));
        }
        return list;
    }
}

// ---------------- Search ----------------

/// <summary>Forgiving name search: word starts, letters stuck together, small typos, initials ("ae" finds After Effects).</summary>
public static class Fuzzy
{
    static string[] Words(string s) =>
        new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>0 = no match, higher = better.</summary>
    public static int Score(string query, string text)
    {
        var qw = Words(query);
        if (qw.Length == 0) return 1;
        var tw = Words(text);
        if (tw.Length == 0) return 0;
        string qs = string.Join(' ', qw), ts = string.Join(' ', tw), q = string.Concat(qw), t = string.Concat(tw);
        if (ts.StartsWith(qs)) return 100;
        if (ts.Contains(qs)) return 90;
        if (t.Contains(q)) return 80;   // "visualstudio", "obsstudio"

        int total = 0;
        foreach (var w in qw)
        {
            int best = 0;
            foreach (var x in tw)
            {
                if (x.StartsWith(w)) best = Math.Max(best, 70);
                else if (w.Length >= 2 && x.Contains(w)) best = Math.Max(best, 55);
                else if (w.Length >= 4 && Typos(w, x) <= (w.Length >= 7 ? 2 : 1)) best = Math.Max(best, 45);
            }
            if (best == 0) { total = 0; break; }
            total += best;
        }
        if (total > 0) return total / qw.Length;

        if (q.Length >= 2 && string.Concat(tw.Select(x => x[0])).Contains(q)) return 50;   // initials: "ae" -> Adobe After Effects
        if (q.Length >= 4 && InOrder(q, t)) return 30;   // "vscode" -> visual studio code
        return 0;
    }

    /// <summary>Typos between a word and a name word (or the start of it, so half-typed words count).</summary>
    public static int Typos(string a, string b) => Math.Min(Edits(a, b), b.Length > a.Length ? Edits(a, b[..a.Length]) : int.MaxValue);

    /// <summary>Edit distance where swapping two letters counts as one.</summary>
    static int Edits(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    /// <summary>All letters of q show up in t in order, not spread too far apart.</summary>
    static bool InOrder(string q, string t)
    {
        for (int start = t.IndexOf(q[0]); start >= 0; start = t.IndexOf(q[0], start + 1))
        {
            int j = start, k = 0;
            for (; j < t.Length && k < q.Length; j++) if (t[j] == q[k]) k++;
            if (k == q.Length && j - start <= q.Length * 3) return true;
        }
        return false;
    }
}

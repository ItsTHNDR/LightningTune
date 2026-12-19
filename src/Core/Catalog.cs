using System.Text.RegularExpressions;

namespace PcTuneUp;

/// <summary>
/// Builds the junk list for THIS PC: a catalog of known cache spots, kept only if the app or folder exists here,
/// plus caches read from app settings (After Effects) and folders the user added. Rebuilt on every scan.
/// </summary>
public static class Catalog
{
    public static List<JunkItem> Discover(AppSettings s)
    {
        const JunkCategory Win = JunkCategory.Windows;
        var list = new List<JunkItem>
        {
            new TempItem { Name = "Temp files", Note = "Skips anything in use or touched recently, keeps autosaves", Category = Win },
        };
        list.AddRange(Known().Where(Exists));
        list.AddRange(AfterEffects());
        list.AddRange(CustomFolders(s));
        list.AddRange(PrivacyItems.All());
        list.Add(new OldFilesItem
        {
            Name = "Program log files", Note = "Old logs apps leave behind, keeps the last 3 days",
            FindFolders = () => FindAppFolders(["logs", "log"], 4), Match = OldFilesItem.LogLike,
        });
        list.Add(new OldFilesItem
        {
            Name = "Program temp files", Note = "Apps' own temp folders, skips anything from the last 2 days",
            Folders = [@"%LOCALAPPDATA%\Packages\*\AC\Temp", @"%LOCALAPPDATA%\Packages\*\TempState"],
            FindFolders = () => FindAppFolders(["temp", "tmp"], 3), MinAge = TimeSpan.FromDays(2),
            SkipFolders = TempItem.KeepFolders, KeepExtensions = TempItem.KeepExtensions,
        });
        list.Add(new TempItem
        {
            Name = "Windows temp files", Note = "System temp folder, same safety rules",
            Root = Environment.ExpandEnvironmentVariables(@"%SystemRoot%\Temp"), RequiresAdmin = true, Category = Win,
        });
        list.AddRange(new JunkItem[]
        {
            new FolderItem
            {
                Name = "Windows Update downloads", Note = "Leftover update files", RequiresAdmin = true, Category = Win,
                Folders = [@"%SystemRoot%\SoftwareDistribution\Download"],
            },
            new DeliveryOptimizationItem
            {
                Name = "Delivery Optimization cache", Note = "Update files Windows shares with other PCs, safe to clear", RequiresAdmin = true, Category = Win,
            },
            new FolderItem
            {
                Name = "Windows cache files", Note = "Web cache Windows and apps keep, rebuilds itself", Category = Win,
                Folders = [@"%LOCALAPPDATA%\Microsoft\Windows\INetCache"],
            },
            new OldFilesItem
            {
                Name = "Windows log files", Note = "Setup, update and repair logs older than a week", RequiresAdmin = true, Category = Win,
                Folders = [@"%SystemRoot%\Logs", @"%SystemRoot%\Panther", @"%SystemRoot%\debug", @"%SystemRoot%\System32\LogFiles\Srt"],
                Extensions = [".log", ".etl", ".cab", ".txt", ".old"], SkipFolders = ["MeasuredBoot"], MinAge = TimeSpan.FromDays(7),
            },
            new FolderItem
            {
                Name = "System error reports", Note = "System crash reports and minidumps", RequiresAdmin = true, Category = Win,
                Folders = [@"%ProgramData%\Microsoft\Windows\WER\ReportArchive", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue",
                           @"%ProgramData%\Microsoft\Windows\WER\Temp", @"%SystemRoot%\Minidump"],
            },
            new FolderItem
            {
                Name = "Windows setup files", Note = "Leftovers from Windows upgrades. You can't undo the last upgrade after", RequiresAdmin = true,
                DefaultOn = false, Category = Win,
                Folders = [@"%SystemDrive%\$WINDOWS.~BT", @"%SystemDrive%\$WINDOWS.~WS", @"%SystemDrive%\$GetCurrent", @"%SystemDrive%\ESD\Download", @"%SystemDrive%\ESD\Windows"],
            },
            new FolderItem
            {
                Name = "GPU driver installer leftovers", Note = "Unpacked driver installers, your driver stays", RequiresAdmin = true,
                Category = JunkCategory.Driver, Folders = [@"%SystemDrive%\NVIDIA", @"%SystemDrive%\AMD", @"%ProgramData%\NVIDIA Corporation\Downloader"],
            },
        }.Where(Exists));
        list.Add(new RestorePointsItem
        {
            Name = "Old restore points", Note = "Keeps your newest one. Size is all of them together", RequiresAdmin = true, DefaultOn = false, Category = Win,
        });
        list.Add(new RecycleBinItem { Name = "Recycle Bin", Note = "Permanent, no undo. Off by default", DefaultOn = false, Category = Win });
        return list;
    }

    /// <summary>True if at least one of the item's folders exists on this PC.</summary>
    public static bool Exists(JunkItem item) => item switch
    {
        FolderItem f => f.Folders.Any(p => PathGlob.Expand(p).Count > 0),
        TempItem t => Directory.Exists(t.Root),
        OldFilesItem o => o.FindFolders != null || o.Folders.Any(p => PathGlob.Expand(p).Count > 0),
        DeliveryOptimizationItem => Directory.Exists(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\ServiceProfiles\NetworkService")),   // its folder needs admin to see
        _ => true,
    };

    static IEnumerable<string> AppDataRoots =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow"),
    ];

    /// <summary>App folders with one of these names (logs, temp...) a few levels inside AppData. Skips the main temp folder and Store apps.</summary>
    public static List<string> FindAppFolders(string[] names, int depth, IEnumerable<string>? roots = null)
    {
        var found = new List<string>();
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.GetTempPath().TrimEnd('\\'),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
        };
        void Walk(DirectoryInfo dir, int level)
        {
            foreach (var c in FileOps.Children(dir))
            {
                if (c is not DirectoryInfo d || FileOps.IsLink(d) || skip.Contains(d.FullName)) continue;
                if (names.Contains(d.Name, StringComparer.OrdinalIgnoreCase)) found.Add(d.FullName);
                else if (level < depth) Walk(d, level + 1);
            }
        }
        foreach (var r in roots ?? AppDataRoots) if (Directory.Exists(r)) Walk(new DirectoryInfo(r), 1);
        return found;
    }

    static FolderItem Chromium(string name, string userData, string process) => new()
    {
        Name = name, Note = "Keeps logins and history", BlockedBy = [process], Category = JunkCategory.Browser,
        Folders = [$@"{userData}\*\Cache", $@"{userData}\*\Code Cache", $@"{userData}\*\GPUCache"],
    };

    static FolderItem Electron(string name, string root, string process, params string[] extra) => new()
    {
        Name = name, Note = "Keeps your login", BlockedBy = [process],
        Folders = [$@"{root}\Cache", $@"{root}\Code Cache", $@"{root}\GPUCache", .. extra.Select(e => $@"{root}\{e}")],
    };

    static IEnumerable<JunkItem> Known() =>
    [
        // Graphics drivers
        new FolderItem { Name = "NVIDIA shader cache", Category = JunkCategory.Driver, Note = "Rebuilds itself, first game launch may stutter",
            Folders = [@"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache", @"%LOCALAPPDATA%\NVIDIA Corporation\NV_Cache"] },
        new FolderItem { Name = "AMD shader cache", Category = JunkCategory.Driver, Note = "Rebuilds itself, first game launch may stutter",
            Folders = [@"%LOCALAPPDATA%\AMD\DxCache", @"%LOCALAPPDATA%\AMD\DxcCache", @"%LOCALAPPDATA%\AMD\GLCache", @"%LOCALAPPDATA%\AMD\VkCache"] },
        new FolderItem { Name = "Intel shader cache", Category = JunkCategory.Driver, Note = "Rebuilds itself",
            Folders = [@"%LOCALAPPDATA%\Intel\ShaderCache"] },
        new FolderItem { Name = "DirectX shader cache", Category = JunkCategory.Driver, Note = "Rebuilds itself", Folders = [@"%LOCALAPPDATA%\D3DSCache"] },

        // Browsers
        Chromium("Chrome cache", @"%LOCALAPPDATA%\Google\Chrome\User Data", "chrome"),
        Chromium("Edge cache", @"%LOCALAPPDATA%\Microsoft\Edge\User Data", "msedge"),
        Chromium("Brave cache", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", "brave"),
        Chromium("Vivaldi cache", @"%LOCALAPPDATA%\Vivaldi\User Data", "vivaldi"),
        new FolderItem { Name = "Opera cache", Category = JunkCategory.Browser, Note = "Keeps logins and history", BlockedBy = ["opera"],
            Folders = [@"%LOCALAPPDATA%\Opera Software\Opera Stable\Cache", @"%LOCALAPPDATA%\Opera Software\Opera Stable\Default\Cache",
                       @"%LOCALAPPDATA%\Opera Software\Opera GX Stable\Cache", @"%LOCALAPPDATA%\Opera Software\Opera GX Stable\Default\Cache"] },
        new FolderItem { Name = "Firefox cache", Category = JunkCategory.Browser, Note = "Keeps logins and history", BlockedBy = ["firefox"],
            Folders = [@"%LOCALAPPDATA%\Mozilla\Firefox\Profiles\*\cache2"] },

        // Apps and launchers
        Electron("Discord cache", @"%APPDATA%\discord", "Discord"),
        Electron("Slack cache", @"%APPDATA%\Slack", "slack"),
        Electron("Teams cache", @"%APPDATA%\Microsoft\Teams", "Teams"),
        Electron("VS Code cache", @"%APPDATA%\Code", "Code", "CachedData", "CachedExtensionVSIXs"),
        new FolderItem { Name = "Spotify cache", Note = "Streaming cache, rebuilds as you listen", BlockedBy = ["Spotify"],
            Folders = [@"%LOCALAPPDATA%\Spotify\Data"] },
        new FolderItem { Name = "Steam web cache", Note = "Store and overlay browser cache", BlockedBy = ["steam", "steamwebhelper"],
            Folders = [@"%LOCALAPPDATA%\Steam\htmlcache"] },
        new FolderItem { Name = "Epic Games Launcher cache", Note = "Launcher web cache", BlockedBy = ["EpicGamesLauncher"],
            Folders = [@"%LOCALAPPDATA%\EpicGamesLauncher\Saved\webcache*"] },
        new FolderItem { Name = "Battle.net cache", Note = "Launcher cache", BlockedBy = ["Battle.net"],
            Folders = [@"%LOCALAPPDATA%\Battle.net\Cache", @"%LOCALAPPDATA%\Battle.net\BrowserCache"] },
        new FolderItem { Name = "Adobe media cache", Note = "Premiere / After Effects preview cache, rebuilds",
            BlockedBy = ["AfterFX", "Adobe Premiere Pro", "Adobe Media Encoder"],
            Folders = [@"%APPDATA%\Adobe\Common\Media Cache Files", @"%APPDATA%\Adobe\Common\Media Cache"] },

        // Dev tools (off by default: they re-download)
        new FolderItem { Name = "Unity package cache", Note = "Re-downloads when you open a project", BlockedBy = ["Unity", "Unity Hub"],
            Folders = [@"%LOCALAPPDATA%\Unity\cache", @"%LOCALAPPDATA%\Unity\Caches"] },
        new FolderItem { Name = "Unreal derived data cache", Note = "Rebuilds on next project open, can take a while", BlockedBy = ["UnrealEditor"],
            DefaultOn = false, Folders = [@"%LOCALAPPDATA%\UnrealEngine\Common\DerivedDataCache"] },
        new FolderItem { Name = "npm cache", Note = "Re-downloads packages when needed", DefaultOn = false,
            Folders = [@"%LOCALAPPDATA%\npm-cache\_cacache"] },
        new FolderItem { Name = "pip cache", Note = "Re-downloads packages when needed", DefaultOn = false,
            Folders = [@"%LOCALAPPDATA%\pip\cache"] },
        new FolderItem { Name = "Yarn cache", Note = "Re-downloads packages when needed", DefaultOn = false,
            Folders = [@"%LOCALAPPDATA%\Yarn\Cache"] },
        new FolderItem { Name = "NuGet download cache", Note = "Re-downloads packages when needed", DefaultOn = false,
            Folders = [@"%LOCALAPPDATA%\NuGet\v3-cache", @"%LOCALAPPDATA%\NuGet\plugins-cache"] },

        // Windows (user side)
        new FolderItem { Name = "Crash dumps & error reports", Category = JunkCategory.Windows, Note = "Your apps' old crash logs",
            Folders = [@"%LOCALAPPDATA%\CrashDumps", @"%LOCALAPPDATA%\Microsoft\Windows\WER"] },
        new FolderItem { Name = "Thumbnail cache", Category = JunkCategory.Windows, Note = "Explorer locks some, those get skipped",
            Folders = [@"%LOCALAPPDATA%\Microsoft\Windows\Explorer"], Filter = "thumbcache_*.db" },
    ];

    /// <summary>After Effects keeps its disk cache wherever you set it; the folder is in its prefs file.</summary>
    static IEnumerable<JunkItem> AfterEffects()
    {
        var root = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Adobe\After Effects");
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(root))
            foreach (var prefs in Directory.GetFiles(root, "*Prefs.txt", SearchOption.AllDirectories))
            {
                try { foreach (var f in AeCacheFolders(File.ReadAllText(prefs))) folders.Add(f.TrimEnd('\\')); }
                catch { }
            }
        var patterns = folders.Select(f => f + @"\Adobe\After Effects\*").Where(p => PathGlob.Expand(p).Count > 0).ToArray();
        if (patterns.Length == 0) yield break;
        yield return new FolderItem
        {
            Name = "After Effects disk cache", Note = string.Join(", ", folders) + ", rebuilds while you work",
            BlockedBy = ["AfterFX"], Folders = patterns,
        };
    }

    /// <summary>Reads "Folder N" values from the ["Disk Cache Controls"] section of an AE prefs file.</summary>
    public static List<string> AeCacheFolders(string prefsText)
    {
        var result = new List<string>();
        bool inSection = false;
        foreach (var raw in prefsText.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("[\"")) { inSection = line.StartsWith("[\"Disk Cache Controls\"]"); continue; }
            if (!inSection) continue;
            var m = Regex.Match(line, "^\"Folder \\d+\"\\s*=\\s*\"(.+)\"$");
            if (m.Success) result.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        return result;
    }

    static IEnumerable<JunkItem> CustomFolders(AppSettings s) =>
        s.CustomFolders.Where(Directory.Exists).Select(p => new FolderItem
        {
            Name = Path.GetFileName(p.TrimEnd('\\')) is { Length: > 0 } n ? n : p,
            Note = "Your folder: " + p, Key = "custom:" + p, Folders = [p],
        });
}

/// <summary>Stops you from adding a folder whose contents should never be wiped.</summary>
public static class FolderGuard
{
    public static string? WhyNot(string path)
    {
        string full;
        try { full = Path.GetFullPath(path).TrimEnd('\\'); }
        catch { return "That path doesn't look right"; }
        if (Path.GetPathRoot(full)?.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase) == true)
            return "Can't use a whole drive";

        static string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f).TrimEnd('\\');
        var noTouch = new[]
        {
            F(Environment.SpecialFolder.Windows), F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86),
        }.Where(p => p.Length > 0);
        foreach (var p in noTouch)
            if (full.Equals(p, StringComparison.OrdinalIgnoreCase) || full.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))
                return "Windows and program folders are off limits";

        // These folders (and anything above them) hold your stuff
        var personal = new[]
        {
            F(Environment.SpecialFolder.UserProfile), F(Environment.SpecialFolder.ApplicationData), F(Environment.SpecialFolder.LocalApplicationData),
            F(Environment.SpecialFolder.CommonApplicationData), F(Environment.SpecialFolder.DesktopDirectory), F(Environment.SpecialFolder.MyDocuments),
            F(Environment.SpecialFolder.MyPictures), F(Environment.SpecialFolder.MyMusic), F(Environment.SpecialFolder.MyVideos),
            Path.Combine(F(Environment.SpecialFolder.UserProfile), "Downloads"), Path.GetDirectoryName(F(Environment.SpecialFolder.UserProfile)) ?? "",
            Environment.GetEnvironmentVariable("OneDrive")?.TrimEnd('\\') ?? "",
        }.Where(p => p.Length > 0);
        foreach (var p in personal)
            if (p.Equals(full, StringComparison.OrdinalIgnoreCase) || p.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                return "That folder holds your personal stuff, pick a folder inside it instead";
        return null;
    }
}

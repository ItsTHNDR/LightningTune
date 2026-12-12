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
        var list = new List<JunkItem>
        {
            new TempItem { Name = "Temp files", Note = "Skips anything in use or touched recently, keeps autosaves" },
        };
        list.AddRange(Known().Where(Exists));
        list.AddRange(AfterEffects());
        list.AddRange(CustomFolders(s));
        list.Add(new TempItem
        {
            Name = "Windows temp files", Note = "System temp folder, same safety rules",
            Root = Environment.ExpandEnvironmentVariables(@"%SystemRoot%\Temp"), RequiresAdmin = true,
        });
        list.AddRange(new JunkItem[]
        {
            new FolderItem
            {
                Name = "Windows Update downloads", Note = "Leftover update files", RequiresAdmin = true,
                Folders = [@"%SystemRoot%\SoftwareDistribution\Download"],
            },
            new FolderItem
            {
                Name = "System error reports", Note = "System crash reports and minidumps", RequiresAdmin = true,
                Folders = [@"%ProgramData%\Microsoft\Windows\WER\ReportArchive", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue",
                           @"%ProgramData%\Microsoft\Windows\WER\Temp", @"%SystemRoot%\Minidump"],
            },
        }.Where(Exists));
        list.Add(new RecycleBinItem { Name = "Recycle Bin", Note = "Permanent, no undo. Off by default", DefaultOn = false });
        return list;
    }

    /// <summary>True if at least one of the item's folders exists on this PC.</summary>
    public static bool Exists(JunkItem item) => item switch
    {
        FolderItem f => f.Folders.Any(p => PathGlob.Expand(p).Count > 0),
        TempItem t => Directory.Exists(t.Root),
        _ => true,
    };

    static FolderItem Chromium(string name, string userData, string process) => new()
    {
        Name = name, Note = "Keeps logins and history", BlockedBy = [process],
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
        new FolderItem { Name = "NVIDIA shader cache", Note = "Rebuilds itself, first game launch may stutter",
            Folders = [@"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache", @"%LOCALAPPDATA%\NVIDIA Corporation\NV_Cache"] },
        new FolderItem { Name = "AMD shader cache", Note = "Rebuilds itself, first game launch may stutter",
            Folders = [@"%LOCALAPPDATA%\AMD\DxCache", @"%LOCALAPPDATA%\AMD\DxcCache", @"%LOCALAPPDATA%\AMD\GLCache", @"%LOCALAPPDATA%\AMD\VkCache"] },
        new FolderItem { Name = "Intel shader cache", Note = "Rebuilds itself",
            Folders = [@"%LOCALAPPDATA%\Intel\ShaderCache"] },
        new FolderItem { Name = "DirectX shader cache", Note = "Rebuilds itself", Folders = [@"%LOCALAPPDATA%\D3DSCache"] },

        // Browsers
        Chromium("Chrome cache", @"%LOCALAPPDATA%\Google\Chrome\User Data", "chrome"),
        Chromium("Edge cache", @"%LOCALAPPDATA%\Microsoft\Edge\User Data", "msedge"),
        Chromium("Brave cache", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", "brave"),
        Chromium("Vivaldi cache", @"%LOCALAPPDATA%\Vivaldi\User Data", "vivaldi"),
        new FolderItem { Name = "Opera cache", Note = "Keeps logins and history", BlockedBy = ["opera"],
            Folders = [@"%LOCALAPPDATA%\Opera Software\Opera Stable\Cache", @"%LOCALAPPDATA%\Opera Software\Opera Stable\Default\Cache",
                       @"%LOCALAPPDATA%\Opera Software\Opera GX Stable\Cache", @"%LOCALAPPDATA%\Opera Software\Opera GX Stable\Default\Cache"] },
        new FolderItem { Name = "Firefox cache", Note = "Keeps logins and history", BlockedBy = ["firefox"],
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
        new FolderItem { Name = "Crash dumps & error reports", Note = "Your apps' old crash logs",
            Folders = [@"%LOCALAPPDATA%\CrashDumps", @"%LOCALAPPDATA%\Microsoft\Windows\WER"] },
        new FolderItem { Name = "Thumbnail cache", Note = "Explorer locks some, those get skipped",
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

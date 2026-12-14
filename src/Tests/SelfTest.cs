using System.Diagnostics;
using System.Text;

namespace PcTuneUp;

/// <summary>Checks the delete rules against a throwaway sandbox folder. Never touches real junk spots.</summary>
static class SelfTest
{
    static string P(params string[] parts) => Path.Combine(parts);

    static void Make(string dir, string name, DateTime time)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, new byte[1000]);
        File.SetLastWriteTime(path, time);
    }

    static void AgeDirs(string root, DateTime time, string except)
    {
        foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
            if (!d.EndsWith(except)) Directory.SetLastWriteTime(d, time);
    }

    public static (bool ok, string text) Run()
    {
        var sb = new StringBuilder();
        bool ok = true;
        void Check(bool cond, string what) { sb.AppendLine((cond ? "PASS  " : "FAIL  ") + what); ok &= cond; }

        var root = P(Path.GetTempPath(), "PcTuneUp-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        var old = DateTime.Now.AddDays(-3);
        try
        {
            // Temp rules
            var temp = P(root, "temp");
            Make(temp, "old.tmp", old);
            Make(temp, "new.tmp", DateTime.Now);
            Make(P(temp, "claude"), "scratch.txt", old);
            Make(temp, "quit.blend", old);
            Make(P(temp, "olddir", "sub"), "a.bin", old);
            Make(P(temp, "mixed"), "old.txt", old);
            Make(P(temp, "mixed"), "new.txt", DateTime.Now);
            Make(P(temp, "blenddir"), "city_autosave.blend", old);
            AgeDirs(temp, old, except: "mixed");

            var t = new TempItem { Name = "temp", Root = temp, FixedCutoff = DateTime.Now.AddHours(-24) };
            long measured = t.Measure();
            Check(measured == 2000, $"temp size counts only old stuff (got {measured})");
            var r = t.Clean();
            Check(r.FreedBytes == 2000, $"temp clean freed 2000 bytes (got {r.FreedBytes})");
            Check(!File.Exists(P(temp, "old.tmp")), "old temp file deleted");
            Check(!Directory.Exists(P(temp, "olddir")), "old temp folder deleted");
            Check(File.Exists(P(temp, "new.tmp")), "new temp file kept");
            Check(File.Exists(P(temp, "claude", "scratch.txt")), "claude folder kept");
            Check(File.Exists(P(temp, "quit.blend")), "Blender quit.blend kept");
            Check(File.Exists(P(temp, "blenddir", "city_autosave.blend")), "folder holding a Blender autosave kept");
            Check(File.Exists(P(temp, "mixed", "old.txt")), "folder with recent files kept whole");

            // Links are removed, never followed
            var victim = P(root, "victim");
            Make(victim, "precious.txt", old);
            var cache = P(root, "cache");
            Make(cache, "junk.bin", old);
            var link = P(cache, "link");
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{victim}\"")
                   { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }))
                p!.WaitForExit();
            Check(Directory.Exists(link), "test junction created");
            var f = new FolderItem { Name = "cache", Folders = [cache] };
            Check(f.Measure() == 1000, "junction target not counted in size");
            f.Clean();
            Check(File.Exists(P(victim, "precious.txt")), "junction target untouched");
            Check(!Directory.Exists(link), "junction itself removed");
            Check(!File.Exists(P(cache, "junk.bin")) && Directory.Exists(cache), "cache emptied, cache folder kept");

            // Wildcard profile folders
            var ud = P(root, "User Data");
            Make(P(ud, "Default", "Cache"), "a.bin", old);
            Make(P(ud, "Profile 1", "Cache"), "b.bin", old);
            Make(P(ud, "Profile 1"), "Bookmarks", old);
            var g = new FolderItem { Name = "glob", Folders = [P(ud, "*", "Cache")] };
            Check(g.Measure() == 2000, "wildcard finds the cache in every profile");
            g.Clean();
            Check(File.Exists(P(ud, "Profile 1", "Bookmarks")), "profile files outside the cache kept");
            Check(!File.Exists(P(ud, "Default", "Cache", "a.bin")), "profile cache emptied");

            // Skips when its app is open
            var blk = P(root, "blocked");
            Make(blk, "x.bin", old);
            var br = new FolderItem { Name = "blocked", Folders = [blk], BlockedBy = ["explorer"] }.Clean();
            Check(br.SkippedReason != null && File.Exists(P(blk, "x.bin")), "skipped while its app is open");

            // File filter
            var ex = P(root, "Explorer");
            Make(ex, "thumbcache_256.db", old);
            Make(ex, "iconcache_16.db", old);
            new FolderItem { Name = "thumbs", Folders = [ex], Filter = "thumbcache_*.db" }.Clean();
            Check(!File.Exists(P(ex, "thumbcache_256.db")) && File.Exists(P(ex, "iconcache_16.db")),
                "filter deletes only matching files");

            // Startup on/off flag (sandbox registry key, never the real one)
            const string testKey = @"Software\PcTuneUpSelfTest\StartupApproved";
            var hkcu = Microsoft.Win32.Registry.CurrentUser;
            Check(StartupManager.IsEnabled(hkcu, testKey, "Run", "TestApp"), "startup: no flag means on");
            Check(StartupManager.SetEnabled(hkcu, testKey, "Run", "TestApp", false) &&
                  !StartupManager.IsEnabled(hkcu, testKey, "Run", "TestApp"), "startup: turning off sticks");
            Check(StartupManager.SetEnabled(hkcu, testKey, "Run", "TestApp", true) &&
                  StartupManager.IsEnabled(hkcu, testKey, "Run", "TestApp"), "startup: turning back on sticks");
            hkcu.DeleteSubKeyTree(@"Software\PcTuneUpSelfTest", false);
            Check(hkcu.OpenSubKey(@"Software\PcTuneUpSelfTest") == null, "startup: sandbox key removed");
            Check(StartupManager.ProgramPath("\"C:\\A B\\app.exe\" --min") == @"C:\A B\app.exe", "startup: quoted path parsed");
            Check(StartupManager.ProgramPath(@"C:\Tools\x.exe -silent") == @"C:\Tools\x.exe", "startup: unquoted path parsed");

            // winget table parsing
            static string R(string a, string b, string c, string d, string e) => a.PadRight(21) + b.PadRight(21) + c.PadRight(10) + d.PadRight(10) + e;
            var sample = "   - \r   \\ \r" + R("Name", "Id", "Version", "Available", "Source") + "\n" + new string('-', 70) + "\n" +
                         R("Git", "Git.Git", "2.56.0.4", "2.56.1.2", "winget") + "\n" +
                         R("Ubisoft Connect", "Ubisoft.Connect", "< 175.4.0", "175.4.0.1", "winget") + "\n" +
                         "2 upgrades available.\n";
            var parsed = Winget.Parse(sample);
            Check(parsed.Count == 2 && parsed[0].Id == "Git.Git" && parsed[0].Current == "2.56.0.4" && parsed[0].Available == "2.56.1.2"
                  && parsed[1].Name == "Ubisoft Connect" && parsed[1].Current == "< 175.4.0",
                "winget: parses columns, skips spinner and footer");

            // Broken shortcut detection
            var sc = P(root, "shortcuts");
            Directory.CreateDirectory(sc);
            Make(root, "real.txt", old);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic good = shell.CreateShortcut(P(sc, "good.lnk")); good.TargetPath = P(root, "real.txt"); good.Save();
            dynamic bad = shell.CreateShortcut(P(sc, "bad.lnk")); bad.TargetPath = P(root, "gone", "missing.exe"); bad.Save();
            var broken = Shortcuts.Find([(sc, "Test", false, false)]);
            Check(broken.Count == 1 && broken[0].Path.EndsWith("bad.lnk"), "shortcuts: only the dead one is flagged");

            // Settings save/load
            var settingsPath = P(root, "settings.json");
            new AppSettings { AutoSort = false, Theme = "Forest", AutoCleanFrequency = "Monthly", CleanerChoices = { ["Temp files"] = false }, CustomFolders = [@"D:\x"], Sorts = { ["Startup"] = "Name" } }.Save(settingsPath);
            var loaded = AppSettings.Load(settingsPath);
            Check(!loaded.AutoSort && loaded.Theme == "Forest" && loaded.AutoCleanFrequency == "Monthly" && loaded.CleanerChoices["Temp files"] == false
                  && loaded.CustomFolders.SequenceEqual([@"D:\x"]) && loaded.Sorts["Startup"] == "Name", "settings: save and load round trip");

            // The junk list is built per PC
            var found = Catalog.Discover(new AppSettings());
            Check(found.All(i => Catalog.Exists(i)), $"catalog: only spots that exist on this PC ({found.Count} found)");
            Check(!Catalog.Exists(new FolderItem { Name = "x", Folders = [P(root, "no-such-app", "Cache")] }), "catalog: missing app folder is left out");
            Check(found.Select(i => i.Id).Distinct().Count() == found.Count, "catalog: no duplicate entries");
            var custom = P(root, "my-render-cache");
            Make(custom, "frame.tmp", DateTime.Now.AddDays(-3));
            var withCustom = Catalog.Discover(new AppSettings { CustomFolders = [custom, P(root, "deleted-folder")] });
            var mine = withCustom.Where(i => i.Id.StartsWith("custom:")).ToList();
            Check(mine.Count == 1 && mine[0].Id == "custom:" + custom && mine[0].Measure() == 1000, "catalog: your folder is added and measured, missing ones skipped");

            // After Effects cache folder comes from its prefs file
            var aePrefs = "[\"Something\"]\n\t\"Folder 1\" = \"C:\\\\nope\"\n[\"Disk Cache Controls\"]\n\t\"Enabled 2\" = \"1\"\n\t\"Folder 7\" = \"X:\\\\AECache\"\n[\"Other\"]\n";
            Check(Catalog.AeCacheFolders(aePrefs).SequenceEqual([@"X:\AECache"]), "catalog: After Effects cache folder read from prefs");

            // Folders you can't add
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Check(FolderGuard.WhyNot(@"C:\") != null, "folder guard: whole drive refused");
            Check(FolderGuard.WhyNot(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\Temp") != null, "folder guard: Windows folder refused");
            Check(FolderGuard.WhyNot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\SomeApp\cache") != null, "folder guard: Program Files refused");
            Check(FolderGuard.WhyNot(home) != null && FolderGuard.WhyNot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)) != null
                  && FolderGuard.WhyNot(P(home, "Downloads")) != null && FolderGuard.WhyNot(Path.GetDirectoryName(home)!) != null, "folder guard: profile, Documents, Downloads, Users refused");
            Check(FolderGuard.WhyNot(custom) == null && FolderGuard.WhyNot(P(home, "Downloads", "junk")) == null, "folder guard: a folder inside them is allowed");

            // Admin-only spots
            var adminDir = P(root, "admin-only");
            Make(adminDir, "a.tmp", DateTime.Now.AddDays(-3));
            var adminItem = new FolderItem { Name = "admin", RequiresAdmin = true, Folders = [adminDir] };
            if (!Util.IsAdmin)
                Check(adminItem.Clean().SkippedReason == "needs admin" && File.Exists(P(adminDir, "a.tmp")), "admin-only spot skipped when not admin");

            var v010 = new AppSettings { CleanerTicks = ["Temp files"] };
            Check(v010.Ticked(new TempItem { Name = "Temp files" }) && !v010.Ticked(new FolderItem { Name = "Chrome cache", Folders = [] }) && v010.Ticked(new FolderItem { Name = "Spotify cache", Folders = [] }),
                "settings: v0.1.0 ticks carry over, new spots use their default");

            // Auto-clean picks (Customize) are separate from the Cleaner ticks
            var picks = new AppSettings { CleanerChoices = Only("Temp files"), AutoCleanChoices = new() { ["Temp files"] = false, ["Recycle Bin"] = true } };
            var pickPlan = AutoClean.Plan(picks);
            Check(!pickPlan.Any(i => i.Id == "Temp files") && pickPlan.Any(i => i is RecycleBinItem), "auto-clean: Customize picks override the Cleaner ticks");
            Check(pickPlan.Count(i => i is not RecycleBinItem) == found.Count(i => i.DefaultOn && !i.RequiresAdmin && i.Id != "Temp files" && i is not RecycleBinItem),
                "auto-clean: spots not in your picks use their default");

            // What auto-clean would touch
            Dictionary<string, bool> Only(params string[] ids) => found.ToDictionary(i => i.Id, i => ids.Contains(i.Id));
            var plan = AutoClean.Plan(new AppSettings { CleanerChoices = Only("Temp files", "Recycle Bin"), AutoCleanRecycleBin = false });
            Check(plan.Count == 1 && plan[0].Name == "Temp files", "auto-clean: only ticked items, Recycle Bin skipped unless allowed");
            var plan2 = AutoClean.Plan(new AppSettings { CleanerChoices = Only("Temp files"), AutoCleanRecycleBin = true });
            Check(plan2.Any(i => i is RecycleBinItem) && plan2.Count == 2, "auto-clean: Recycle Bin included when allowed");
            var plan3 = AutoClean.Plan(new AppSettings());
            Check(plan3.Count == found.Count(i => i.DefaultOn && !i.RequiresAdmin), "auto-clean: no saved ticks means the default safe set");
            Check(AutoClean.Plan(new AppSettings { CleanerChoices = found.ToDictionary(i => i.Id, _ => true) }).All(i => !i.RequiresAdmin),
                "auto-clean: admin-only spots never scheduled");

            // Run on startup (sandbox key)
            const string runTest = @"Software\PcTuneUpSelfTest\Run";
            Check(AutoStart.Set(true, runTest) && AutoStart.IsSet(runTest), "run on startup: entry added");
            Check(AutoStart.Set(false, runTest) && !AutoStart.IsSet(runTest), "run on startup: entry removed");
            hkcu.DeleteSubKeyTree(@"Software\PcTuneUpSelfTest", false);

            // Scheduled task XML is accepted by Windows (throwaway task running a no-op, removed right after)
            const string testTask = "PcTuneUp SelfTest";
            foreach (var freq in new[] { "Daily", "Weekly", "Monthly" })
                Check(AutoCleanTask.Register(freq, "21:00", testTask, @"C:\Windows\System32\cmd.exe", "/c exit") && AutoCleanTask.Exists(testTask),
                    $"auto-clean: {freq} task accepted by Task Scheduler");
            Check(AutoCleanTask.Remove(testTask) && !AutoCleanTask.Exists(testTask), "auto-clean: test task removed");

            // Updater (offline parts; the real download is tested with --update-test)
            Check(Updater.ParseTag("v0.1.9") < Updater.ParseTag("v0.2.0") && Updater.ParseTag("v0.1.10") > Updater.ParseTag("v0.1.9")
                  && Updater.ParseTag("0.1.1") == new Version(0, 1, 1) && Updater.ParseTag("latest") == null, "updates: version tags compare right");
            string Rel(string tag, string url, string? digest) =>
                $$"""{"tag_name":"{{tag}}","assets":[{"name":"notes.txt","size":1,"browser_download_url":"x"},{"name":"PcTuneUp.exe","size":123,"browser_download_url":"{{url}}"{{(digest != null ? $",\"digest\":\"{digest}\"" : "")}}}]}""";
            var relOk = Updater.Parse(Rel("v0.1.1", $"https://github.com/{Updater.Repo}/releases/download/v0.1.1/PcTuneUp.exe", "sha256:ABC"));
            Check(relOk != null && relOk.Version == new Version(0, 1, 1) && relOk.Size == 123 && relOk.Sha256 == "abc", "updates: release JSON parsed");
            Check(Updater.Parse(Rel("v0.1.1", "https://evil.example/PcTuneUp.exe", null)) == null, "updates: download from anywhere but this repo refused");
            Check(Updater.Parse("""{"tag_name":"v0.1.1","assets":[]}""") == null, "updates: release without the exe ignored");
            var relBase = $"https://github.com/{Updater.Repo}/releases/download/v0.1.2/";
            var both = Updater.Parse($$"""{"tag_name":"v0.1.2","assets":[{"name":"PcTuneUp.exe","size":1,"browser_download_url":"{{relBase}}PcTuneUp.exe"},{"name":"LightningTune.exe","size":2,"browser_download_url":"{{relBase}}LightningTune.exe"}]}""");
            Check(both?.Url.EndsWith("LightningTune.exe") == true && relOk?.Url.EndsWith("PcTuneUp.exe") == true, "updates: picks LightningTune.exe, still takes the old PcTuneUp.exe name");
            Check(Updater.Parse(Rel("v0.1.3", $"https://github.com/{Updater.OldRepo}/releases/download/v0.1.3/PcTuneUp.exe", null)) != null && Updater.Repo.EndsWith("/LightningTune"), "updates: new repo name, links from the old name still trusted");

            var me = Environment.ProcessPath!;
            string meHash;
            using (var fs = File.OpenRead(me)) meHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(fs));
            long meSize = new FileInfo(me).Length;
            var cur = Updater.Current;
            Check(Updater.Verify(me, new ReleaseInfo(cur, "t", "u", meSize, meHash)) == null, "updates: matching exe passes the check");
            Check(Updater.Verify(me, new ReleaseInfo(cur, "t", "u", meSize - 1, meHash)) != null, "updates: wrong size refused");
            Check(Updater.Verify(me, new ReleaseInfo(cur, "t", "u", meSize, new string('0', 64))) != null, "updates: wrong checksum refused");
            Check(Updater.Verify(me, new ReleaseInfo(new Version(9, 9, 9), "t", "u", meSize, meHash)) != null, "updates: wrong version refused");

            var script = Updater.HelperScript(4242, @"C:\dl\new.exe", @"C:\Bob's Apps\PcTuneUp.exe");
            Check(script.Contains("Wait-Process -Id 4242") && script.Contains("'C:\\Bob''s Apps\\PcTuneUp.exe'") && script.Contains("--update-failed"),
                "updates: helper waits for the app, quotes paths, restarts old version if swap fails");

            // Disk Health parsing
            var disksJson = """[{"Number":3,"Name":"KINGSTON SNV2S1000G ","Media":"SSD","Bus":"NVMe","Health":"Healthy","Status":"OK","Size":1000204886016,"Letters":["C"],"Temp":38,"Wear":2,"Hours":1234,"Errors":0},{"Number":2,"Name":"WDC","Media":"HDD","Bus":"SATA","Health":"Warning","Status":"Predictive Failure","Size":320072933376,"Letters":[],"Temp":null,"Wear":null,"Hours":null,"Errors":null}]""";
            var dl = Disks.Parse(disksJson);
            Check(dl.Count == 2 && dl[0].Name == "KINGSTON SNV2S1000G" && dl[0].Letters.SequenceEqual(["C:"]) && dl[0].Temp == 38 && dl[0].IsHealthy
                  && !dl[1].IsHealthy && dl[1].Temp == null && dl[1].Letters.Count == 0, "disk health: Windows disk info parsed");
            var line = DiskHealthPage.Describe(dl[0], 100L << 30, 900L << 30);
            Check(line.Contains("SSD NVMe") && line.Contains("C:") && line.Contains("38°C") && line.Contains("2% worn") && line.Contains("1,234 h"),
                $"disk health: summary line ({line})");
            Check(Disks.Parse("").Count == 0, "disk health: empty answer handled");

            // Driver Updates parsing
            Check(Drivers.VersionIn("Intel Corporation Bluetooth Driver Update (24.90.0.3)") == "24.90.0.3"
                  && Drivers.VersionIn("Intel - Bluetooth - 24.90.0.3") == "24.90.0.3" && Drivers.VersionIn("Realtek - Audio") == null, "drivers: version read from the title");
            Check(Drivers.CleanName("Intel Corporation Bluetooth Driver Update (24.90.0.3)") == "Intel Corporation Bluetooth Driver Update"
                  && Drivers.CleanName("Intel - Bluetooth - 24.90.0.3") == "Intel - Bluetooth" && Drivers.CleanName("Realtek - Audio") == "Realtek - Audio", "drivers: name without version");
            Check(Drivers.PrettyClass("Display") == "Graphics" && Drivers.PrettyClass("MEDIA") == "Sound" && Drivers.PrettyClass("OtherHardware") == "Other hardware", "drivers: device types readable");
            var instMap = Drivers.ParseInstalled("""[{"DeviceName":"Intel(R) Wireless Bluetooth(R)","DriverVersion":"24.80.0.2"},{"DeviceName":"Intel(R) Wireless Bluetooth(R)","DriverVersion":"1.0"}]""");
            Check(instMap["intel(r) wireless bluetooth(r)"] == "24.80.0.2", "drivers: installed version matched by device name");

            // Themes
            bool allParse = true;
            foreach (var pal in Themes.All)
                foreach (var prop in typeof(Palette).GetProperties().Where(pp => pp.PropertyType == typeof(string) && pp.Name != "Name"))
                    try { Theme.Hex((string)prop.GetValue(pal)!); } catch { allParse = false; }
            Check(allParse && Themes.All.Select(pp => pp.Name).Distinct().Count() == Themes.All.Length, $"themes: {Themes.All.Length} themes, every color valid");
            Check(Themes.ByName("light") == Themes.Light && Themes.ByName("nope") == Themes.Dark && Themes.ByName(null) == Themes.Dark, "themes: picked by name, unknown falls back to Dark");
            Theme.Apply(Themes.Light);
            bool lightOk = Theme.Window == Theme.Hex("#F3F3F3") && !Theme.Current.Dark;
            Theme.Apply(Themes.Dark);
            Check(lightOk && Theme.Window == Theme.Hex("#141414"), "themes: switching changes the colors and back");

            // App icon
            var ico = AppIcon.Get();
            using (var big = Icon.ExtractIcon(Environment.ProcessPath!, 0, 256))   // the way Explorer reads the exe icon
                Check(ico != null && big?.Width == 256, "icon: built in, sizes up to 256 px");

            // Big Files: biggest first, game libraries / repos / Windows at the drive top left out
            var bf = P(root, "bigdrive");
            void Sized(string dir, string name, int bytes) { Directory.CreateDirectory(dir); File.WriteAllBytes(P(dir, name), new byte[bytes]); }
            Sized(P(bf, "Videos"), "clip.mp4", 5000);
            Sized(P(bf, "Downloads"), "setup.exe", 3000);
            Sized(P(bf, "Downloads"), "tiny.txt", 10);
            Sized(P(bf, "SteamLibrary", "steamapps", "common", "Game"), "data.pak", 9000);
            Sized(P(bf, "repo", ".git", "objects"), "pack.pack", 8000);
            Sized(P(bf, "Windows"), "top.bin", 7000);
            Sized(P(bf, "Projects", "Windows"), "deep.bin", 4000);
            var bfFound = BigFiles.Scan(bf, keep: 2, minSize: 1000);
            var bfAll = BigFiles.Scan(bf, minSize: 1000);
            Check(bfFound.Select(f => Path.GetFileName(f.Path)).SequenceEqual(["clip.mp4", "deep.bin"]), "big files: biggest first, keeps only the top ones");
            Check(bfAll.Count == 3 && !bfAll.Any(f => f.Path.Contains("steamapps") || f.Path.Contains(".git") || f.Path.EndsWith("top.bin")),
                "big files: skips game libraries, git repos and Windows at the drive top");
            Check(BigFiles.KindOf("a.MKV") == "Video" && BigFiles.KindOf("b.iso") == "Disk image" && BigFiles.KindOf("c.0") == "File" && BigFiles.KindOf("d.pak") == "PAK file",
                "big files: file kinds");
            Check(!RecycleBin.Send(P(bf, "missing.bin")), "big files: recycling a missing file reports failure");

            // Uninstaller
            object? Get(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v : null;
            var appVals = new Dictionary<string, object> { ["DisplayName"] = "Cool App", ["UninstallString"] = "\"C:\\Apps\\Cool\\unins000.exe\" /S", ["EstimatedSize"] = 2048, ["InstallDate"] = "20261201", ["Publisher"] = "Me" };
            var app = InstalledApps.From(k => Get(appVals, k), Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64, "cool");
            Check(app is { Size: 2097152, Name: "Cool App" } && app.Installed == new DateTime(2026, 12, 1), "uninstaller: reads name, size and install date");
            bool Hidden(params (string K, object V)[] extra)
            {
                var d = new Dictionary<string, object>(appVals);
                foreach (var (k, v) in extra) d[k] = v;
                return InstalledApps.From(k => Get(d, k), Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64, "x") == null;
            }
            Check(Hidden(("SystemComponent", 1)) && Hidden(("ParentKeyName", "Office")) && Hidden(("ReleaseType", "Hotfix"))
                  && Hidden(("UninstallString", "")) && Hidden(("DisplayName", "Update for Windows (KB5001234)")),
                "uninstaller: hides system parts, updates and entries with no uninstaller");
            Check(InstalledApps.SplitCommand("\"C:\\Program Files\\A\\un.exe\" /quiet") == ("C:\\Program Files\\A\\un.exe", "/quiet")
                  && InstalledApps.SplitCommand("C:\\Program Files\\B App\\uninstall.exe --x") == ("C:\\Program Files\\B App\\uninstall.exe", "--x")
                  && InstalledApps.SplitCommand("MsiExec.exe /I{ABC-123}") == ("MsiExec.exe", "/X{ABC-123}")
                  && InstalledApps.SplitCommand("rundll32 shell32.dll,Foo") == ("rundll32", "shell32.dll,Foo"),
                "uninstaller: splits uninstall commands, MSI repair turns into remove");

            // Gaming mode
            var winExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Check(GamingMode.Listable(@"C:\Games\Tool\tool.exe", "x") && !GamingMode.Listable(winExe, "x")
                  && !GamingMode.Listable(@"C:\Program Files\WindowsApps\Store.App_1.0\app.exe", "x") && !GamingMode.Listable(@"C:\me.exe", @"C:\me.exe"),
                "gaming mode: lists normal apps only, never Windows, Store apps or itself");
            GamingMode.SelfOverride = "none";
            try
            {
                using var idle = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--idle 60") { UseShellExecute = false, CreateNoWindow = true })!;
                Thread.Sleep(1500);
                var (closedApps, stillOpen) = GamingMode.Close([Environment.ProcessPath!], waitMs: 300, onlyPid: idle.Id);
                bool gone = idle.WaitForExit(5000);
                Check(gone && closedApps.Count == 1 && stillOpen.Count == 0, "gaming mode: closes a picked background app");
            }
            finally { GamingMode.SelfOverride = null; }
            GamingMode.SelfOverride = "none";
            try
            {
                using var nap = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--idle 60") { UseShellExecute = false, CreateNoWindow = true })!;
                Thread.Sleep(1500);
                var (sleptApps, sleepFailed) = GamingMode.Sleep([Environment.ProcessPath!], onlyPid: nap.Id);
                bool asleep = GamingMode.IsAsleep(nap.Id);
                int woke = GamingMode.Wake(sleptApps);
                bool awake = !GamingMode.IsAsleep(nap.Id) && !nap.HasExited;
                int again = GamingMode.Wake([new SleptApp(nap.Id, Environment.ProcessPath!, 12345)]);   // wrong start time: not touched
                try { nap.Kill(); nap.WaitForExit(3000); } catch { }
                Check(sleptApps.Count == 1 && sleepFailed.Count == 0 && asleep && woke == 1 && awake && again == 0,
                    "gaming mode: puts an app to sleep and wakes it, never touches a reused process id");
            }
            finally { GamingMode.SelfOverride = null; }
            Check(Util.Clock(new DateTime(2026, 1, 1, 9, 0, 0)) == "9:00AM" && Util.Clock("21:00") == "9:00PM" && Util.Clock("00:30") == "12:30AM", "times: 12-hour, like 9:00AM");
            Check(GamingMode.Relaunch([P(root, "nope.exe")]) == 0, "gaming mode: skips apps that are gone when reopening");

            // Health score
            HealthCheck Hc(int pen, bool ready = true) => new("x", "", pen, pen > 0 ? 1 : 0, ready);
            Check(HealthScore.Score([Hc(15), Hc(8), Hc(30, ready: false)]) == 77 && HealthScore.Score([Hc(60), Hc(60)]) == 0
                  && HealthScore.Label(95) == "Great" && HealthScore.Label(80) == "Good" && HealthScore.Label(60) == "Needs a tune-up" && HealthScore.Label(10) == "Needs work",
                "health: score out of 100, unfinished checks don't count");
            Check(HealthScore.JunkPenalty(6L << 30) == 15 && HealthScore.JunkPenalty(100L << 20) == 0 && HealthScore.AppUpdatesPenalty(20) == 15
                  && HealthScore.DriverPenalty(1) == 4 && HealthScore.StartupPenalty(4) == 0, "health: penalties");

            // What's new
            var wn = WhatsNew.Lines("**Download `LightningTune.exe` and run it.**\r\n\r\n- **Big Files**: finds [big](http://x) stuff.\n- Sort menus.\nThanks");
            Check(wn.Count == 3 && wn[0] == (true, "Big Files: finds big stuff.") && wn[1] == (true, "Sort menus.") && wn[2] == (false, "Thanks"),
                "what's new: release notes turned into plain lines");
            Check(WhatsNew.ShouldShow(null, new Version(0, 1, 4), true) && !WhatsNew.ShouldShow(null, new Version(0, 1, 4), false)
                  && WhatsNew.ShouldShow("0.1.3", new Version(0, 1, 4), false) && !WhatsNew.ShouldShow("0.1.4", new Version(0, 1, 4), false),
                "what's new: shows once after an update or a newer version");

            // v0.1.5: themes
            static double Lum(Color c) { double L(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); } return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B); }
            static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
            Check(Themes.All.Length == 12 && Themes.All.Count(t => t.Dark) == 8 && Themes.All.Count(t => !t.Dark) == 4, "themes: 12 themes, 8 dark and 4 light");
            var weak = Themes.All.Where(t => Contrast(Color.White, Theme.Hex(t.AccentButton)) < 3.5 || Contrast(Theme.Hex(t.TextPrimary), Theme.Hex(t.Window)) < 7
                                          || Contrast(Theme.Hex(t.TextSecondary), Theme.Hex(t.Card)) < 3).Select(t => t.Name).ToList();
            Check(weak.Count == 0, "themes: text and buttons readable in every theme" + (weak.Count > 0 ? " (weak: " + string.Join(", ", weak) + ")" : ""));

            // v0.1.5: Uninstaller search
            Check(Fuzzy.Score("chrome", "Google Chrome") > 0 && Fuzzy.Score("discrod", "Discord") > 0 && Fuzzy.Score("vscode", "Microsoft Visual Studio Code") > 0
                  && Fuzzy.Score("ae", "Adobe After Effects 2021") > 0 && Fuzzy.Score("blendr", "Blender") > 0 && Fuzzy.Score("obs", "OBS Studio") > 0,
                "search: finds apps from partial names, typos and initials");
            Check(Fuzzy.Score("zzzz", "Steam") == 0 && Fuzzy.Score("photoshop", "Blender") == 0 && Fuzzy.Score("chrome", "Google Chrome") > Fuzzy.Score("chrmoe", "Google Chrome"),
                "search: unrelated names don't match, exact beats typo");

            // v0.1.5: Big Files folder groups
            var gfiles = new List<BigFile> { new(@"C:\g\a.tfc", 500, DateTime.Now), new(@"C:\g\b.tfc", 400, DateTime.Now), new(@"C:\v\clip.mp4", 800, DateTime.Now) };
            var groups = BigFiles.Group(gfiles);
            Check(groups.Count == 2 && groups[0].Folder == @"C:\g" && groups[0].Files.Count == 2 && groups[1].Folder == null && groups[1].Files[0].Path.EndsWith("clip.mp4"),
                "big files: files in the same folder grouped, biggest group first");

            // v0.1.5: App Updates retries
            Check(Winget.Classify(0, "") == UpgradeProblem.None && Winget.Classify(unchecked((int)0x8A150101), "") == UpgradeProblem.InUse
                  && Winget.Classify(1, "Installer hash does not match") == UpgradeProblem.HashMismatch
                  && Winget.Classify(1, "A newer version was found, but the install technology is different") == UpgradeProblem.InstallTech
                  && Winget.Classify(1603, "Installer failed with exit code: 1603") == UpgradeProblem.Other && Winget.Classify(1223, "") == UpgradeProblem.Cancelled,
                "app updates: failures sorted by cause");
            var planOther = Winget.Plan("A.B", UpgradeProblem.Other, isAdmin: false);
            var planAdmin = Winget.Plan("A.B", UpgradeProblem.Other, isAdmin: true);
            var planHash = Winget.Plan("A.B", UpgradeProblem.HashMismatch, isAdmin: false);
            Check(planOther.Count == 4 && planOther.Any(s => s.Elevated) && planOther.Any(s => s.Args.Contains("--uninstall-previous")) && planOther.Last().Args.Contains("--interactive")
                  && !planAdmin.Any(s => s.Elevated) && planHash.Count == 1 && planHash[0].RefreshList
                  && Winget.Plan("A.B", UpgradeProblem.InUse, false).Count == 0 && Winget.Plan("A.B", UpgradeProblem.Cancelled, false).Count == 0,
                "app updates: retries fit the problem, none when the app is open or you cancelled");
            var planTech = Winget.Plan("A.B", UpgradeProblem.InstallTech, isAdmin: false);
            var planMine = Winget.Plan("A.B", UpgradeProblem.Other, isAdmin: false, userScope: true);
            Check(planTech.Count == 1 && planTech[0].Reinstall && !planMine.Any(s => s.Elevated) && planMine.Count == 3,
                "app updates: new installer type gets a reinstall, apps installed just for you never retry as admin");
            Check(new[] { planOther, planAdmin, planHash }.SelectMany(x => x).All(s => !s.Args.Contains("ignore-security-hash")), "app updates: never skips the installer checksum");

            // v0.1.5: Device Manager
            var devs = DeviceManager.Parse("""[{"Name":"Wi-Fi","DeviceID":"PCI\\VEN_1","PNPClass":"Net","ConfigManagerErrorCode":28,"HardwareID":["PCI\\VEN_1&DEV_2","PCI\\VEN_1"]},{"Name":"Off","DeviceID":"X\\1","ConfigManagerErrorCode":22},{"Name":"Gone","DeviceID":"X\\2","ConfigManagerErrorCode":45},{"Name":"Cam","DeviceID":"USB\\C","PNPClass":"Camera","ConfigManagerErrorCode":43,"HardwareID":"USB\\VID_1"}]""");
            Check(devs.Count == 2 && devs[0].Class == "Network" && devs[0].HardwareIds.Count == 2 && devs[1].HardwareIds.SequenceEqual([@"USB\VID_1"])
                  && DeviceManager.Explain(28) == "has no driver" && DeviceManager.Parse("").Count == 0,
                "drivers: Device Manager problems read, turned-off and unplugged devices left out");
            var xtuJson = "[" + string.Join(",", Enumerable.Range(0, 8).Select(i => $$"""{"Name":"Intel(R) XTU Component Device","DeviceID":"ROOT\\XTUCOMPONENT\\000{{i}}","PNPClass":"System","ConfigManagerErrorCode":10}""")) + "]";
            var xtu = DeviceManager.Group(DeviceManager.Parse(xtuJson).Concat(devs).ToList());
            Check(xtu.Count == 3 && xtu[0].Count == 8 && xtu[0].Leftover && xtu[0].InstanceIds.Distinct().Count() == 8 && !xtu[1].Leftover && xtu[1].Count == 1,
                "drivers: same devices grouped into one row, app-made leftovers (Intel XTU) marked safe to ignore");


            // v0.1.5: new Cleaner spots (sandbox only)
            var lg = P(root, "applogs");
            var older = DateTime.Now.AddDays(-10);
            Make(P(lg, "App", "logs"), "old.log", older);
            Make(P(lg, "App", "logs"), "new.log", DateTime.Now);
            Make(P(lg, "App", "logs"), "old.dat", older);
            Make(P(lg, "App", "logs", "MeasuredBoot"), "boot.log", older);
            Make(P(lg, "Deep", "a", "b", "c", "d", "logs"), "deep.log", older);
            Make(P(lg, "App", "tmp"), "work.blend", older);
            Make(P(lg, "App", "tmp"), "x.bin", older);
            var foundLogs = Catalog.FindAppFolders(["logs", "log"], 3, [lg]);
            Check(foundLogs.Count == 1 && foundLogs[0].EndsWith(P("App", "logs")), "cleaner: app log folders found, not too deep");
            var logItem = new OldFilesItem { Name = "logs", Folders = [P(lg, "App", "logs")], Extensions = [".log"], SkipFolders = ["MeasuredBoot"], MinAge = TimeSpan.FromDays(7) };
            Check(logItem.Measure() == 1000, $"cleaner: only old log files counted (got {logItem.Measure()})");
            var lr = logItem.Clean();
            Check(lr.FreedBytes == 1000 && !File.Exists(P(lg, "App", "logs", "old.log")) && File.Exists(P(lg, "App", "logs", "new.log"))
                  && File.Exists(P(lg, "App", "logs", "old.dat")) && File.Exists(P(lg, "App", "logs", "MeasuredBoot", "boot.log")),
                "cleaner: old logs deleted, new ones, other files and skipped folders kept");
            var tmpItem = new OldFilesItem { Name = "tmp", FindFolders = () => Catalog.FindAppFolders(["tmp"], 3, [lg]), KeepExtensions = TempItem.KeepExtensions, MinAge = TimeSpan.FromDays(2) };
            tmpItem.Clean();
            Check(!File.Exists(P(lg, "App", "tmp", "x.bin")) && File.Exists(P(lg, "App", "tmp", "work.blend")), "cleaner: app temp files deleted, Blender files kept");
            Check(RestorePointsItem.Parse("3 123456") == (3, 123456L) && RestorePointsItem.Parse("oops") == (0, 0L), "cleaner: restore point info read");

            // v0.1.5: Cleaner tabs
            static JunkCategory? Cat(List<JunkItem> l, string n) => l.FirstOrDefault(i => i.Name == n)?.Category;
            var catAll = Catalog.Discover(new AppSettings { CustomFolders = [custom] });
            Check(Cat(catAll, "Temp files") == JunkCategory.Windows && Cat(catAll, "Recycle Bin") == JunkCategory.Windows && Cat(catAll, "Old restore points") == JunkCategory.Windows
                  && Cat(catAll, "Program log files") == JunkCategory.Disk && catAll.First(i => i.Id == "custom:" + custom).Category == JunkCategory.Disk
                  && catAll.Where(i => i.Name.EndsWith("shader cache")).All(i => i.Category == JunkCategory.Driver)
                  && catAll.Where(i => i.Name is "Chrome cache" or "Edge cache" or "Brave cache" or "Firefox cache").All(i => i.Category == JunkCategory.Browser),
                "cleaner: every spot sits in the right tab (Disk, Browser, Driver, Windows)");
            Check(catAll.Where(i => i.Name is "Old restore points" or "Windows setup files").All(i => !i.DefaultOn && i.RequiresAdmin)
                  && AutoClean.Candidates(new AppSettings()).All(i => !i.RequiresAdmin), "cleaner: restore points and setup files off by default, never in auto-clean");

            // v0.1.5: tray settings and the log box
            var tray = new AppSettings();
            Check(tray.MinimizeToTray && !tray.StartInTray, "tray: minimize to tray on, start in tray off by default");
            var logBox = new LogCard();
            logBox.Add("one");
            logBox.Add("two\r\nthree");
            Check(logBox.Lines.SequenceEqual(["one", "two", "three"]), "log: lines added");

            // v0.1.55: one copy at a time, a second launch wakes the first
            if (Program.OnlyCopy(false) && Program.ShowSignal != null)
            {
                try
                {
                    using var second = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--only-copy-test") { UseShellExecute = false, CreateNoWindow = true })!;
                    second.WaitForExit(15000);
                    bool told = Program.ShowSignal!.WaitOne(3000);
                    Check(second.ExitCode == 1 && told, "one copy: opening it again shows the running one instead of a second copy");
                }
                finally { Program.LetGo(); Program.ShowSignal?.Dispose(); Program.ShowSignal = null; }
            }
            else Check(true, "one copy: skipped, LightningTune is open");
            if (Program.OnlyCopyError != null) Check(false, "one copy: " + Program.OnlyCopyError);
            var trayDefaults = new AppSettings();
            Check(trayDefaults.CloseToTray && trayDefaults.MinimizeToTray, "tray: closing and minimizing keep it in the tray by default");

            // Recycle Bin query (read only)
            var rb = new RecycleBinItem { Name = "rb" };
            long rbSize = rb.Measure();
            Check(rb.LastHResult == 0, $"Recycle Bin size readable ({Report.Fmt(rbSize)})");
        }
        catch (Exception e) { Check(false, "exception: " + e); }
        finally { try { Directory.Delete(root, true); } catch { } }

        Check(!Directory.Exists(root), "sandbox removed");
        return (ok, sb.ToString());
    }
}

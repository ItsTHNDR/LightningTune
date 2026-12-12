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
            new AppSettings { AutoSort = false, AutoCleanFrequency = "Monthly", CleanerTicks = ["Temp files"], Sorts = { ["Startup"] = "Name" } }.Save(settingsPath);
            var loaded = AppSettings.Load(settingsPath);
            Check(!loaded.AutoSort && loaded.AutoCleanFrequency == "Monthly" && loaded.CleanerTicks!.SequenceEqual(["Temp files"]) && loaded.Sorts["Startup"] == "Name",
                "settings: save and load round trip");

            // What auto-clean would touch
            var plan = AutoClean.Plan(new AppSettings { CleanerTicks = ["Temp files", "Recycle Bin"], AutoCleanRecycleBin = false });
            Check(plan.Count == 1 && plan[0].Name == "Temp files", "auto-clean: only ticked items, Recycle Bin skipped unless allowed");
            var plan2 = AutoClean.Plan(new AppSettings { CleanerTicks = ["Temp files"], AutoCleanRecycleBin = true });
            Check(plan2.Any(i => i is RecycleBinItem) && plan2.Count == 2, "auto-clean: Recycle Bin included when allowed");
            var plan3 = AutoClean.Plan(new AppSettings());
            Check(plan3.Count == Targets.All().Count(i => i.DefaultOn), "auto-clean: no saved ticks means the default safe set");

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

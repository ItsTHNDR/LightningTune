using System.Runtime.InteropServices;
namespace PcTuneUp;

static class Program
{
    public const string AppName = "LightningTune";

    /// <summary>One-line note for the log when the window opens (e.g. after an update).</summary>
    public static string? StartNote;
    public static bool JustUpdated;

    /// <summary>Taking a --screenshot. QuietShot = drawn off-screen with no focus taken (PCTUNEUP_SHOT_SCREEN=1 copies the real screen instead).</summary>
    public static bool Shooting;
    public static bool QuietShot => Shooting && Environment.GetEnvironmentVariable("PCTUNEUP_SHOT_SCREEN") == null;

    /// <summary>Set by the running copy; a second launch sets it to bring the window back (it may be hidden in the tray).</summary>
    public static EventWaitHandle? ShowSignal;
    static Mutex? single;
    internal static string? OnlyCopyError;

    /// <summary>
    /// One copy at a time. True = we're the only one. False = another copy runs: it was told to show itself, so leave.
    /// waitForOld: an update or an admin relaunch, the old copy is closing, wait for it.
    /// The objects allow your own account from normal and admin copies alike (low label), so either can wake the other.
    /// </summary>
    internal static bool OnlyCopy(bool waitForOld)
    {
        try
        {
            var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
            // You and SYSTEM only; low label so a normal copy and an admin copy can both use them
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW($"D:(A;;GA;;;{sid})(A;;GA;;;SY)S:(ML;;NW;;;LW)", 1, out var sd, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception();
            try
            {
                var sa = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = sd };
                single = Wrap(new Mutex(), CreateMutexW(ref sa, false, @"Local\LightningTune.Running"));
                bool mine;
                try { mine = single.WaitOne(waitForOld ? 15000 : 0); }
                catch (AbandonedMutexException) { mine = true; }   // the last copy crashed
                var signal = Wrap(new EventWaitHandle(false, EventResetMode.AutoReset), CreateEventW(ref sa, false, false, @"Local\LightningTune.Show"));
                if (mine) { ShowSignal = signal; return true; }
                signal.Set();
                signal.Dispose();
                single.Dispose();
                single = null;
                return false;
            }
            finally { LocalFree(sd); }
        }
        catch (Exception e) { OnlyCopyError = e.GetType().Name + ": " + e.Message; return true; }   // can't tell: better two copies than none
    }

    static T Wrap<T>(T handle, IntPtr raw) where T : WaitHandle
    {
        if (raw == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        var old = handle.SafeWaitHandle;
        handle.SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(raw, true);
        old.Dispose();
        return handle;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes { public int Length; public IntPtr Descriptor; public int Inherit; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateMutexW(ref SecurityAttributes sa, bool initialOwner, string name);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateEventW(ref SecurityAttributes sa, bool manualReset, bool initialState, string name);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out IntPtr sd, IntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

    /// <summary>Lets the next copy start (before an admin relaunch).</summary>
    internal static void LetGo() { try { single?.ReleaseMutex(); } catch { } single?.Dispose(); single = null; }

    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string flag) => args.Length >= 2 && args[0] == flag ? args[1] : null;

        // LightningTune.exe --report out.txt : scan only, write sizes, delete nothing
        if (Arg("--report") is { } reportPath)
        {
            var items = Catalog.Discover(AppSettings.Current);
            foreach (var it in items) { it.LastSize = it.Measure(); it.LastBlocker = it.RunningBlocker(); }
            File.WriteAllText(reportPath, Report.Build(items, null));
            return 0;
        }

        // LightningTune.exe --list out.txt : read-only dump of startup apps, broken shortcuts, updates
        if (Arg("--list") is { } listPath)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("== Startup ==");
            foreach (var e in StartupManager.List())
                sb.AppendLine($"{(e.Enabled ? "ON " : "off")} | {e.Name} | {(e.ForAllUsers ? "all users" : "you")} | {StartupManager.ProgramPath(e.Command)}");
            sb.AppendLine("== Broken shortcuts ==");
            foreach (var s in Shortcuts.Find()) sb.AppendLine($"{s.Where} | {s.Path} -> {s.Target}");
            sb.AppendLine("== Updates ==");
            var (ups, err) = Winget.ListUpdates();
            if (err != null) sb.AppendLine(err);
            foreach (var u in ups) sb.AppendLine($"{u.Name} | {u.Id} | {u.Current} -> {u.Available}");
            sb.AppendLine("== Driver updates ==");
            try
            {
                var drv = Util.OnSta(Drivers.Search).GetAwaiter().GetResult();
                var inst = drv.Count > 0 ? Drivers.InstalledVersions() : [];
                foreach (var d in drv) sb.AppendLine($"{d.Name} | {d.Class} | {d.Manufacturer} | {(inst.TryGetValue(d.Model, out var v) ? v : "?")} -> {d.NewVersion} | {d.Date:yyyy-MM-dd}");
            }
            catch (Exception e) { sb.AppendLine("ERROR " + e.Message); }
            sb.AppendLine("== Disks ==");
            try { foreach (var d in Disks.List()) sb.AppendLine($"{d.Number} | {d.Name} | {d.Health} | {DiskHealthPage.Describe(d, 0, 0)}"); }
            catch (Exception e) { sb.AppendLine("ERROR " + e.Message); }
            sb.AppendLine("== Installed apps ==");
            foreach (var a in InstalledApps.List())
            {
                var (file, cmdArgs) = InstalledApps.SplitCommand(a.UninstallCommand);
                sb.AppendLine($"{a.Name} | {UninstallerPage.Describe(a)} | {Report.Fmt(a.Size)} | {file} :: {cmdArgs}");
            }
            sb.AppendLine("== Running apps (gaming mode list) ==");
            foreach (var r in GamingMode.Running().OrderByDescending(r => r.Ram)) sb.AppendLine($"{r.Name} | {r.Count}x | {Report.Fmt(r.Ram)} | {r.Path}");
            File.WriteAllText(listPath, sb.ToString());
            return 0;
        }

        // LightningTune.exe --recycle file : sends one file to the Recycle Bin (dev check)
        if (args.Length >= 2 && args[0] == "--recycle") return RecycleBin.Send(args[1]) ? 0 : 1;

        // LightningTune.exe --only-copy-test : 0 = it was the only copy, 1 = another copy runs and was told to show (self-test)
        if (args.Length >= 1 && args[0] == "--only-copy-test") { bool only = OnlyCopy(false); LetGo(); return only ? 0 : 1; }

        // LightningTune.exe --idle 30 : does nothing for N seconds (self-test target for gaming mode)
        if (args.Length >= 2 && args[0] == "--idle" && int.TryParse(args[1], out var idleSec)) { Thread.Sleep(idleSec * 1000); return 0; }

        // LightningTune.exe --bigfiles D: out.txt : read-only, lists the biggest files on a drive and how long it took
        if (args.Length >= 3 && args[0] == "--bigfiles")
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long seen = 0;
            var found = BigFiles.Scan(args[1].TrimEnd('\\') + "\\", n => seen = n);
            var sb = new System.Text.StringBuilder($"{found.Count} files, looked at {seen:N0} in {sw.Elapsed.TotalSeconds:F1}s\r\n");
            foreach (var f in found) sb.AppendLine($"{Report.Fmt(f.Size)} | {f.Kind} | {f.Modified:yyyy-MM-dd} | {f.Path}");
            File.WriteAllText(args[2], sb.ToString());
            return 0;
        }

        // LightningTune.exe --selftest out.txt : checks the safety rules on a throwaway sandbox
        if (Arg("--selftest") is { } testPath)
        {
            var (ok, text) = SelfTest.Run();
            File.WriteAllText(testPath, text);
            return ok ? 0 : 1;
        }

        // Scheduled task entry point: cleans the ticked junk quietly, logs to %APPDATA%\PcTuneUp\autoclean.log
        if (args.Length >= 1 && args[0] == "--autoclean") return AutoClean.Run();

        // LightningTune.exe --make-icon app.ico preview.png : draws the app icon (dev)
        if (args.Length >= 3 && args[0] == "--make-icon") { Logo.WriteIco(args[1]); Logo.WritePreview(args[2]); return 0; }

        // LightningTune.exe --update-now : what the Update now button does, without the window (dev testing)
        if (args.Length >= 1 && args[0] == "--update-now")
        {
            var rel = Updater.CheckAsync().GetAwaiter().GetResult();
            if (rel == null) return 2;
            Updater.Install(Updater.DownloadAsync(rel).GetAwaiter().GetResult());
            return 0;
        }

        // LightningTune.exe --update-test x out.txt : check, download and verify only (installs nothing)
        if (args.Length >= 3 && args[0] == "--update-test")
        {
            var log = new System.Text.StringBuilder($"current {Updater.CurrentText}\n");
            try
            {
                var rel = Updater.CheckAsync().GetAwaiter().GetResult();
                if (rel == null) log.AppendLine("You have the latest update");
                else
                {
                    log.AppendLine($"New update available: {rel.Tag} ({rel.Size} bytes, sha256 {(rel.Sha256 != null ? "given" : "missing")})");
                    var file = Updater.DownloadAsync(rel).GetAwaiter().GetResult();
                    log.AppendLine("downloaded and verified: " + file);
                }
            }
            catch (Exception e) { log.AppendLine("ERROR " + e.Message); }
            File.WriteAllText(args[2], log.ToString());
            return 0;
        }

        bool atStartup = args.Length >= 1 && args[0] == "--startup";
        string? shot = Arg("--screenshot") ?? Arg("--screenshot-dialog");

        bool waitForOld = args.Length >= 1 && args[0] is "--relaunch" or "--updated" or "--update-failed";
        if (shot == null && !OnlyCopy(waitForOld)) return 0;   // already running: it shows itself

        // "Always run as admin": relaunch elevated. Skipped at Windows startup so you don't get a prompt every login.
        if (AppSettings.Current.AlwaysAdmin && !Util.IsAdmin && !atStartup && shot == null)
        {
            LetGo();
            if (Util.RelaunchAsAdmin("--relaunch")) return 0;
            OnlyCopy(false);   // said no to admin: carry on as this copy
        }

        Program.JustUpdated = args.Length >= 1 && args[0] == "--updated";
        Program.StartNote = args.Length >= 1 && args[0] == "--updated" ? $"Updated to {Updater.CurrentText}"
            : args.Length >= 1 && args[0] == "--update-failed" ? $"Update didn't go through, still on {Updater.CurrentText}" : null;
        PcTuneUp.Theme.Apply(Themes.ByName(Environment.GetEnvironmentVariable("PCTUNEUP_THEME") ?? AppSettings.Current.Theme));   // env var: screenshots only
        ApplicationConfiguration.Initialize();
        int tab = args.Length >= 3 && int.TryParse(args[2], out var t) ? t : 0;
        Application.Run(new MainForm(shot, tab, Arg("--screenshot-dialog") != null, atStartup, atStartup && AppSettings.Current.StartInTray && shot == null));
        return 0;
    }
}

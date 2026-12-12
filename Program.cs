namespace PcTuneUp;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string flag) => args.Length >= 2 && args[0] == flag ? args[1] : null;

        // PcTuneUp.exe --report out.txt : scan only, write sizes, delete nothing
        if (Arg("--report") is { } reportPath)
        {
            var items = Catalog.Discover(AppSettings.Current);
            foreach (var it in items) { it.LastSize = it.Measure(); it.LastBlocker = it.RunningBlocker(); }
            File.WriteAllText(reportPath, Report.Build(items, null));
            return 0;
        }

        // PcTuneUp.exe --list out.txt : read-only dump of startup apps, broken shortcuts, updates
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
            File.WriteAllText(listPath, sb.ToString());
            return 0;
        }

        // PcTuneUp.exe --selftest out.txt : checks the safety rules on a throwaway sandbox
        if (Arg("--selftest") is { } testPath)
        {
            var (ok, text) = SelfTest.Run();
            File.WriteAllText(testPath, text);
            return ok ? 0 : 1;
        }

        // Scheduled task entry point: cleans the ticked junk quietly, logs to %APPDATA%\PcTuneUp\autoclean.log
        if (args.Length >= 1 && args[0] == "--autoclean") return AutoClean.Run();

        bool atStartup = args.Length >= 1 && args[0] == "--startup";
        string? shot = Arg("--screenshot") ?? Arg("--screenshot-dialog");

        // "Always run as admin": relaunch elevated. Skipped at Windows startup so you don't get a prompt every login.
        if (AppSettings.Current.AlwaysAdmin && !Util.IsAdmin && !atStartup && shot == null && Util.RelaunchAsAdmin())
            return 0;

        ApplicationConfiguration.Initialize();
        int tab = args.Length >= 3 && int.TryParse(args[2], out var t) ? t : 0;
        Application.Run(new MainForm(shot, tab, Arg("--screenshot-dialog") != null, atStartup));
        return 0;
    }
}

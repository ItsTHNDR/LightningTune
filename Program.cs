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
            var items = Targets.All();
            foreach (var it in items) { it.LastSize = it.Measure(); it.LastBlocker = it.RunningBlocker(); }
            File.WriteAllText(reportPath, Report.Build(items, null));
            return 0;
        }

        // PcTuneUp.exe --selftest out.txt : checks the safety rules on a throwaway sandbox
        if (Arg("--selftest") is { } testPath)
        {
            var (ok, text) = SelfTest.Run();
            File.WriteAllText(testPath, text);
            return ok ? 0 : 1;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(Arg("--screenshot") ?? Arg("--screenshot-dialog"), Arg("--screenshot-dialog") != null));
        return 0;
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace PcTuneUp;

/// <summary>Score ring on the Home tab.</summary>
public sealed class ScoreCard : PaintedControl
{
    public int? Score { get; set; }
    public string Label { get; set; } = "";
    public string Line { get; set; } = "";

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var card = new RectangleF(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, Theme.Card, card, this.S(14));

        int pad = this.S(20), d = Height - pad * 2;
        var ring = new RectangleF(pad, pad, d, d);
        float w = this.S(10);
        var inner = RectangleF.Inflate(ring, -w / 2, -w / 2);
        using (var track = new Pen(Theme.Track, w)) g.DrawEllipse(track, inner);
        var color = Score is not { } s ? Theme.TextMuted : s >= 75 ? Theme.Good : s >= 50 ? Theme.Warning : Theme.Critical;
        if (Score is { } sc && sc > 0)
            using (var arc = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(arc, inner, -90, 360f * sc / 100);
        Theme.Text(g, Score?.ToString() ?? "...", Theme.Hero, Theme.TextPrimary, Rectangle.Round(ring),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        int x = (int)ring.Right + this.S(24);
        Theme.Text(g, Label, Theme.Title, Theme.TextPrimary, new Rectangle(x, Height / 2 - this.S(34), Width - x - pad, this.S(34)), TextFormatFlags.Bottom);
        Theme.Text(g, Line, Theme.Body, Theme.TextSecondary, new Rectangle(x, Height / 2 + this.S(4), Width - x - pad, this.S(24)), TextFormatFlags.Top);
    }
}

/// <summary>Home: one health score out of 100 built from the other tabs. Click a line to jump to that tab.</summary>
public sealed class HomePage : Page
{
    readonly ScoreCard card = new();
    public List<Page> Others { get; set; } = [];
    public event Action<Page>? GoTo;
    public override string Title => "Home";
    protected override int TopHeight => this.S(140);

    public HomePage()
    {
        SetTop(card);
        List.Mode = RowMode.Plain;
        List.Clickable = true;
        List.Clicked += r => { if (r.Tag is Page p) GoTo?.Invoke(p); };
        List.EmptyText = "Checking your PC...";
        AddButton("Recheck all", true, RecheckAll);
        Subtitle = "How your PC is doing";
        HeroValue = "...";
        HeroLabel = "checking your PC";
    }

    public override Task RefreshAsync() { Recalc(); return Task.CompletedTask; }

    public void Recalc()
    {
        var checks = Others.Select(p => (Page: p, Check: p.CheckHealth())).Where(x => x.Check != null).Select(x => (x.Page, Check: x.Check!)).ToList();
        List.Rows = checks.Select(x => new Row
        {
            Tag = x.Page, Title = x.Check.Name, Sub = x.Check.Ready ? x.Check.Detail : "Checking...", Pending = !x.Check.Ready,
            Right = x.Check.Level switch { 0 => "Good", 1 => "Fix", _ => "Fix now" },
            RightColor = x.Check.Level switch { 0 => Theme.Good, 1 => Theme.Warning, _ => Theme.Critical },
        }).ToList();
        bool ready = checks.Count > 0 && checks.All(x => x.Check.Ready);
        int score = HealthScore.Score(checks.Select(x => x.Check));
        int fixes = checks.Count(x => x.Check.Level > 0);
        card.Score = ready ? score : null;
        card.Label = ready ? HealthScore.Label(score) : "Checking your PC";
        card.Line = !ready ? "Hang on, looking at junk, apps, drivers and disks..."
            : fixes == 0 ? "Nothing to fix. Nice."
            : $"{fixes} thing{(fixes == 1 ? "" : "s")} to fix, click one below to jump there";
        HeroValue = ready ? score.ToString() : "...";
        HeroLabel = ready ? "health score out of 100" : "checking your PC";
        card.Invalidate();
        List.Invalidate();
        RaiseChanged();
    }

    async Task RecheckAll()
    {
        SetBusy(true);
        Status.Text = "Rechecking everything...";
        var tasks = Others.Where(p => p.CheckHealth() != null).Select(p => p.RefreshAsync()).ToList();
        Recalc();
        await Task.WhenAll(tasks);
        Status.Text = "";
        SetBusy(false);
        Recalc();
    }
}

/// <summary>Biggest files on a drive you pick. Removing sends them to the Recycle Bin.</summary>
public sealed class BigFilesPage : Page
{
    readonly DriveStrip drives = new() { Pickable = true };
    string drive;
    CancellationTokenSource? cts;
    List<BigFile> files = [];
    long seen;

    public override string Title => "Big Files";
    public override bool LoadOnStart => false;

    public BigFilesPage()
    {
        SetTop(drives);
        List.ShowBars = true;
        List.EmptyText = "Open this tab to scan";
        AddSort();
        AddButton("Show in folder", false, ShowInFolder);
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Delete selected", true, DeleteAsync);
        drives.Reload();
        var saved = AppSettings.Current.BigFilesDrive;
        drive = saved != null && drives.Names.Contains(saved, StringComparer.OrdinalIgnoreCase) ? saved
            : Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        drives.Selected = drive;
        drives.Picked += d =>
        {
            drive = d;
            drives.Selected = d;
            AppSettings.Current.BigFilesDrive = d;
            AppSettings.Current.Save();
            _ = RefreshAsync();
        };
        Subtitle = "Biggest files on the drive you pick. Files in the same folder are grouped";
        HeroValue = "...";
        HeroLabel = "pick a drive";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Size", (a, b) => F(b).Size.CompareTo(F(a).Size)),
        ("Name", ByTitle),
        ("Oldest", (a, b) => F(a).Modified.CompareTo(F(b).Modified)),
        ("Type", (a, b) => string.Compare(K(a), K(b), StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : F(b).Size.CompareTo(F(a).Size)),
    ];

    static BigFile F(Row r) => (BigFile)r.Tag!;
    static string K(Row r) => r.Children != null ? "Folder" : F(r).Kind;
    /// <summary>Every file row, inside folder groups too.</summary>
    IEnumerable<Row> FileRows() => List.Rows.SelectMany(r => r.Children ?? [r]);

    void UpdateHero()
    {
        var all = FileRows().ToList();
        HeroValue = Report.Fmt(all.Where(r => r.Selected).Sum(r => F(r).Size));
        HeroLabel = $"selected, {Report.Fmt(all.Sum(r => F(r).Size))} in {all.Count} big files on {drive}";
    }

    /// <summary>Builds the rows: files that share a folder go in one group you can open.</summary>
    void ShowFiles(ISet<string>? open = null)
    {
        var groups = BigFiles.Group(files);
        long max = Math.Max(1, groups.Count > 0 ? groups.Max(x => x.Files.Sum(f => f.Size)) : 1);
        Row FileRow(BigFile f, bool inGroup) => new()
        {
            Tag = f, Title = Path.GetFileName(f.Path), Right = Report.Fmt(f.Size), Bar = (float)f.Size / max,
            Sub = $"{f.Kind}  ·  {f.Modified:MMM d, yyyy}" + (inGroup ? "" : $"  ·  {Path.GetDirectoryName(f.Path)}"),
        };
        List.Rows = groups.Select(x =>
        {
            if (x.Folder == null) return FileRow(x.Files[0], false);
            long total = x.Files.Sum(f => f.Size);
            return new Row
            {
                Tag = new BigFile(x.Folder, total, x.Files.Max(f => f.Modified)),
                Title = Path.GetFileName(x.Folder) is { Length: > 0 } n ? n : x.Folder,
                Sub = $"{x.Files.Count} files  ·  {x.Folder}", Right = Report.Fmt(total), Bar = (float)total / max,
                Children = x.Files.Select(f => FileRow(f, true)).ToList(),
                Expanded = open?.Contains(x.Folder) == true,
            };
        }).ToList();
    }

    public override void ShotPrep(string arg)
    {
        if (arg == "expand" && List.Rows.FirstOrDefault(r => r.Children != null) is { } g) { g.Expanded = true; List.Invalidate(); }
    }

    protected override void OnSelectionChanged() { if (!Busy) UpdateHero(); base.OnSelectionChanged(); }

    public override async Task RefreshAsync()
    {
        cts?.Cancel();
        var my = cts = new CancellationTokenSource();
        SetBusy(true);
        drives.Reload();
        drives.Enabled = true;   // you can switch drive mid-scan
        List.Rows = [];
        List.EmptyText = $"Scanning {drive}... (big drives take a minute)";
        HeroValue = "...";
        HeroLabel = $"scanning {drive}";
        Status.Text = $"Scanning {drive}...";
        RaiseChanged();
        string? error = null;
        try
        {
            files = await Task.Run(() => BigFiles.Scan(drive + "\\", n =>
            {
                seen = n;
                if (IsHandleCreated) BeginInvoke(() => { if (my == cts) Status.Text = $"Looked at {n:N0} files..."; });
            }, my.Token));
        }
        catch (OperationCanceledException) { return; }   // a newer scan took over
        catch (Exception e) { files = []; error = "Couldn't scan: " + e.Message; }
        if (my != cts) return;

        ShowFiles();
        List.EmptyText = error ?? $"No files over {Report.Fmt(BigFiles.MinSize)} on {drive}";
        List.ScrollToTop();
        Status.Text = error ?? $"Looked at {seen:N0} files on {drive}";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    Task ShowInFolder()
    {
        var row = FileRows().FirstOrDefault(r => r.Selected);
        if (row == null) { Status.Text = "Tick a file first"; return Task.CompletedTask; }
        try { Process.Start("explorer.exe", $"/select,\"{F(row).Path}\"")?.Dispose(); } catch { }
        return Task.CompletedTask;
    }

    /// <summary>"Delete" sends the files to the Recycle Bin, so a wrong click can still be undone.</summary>
    async Task DeleteAsync()
    {
        var picked = FileRows().Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        long total = picked.Sum(r => F(r).Size);
        using (var dlg = new ConfirmDialog($"Delete {Report.Fmt(total)}?",
                   $"Sends {picked.Count} file{(picked.Count == 1 ? "" : "s")} to the Recycle Bin, so you can still get them back. The space frees up when you empty the bin.",
                   null, "Delete"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        var owner = FindForm()?.Handle ?? IntPtr.Zero;
        Log($"--- Big files {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        long done = 0;
        int ok = 0;
        foreach (var row in picked)
        {
            var f = F(row);
            row.Pending = true;
            List.Invalidate();
            Status.Text = $"Deleting {Path.GetFileName(f.Path)}...";
            bool sent = await Util.OnSta(() => RecycleBin.Send(f.Path, owner));
            row.Pending = false;
            if (sent) { ok++; done += f.Size; Log($"Deleted {f.Path} ({Report.Fmt(f.Size)}), it's in the Recycle Bin"); }
            else { row.Warn = "Couldn't delete it, it may be open"; Log($"Couldn't delete {f.Path}"); }
        }
        // Rebuild without the deleted files, keeping open folders and the ticks on files that stayed
        var open = List.Rows.Where(r => r.Expanded).Select(r => F(r).Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stillTicked = FileRows().Where(r => r.Selected).Select(r => F(r).Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warned = FileRows().Where(r => r.Warn != null).ToDictionary(r => F(r).Path, r => r.Warn, StringComparer.OrdinalIgnoreCase);
        files = files.Where(x => File.Exists(x.Path)).ToList();
        ShowFiles(open);
        foreach (var r in FileRows())
        {
            r.Selected = stillTicked.Contains(F(r).Path);
            r.Warn = warned.GetValueOrDefault(F(r).Path);
        }
        foreach (var g in List.Rows.Where(r => r.Children != null)) g.Selected = g.Children!.All(c => c.Selected);
        AutoSort();
        Status.Text = $"Deleted {ok} of {picked.Count}. They're in the Recycle Bin, empty it to get the space back.";
        Badge = ok > 0 ? $"Deleted {Report.Fmt(done)}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

/// <summary>Installed desktop apps with size and install date. Uninstalls through each app's own uninstaller.</summary>
public sealed class UninstallerPage : Page
{
    readonly SearchBox search = new() { Placeholder = "Search your apps, typos are fine" };
    List<Row> all = [];
    public override string Title => "Uninstaller";
    protected override int TopHeight => this.S(46);

    public UninstallerPage()
    {
        SetTop(search);
        search.Changed += _ => ApplySearch();
        List.ShowBars = true;
        List.EmptyText = "Loading your apps...";
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Uninstall selected", true, UninstallAsync);
        Subtitle = "Apps installed on this PC";
    }

    /// <summary>Shows the apps whose name matches the search, best match first. Ticks stay when the search changes.</summary>
    void ApplySearch()
    {
        var q = search.Box.Text.Trim();
        if (q.Length == 0) { List.Rows = all.ToList(); ApplySort(); }
        else List.Rows = all.Select(r => (Row: r, Score: Fuzzy.Score(q, r.Title))).Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score).ThenBy(x => x.Row.Title, StringComparer.OrdinalIgnoreCase).Select(x => x.Row).ToList();
        List.EmptyText = q.Length > 0 && all.Count > 0 ? $"No apps match \"{q}\"" : "No apps found";
        List.ScrollToTop();
        UpdateHero();
        RaiseChanged();
    }

    public override void ShotPrep(string arg) => search.Box.Text = arg;

    static InstalledApp A(Row r) => (InstalledApp)r.Tag!;

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Size", (a, b) => A(b).Size.CompareTo(A(a).Size) is var c and not 0 ? c : ByTitle(a, b)),
        ("Name", ByTitle),
        ("Newest", (a, b) => Nullable.Compare(A(b).Installed, A(a).Installed) is var c and not 0 ? c : ByTitle(a, b)),
        ("Oldest", (a, b) => (A(a).Installed ?? DateTime.MaxValue).CompareTo(A(b).Installed ?? DateTime.MaxValue) is var c and not 0 ? c : ByTitle(a, b)),
        ("Publisher", (a, b) => string.Compare(A(a).Publisher, A(b).Publisher, StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : ByTitle(a, b)),
    ];

    void UpdateHero()
    {
        int sel = all.Count(r => r.Selected);
        bool searching = search.Box.Text.Trim().Length > 0;
        HeroValue = (searching ? List.Rows.Count : all.Count).ToString();
        HeroLabel = searching ? $"of {all.Count} apps match" + (sel > 0 ? $", {sel} selected" : "")
            : sel > 0 ? $"apps installed, {sel} selected" : $"apps installed, {Report.Fmt(all.Sum(r => A(r).Size))}";
    }

    protected override void OnSelectionChanged() { UpdateHero(); base.OnSelectionChanged(); }

    public static string Describe(InstalledApp a) => string.Join("  ·  ", new[]
    {
        a.Publisher, a.Version.Length > 0 ? "v" + a.Version.TrimStart('v', 'V') : "", a.Installed is { } d ? "Installed " + d.ToString("MMM d, yyyy") : "",
    }.Where(s => s.Length > 0));

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading installed apps...";
        var apps = await Task.Run(InstalledApps.List);
        long max = Math.Max(1, apps.Count > 0 ? apps.Max(a => a.Size) : 1);
        var ticked = all.Where(r => r.Selected).Select(r => A(r).KeyName).ToHashSet();
        all = apps.Select(a => new Row
        {
            Tag = a, Title = a.Name, Sub = Describe(a), Selected = ticked.Contains(a.KeyName),
            Right = a.Size > 0 ? Report.Fmt(a.Size) : "", Bar = a.Size > 0 ? (float)a.Size / max : 0,
        }).ToList();
        Status.Text = "";
        ApplySearch();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    async Task UninstallAsync()
    {
        var picked = all.Where(r => r.Selected).ToList();   // ticks hidden by the search count too, the dialog names them
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        var names = picked.Select(r => r.Title).ToList();
        using (var dlg = new ConfirmDialog($"Uninstall {picked.Count} app{(picked.Count == 1 ? "" : "s")}?",
                   $"{string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" and {names.Count - 3} more" : "")}. Each one's own uninstaller opens, one at a time.", null, "Uninstall"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Log($"--- Uninstall {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        int ok = 0;
        foreach (var row in picked)
        {
            var a = A(row);
            row.Pending = true;
            row.Warn = null;
            List.Invalidate();
            Status.Text = $"Uninstalling {a.Name}... finish its uninstaller window";
            var why = await InstalledApps.UninstallAsync(a);
            row.Pending = false;
            if (why == null) { ok++; Log($"{a.Name}: uninstalled"); }
            else { row.Warn = "Not uninstalled, " + why; Log($"{a.Name}: {why}"); }
            List.Invalidate();
        }
        foreach (var row in picked) row.Selected = false;
        SetBusy(false);
        await RefreshAsync();
        Status.Text = $"Uninstalled {ok} of {picked.Count}";
        Badge = ok > 0 ? $"Uninstalled {ok} app{(ok == 1 ? "" : "s")}" : null;
        RaiseChanged();
    }
}

/// <summary>Pick apps to close while you play; Stop opens them again.</summary>
public sealed class GamingPage : Page
{
    readonly FlatButton toggle;
    public override string Title => "Gaming Mode";
    static AppSettings S => AppSettings.Current;

    public GamingPage()
    {
        List.EmptyText = "Looking at what's running...";
        List.Toggled += OnToggled;
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        toggle = AddButton("Start gaming mode", true, ToggleAsync);
        Subtitle = "Tick the apps to put to sleep while you play. Stop wakes them up";
        SyncButton();
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Memory", (a, b) => Ram(b).CompareTo(Ram(a))),
        ("Enabled", (a, b) => b.Selected.CompareTo(a.Selected) is var c and not 0 ? c : Ram(b).CompareTo(Ram(a))),
        ("Name", ByTitle),
    ];

    readonly Dictionary<string, long> ram = new(StringComparer.OrdinalIgnoreCase);
    long Ram(Row r) => ram.TryGetValue((string)r.Tag!, out var v) ? v : 0;

    static int Asleep => S.GamingSlept.Select(s => s.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() + S.GamingClosed.Count;
    static bool IsAsleep(string path) => S.GamingOn && S.GamingSlept.Any(s => s.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    void SyncButton()
    {
        toggle.Text = S.GamingOn ? "Stop gaming mode" : "Start gaming mode";
        toggle.Size = toggle.Measure();
        toggle.Invalidate();
        int picked = S.GamingApps.Count;
        HeroValue = S.GamingOn ? "On" : "Off";
        HeroLabel = S.GamingOn ? $"gaming mode, {Asleep} app{(Asleep == 1 ? "" : "s")} asleep"
            : $"gaming mode, {picked} app{(picked == 1 ? "" : "s")} picked";
        PerformLayout();
    }

    void OnToggled(Row row)
    {
        var path = (string)row.Tag!;
        S.GamingApps.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (row.Selected) S.GamingApps.Add(path);
        S.Save();
        SyncButton();
        RaiseChanged();
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Looking at what's running...";
        var running = await Task.Run(GamingMode.Running);
        ram.Clear();
        foreach (var r in running) ram[r.Path] = r.Ram;
        var rows = running.Select(r => new Row
        {
            Tag = r.Path, Title = r.Name, Right = Report.Fmt(r.Ram),
            Sub = $"{(IsAsleep(r.Path) ? "Asleep" : r.Count > 1 ? $"{r.Count} running" : "Running")}  ·  {r.Path}",
            Selected = S.GamingApps.Contains(r.Path, StringComparer.OrdinalIgnoreCase),
        }).ToList();
        // Picked apps that aren't running right now still show, so your list stays put
        foreach (var p in S.GamingApps.Where(p => !ram.ContainsKey(p)))
            rows.Add(new Row
            {
                Tag = p, Title = GamingMode.NameOf(p), Selected = true, Right = "",
                Sub = (S.GamingOn && S.GamingClosed.Contains(p, StringComparer.OrdinalIgnoreCase) ? "Closed by gaming mode" : "Not running") + "  ·  " + p,
            });
        List.Rows = rows;
        List.EmptyText = "No apps running";
        Status.Text = "";
        AutoSort();
        SetBusy(false);
        SyncButton();
        RaiseChanged();
    }

    async Task ToggleAsync()
    {
        if (S.GamingOn) { await StopAsync(); return; }
        var picked = S.GamingApps.Where(p => ram.ContainsKey(p)).ToList();
        if (S.GamingApps.Count == 0) { Status.Text = "Tick the apps to put to sleep first"; return; }
        if (picked.Count == 0) { Status.Text = "None of your picked apps are running"; return; }
        var names = picked.Select(GamingMode.NameOf).ToList();
        using (var dlg = new ConfirmDialog($"Put {picked.Count} app{(picked.Count == 1 ? "" : "s")} to sleep?",
                   $"{string.Join(", ", names.Take(4))}{(names.Count > 4 ? $" and {names.Count - 4} more" : "")}. They freeze and give their memory to your game. Stop wakes them right where they were.",
                   null, "Start"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Status.Text = "Putting apps to sleep...";
        long freed = picked.Sum(p => ram[p]);
        var (slept, failed) = await Task.Run(() => GamingMode.Sleep(picked));
        int n = slept.Select(s => s.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        S.GamingOn = true;
        S.GamingSlept = slept;
        S.GamingClosed = [];
        S.Save();
        Log($"Gaming mode on, {n} app{(n == 1 ? "" : "s")} asleep (about {Report.Fmt(freed)} of memory)");
        foreach (var f in failed) Log($"{f} couldn't be put to sleep" + (Util.IsAdmin ? "" : ", it may need Run as admin"));
        Badge = $"Gaming mode on, about {Report.Fmt(freed)} memory freed";
        SetBusy(false);
        await RefreshAsync();
        Status.Text = failed.Count > 0 ? $"{string.Join(", ", failed)} couldn't sleep, see the log" : "Have fun. Hit Stop gaming mode when you're done";
        RaiseChanged();
    }

    async Task StopAsync()
    {
        SetBusy(true);
        Status.Text = "Waking your apps...";
        int n = await Task.Run(WakeAll);
        Log($"Gaming mode off, woke {n} app{(n == 1 ? "" : "s")}");
        Badge = null;
        SetBusy(false);
        await RefreshAsync();
        Status.Text = $"Gaming mode off, woke {n} app{(n == 1 ? "" : "s")}";
        RaiseChanged();
    }

    /// <summary>Wakes everything gaming mode put to sleep (and reopens apps older versions closed). Also runs when LightningTune closes.</summary>
    public static int WakeAll()
    {
        if (!S.GamingOn) return 0;
        int n = GamingMode.Wake(S.GamingSlept) + GamingMode.Relaunch(S.GamingClosed);
        S.GamingOn = false;
        S.GamingSlept = [];
        S.GamingClosed = [];
        S.Save();
        return n;
    }
}

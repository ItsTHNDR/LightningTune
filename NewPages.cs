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
        AddButton("Recycle selected", true, RecycleAsync);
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
        Subtitle = "Biggest files on the drive you pick. Check before you recycle";
        HeroValue = "...";
        HeroLabel = "pick a drive";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Size", (a, b) => F(b).Size.CompareTo(F(a).Size)),
        ("Name", ByTitle),
        ("Oldest", (a, b) => F(a).Modified.CompareTo(F(b).Modified)),
        ("Type", (a, b) => string.Compare(F(a).Kind, F(b).Kind, StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : F(b).Size.CompareTo(F(a).Size)),
    ];

    static BigFile F(Row r) => (BigFile)r.Tag!;

    void UpdateHero()
    {
        long sel = List.Rows.Where(r => r.Selected).Sum(r => F(r).Size);
        long all = List.Rows.Sum(r => F(r).Size);
        HeroValue = Report.Fmt(sel);
        HeroLabel = $"selected, {Report.Fmt(all)} in {List.Rows.Count} big files on {drive}";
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

        long max = files.Count > 0 ? files[0].Size : 1;
        List.Rows = files.Select(f => new Row
        {
            Tag = f, Title = Path.GetFileName(f.Path),
            Sub = $"{f.Kind}  ·  {f.Modified:MMM d, yyyy}  ·  {Path.GetDirectoryName(f.Path)}",
            Right = Report.Fmt(f.Size), Bar = (float)f.Size / max,
        }).ToList();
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
        var row = List.Rows.FirstOrDefault(r => r.Selected);
        if (row == null) { Status.Text = "Tick a file first"; return Task.CompletedTask; }
        try { Process.Start("explorer.exe", $"/select,\"{F(row).Path}\"")?.Dispose(); } catch { }
        return Task.CompletedTask;
    }

    async Task RecycleAsync()
    {
        var picked = List.Rows.Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        long total = picked.Sum(r => F(r).Size);
        using (var dlg = new ConfirmDialog($"Recycle {Report.Fmt(total)}?",
                   $"Sends {picked.Count} file{(picked.Count == 1 ? "" : "s")} to the Recycle Bin, so you can still get them back. The space frees up when you empty the bin.",
                   null, "Recycle"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        var owner = FindForm()?.Handle ?? IntPtr.Zero;
        Log($"--- Big files {DateTime.Now:yyyy-MM-dd HH:mm} ---");
        long done = 0;
        int ok = 0;
        foreach (var row in picked)
        {
            var f = F(row);
            row.Pending = true;
            List.Invalidate();
            Status.Text = $"Recycling {Path.GetFileName(f.Path)}...";
            bool sent = await Util.OnSta(() => RecycleBin.Send(f.Path, owner));
            row.Pending = false;
            if (sent) { ok++; done += f.Size; Log($"Recycled {f.Path} ({Report.Fmt(f.Size)})"); }
            else { row.Warn = "Couldn't recycle it, it may be open"; Log($"Couldn't recycle {f.Path}"); }
        }
        List.Rows = List.Rows.Where(r => !(r.Selected && !File.Exists(F(r).Path))).ToList();
        Status.Text = $"Recycled {ok} of {picked.Count}. Empty the Recycle Bin to get the space back.";
        Badge = ok > 0 ? $"Recycled {Report.Fmt(done)}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

/// <summary>Installed desktop apps with size and install date. Uninstalls through each app's own uninstaller.</summary>
public sealed class UninstallerPage : Page
{
    public override string Title => "Uninstaller";

    public UninstallerPage()
    {
        List.ShowBars = true;
        List.EmptyText = "Loading your apps...";
        AddSort();
        AddButton("Refresh", false, RefreshAsync);
        AddButton("Uninstall selected", true, UninstallAsync);
        Subtitle = "Apps installed on this PC";
    }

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
        int sel = List.Rows.Count(r => r.Selected);
        HeroValue = List.Rows.Count.ToString();
        HeroLabel = sel > 0 ? $"apps installed, {sel} selected" : $"apps installed, {Report.Fmt(List.Rows.Sum(r => A(r).Size))}";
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
        List.Rows = apps.Select(a => new Row
        {
            Tag = a, Title = a.Name, Sub = Describe(a),
            Right = a.Size > 0 ? Report.Fmt(a.Size) : "", Bar = a.Size > 0 ? (float)a.Size / max : 0,
        }).ToList();
        List.EmptyText = "No apps found";
        Status.Text = "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    async Task UninstallAsync()
    {
        var picked = List.Rows.Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        using (var dlg = new ConfirmDialog($"Uninstall {picked.Count} app{(picked.Count == 1 ? "" : "s")}?",
                   "Each app's own uninstaller opens, one at a time. Follow its steps, some ask for admin.", null, "Uninstall"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Log($"--- Uninstall {DateTime.Now:yyyy-MM-dd HH:mm} ---");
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
        AddButton("Refresh", false, RefreshAsync);
        toggle = AddButton("Start gaming mode", true, ToggleAsync);
        Subtitle = "Tick the apps to close while you play. Stop opens them again";
        SyncButton();
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Memory", (a, b) => Ram(b).CompareTo(Ram(a))),
        ("Name", ByTitle),
    ];

    readonly Dictionary<string, long> ram = new(StringComparer.OrdinalIgnoreCase);
    long Ram(Row r) => ram.TryGetValue((string)r.Tag!, out var v) ? v : 0;

    void SyncButton()
    {
        toggle.Text = S.GamingOn ? "Stop gaming mode" : "Start gaming mode";
        toggle.Size = toggle.Measure();
        toggle.Invalidate();
        int picked = S.GamingApps.Count;
        HeroValue = S.GamingOn ? "On" : "Off";
        HeroLabel = S.GamingOn ? $"gaming mode, closed {S.GamingClosed.Count} app{(S.GamingClosed.Count == 1 ? "" : "s")}"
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
            Sub = $"{(r.Count > 1 ? $"{r.Count} running" : "Running")}  ·  {r.Path}",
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
        if (S.GamingApps.Count == 0) { Status.Text = "Tick the apps to close first"; return; }
        if (picked.Count == 0) { Status.Text = "None of your picked apps are running"; return; }
        var names = picked.Select(GamingMode.NameOf).ToList();
        using (var dlg = new ConfirmDialog($"Close {picked.Count} app{(picked.Count == 1 ? "" : "s")}?",
                   $"{string.Join(", ", names.Take(4))}{(names.Count > 4 ? $" and {names.Count - 4} more" : "")}. Save your stuff in them first.",
                   null, "Start"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Status.Text = "Closing apps...";
        long freed = picked.Sum(p => ram[p]);
        var (closed, still) = await Task.Run(() => GamingMode.Close(picked));
        S.GamingOn = true;
        S.GamingClosed = closed;
        S.Save();
        Log($"Gaming mode on, closed {closed.Count} app{(closed.Count == 1 ? "" : "s")} (about {Report.Fmt(freed)} of memory)");
        foreach (var n in still) Log($"{n} is still open, it may be asking to save");
        Badge = $"Gaming mode on, about {Report.Fmt(freed)} memory freed";
        SetBusy(false);
        await RefreshAsync();
        Status.Text = still.Count > 0 ? $"{string.Join(", ", still)} didn't close, check if it's asking to save" : "Have fun. Hit Stop gaming mode when you're done";
        RaiseChanged();
    }

    async Task StopAsync()
    {
        SetBusy(true);
        Status.Text = "Opening your apps again...";
        var list = S.GamingClosed.ToList();
        int n = await Task.Run(() => GamingMode.Relaunch(list));
        S.GamingOn = false;
        S.GamingClosed = [];
        S.Save();
        Log($"Gaming mode off, opened {n} app{(n == 1 ? "" : "s")} again");
        Badge = null;
        SetBusy(false);
        await RefreshAsync();
        Status.Text = $"Gaming mode off, opened {n} app{(n == 1 ? "" : "s")} again";
        RaiseChanged();
    }
}

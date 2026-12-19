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

/// <summary>Installed desktop apps with size and install date. Uninstalls through each app's own uninstaller.</summary>
public sealed class UninstallerPage : Page
{
    readonly SearchBox search = new() { Placeholder = "Search your apps" };
    List<Row> all = [];
    public override string Title => "Uninstaller";
    public override string TabName => "Apps";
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


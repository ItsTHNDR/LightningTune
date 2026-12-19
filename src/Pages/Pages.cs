namespace PcTuneUp;

/// <summary>One tab: a row list, a status line and an action row. Drives the header's big number.</summary>
public abstract class Page : PaintedControl
{
    public abstract string Title { get; }
    /// <summary>False = only loads when you open the tab (slow scans like Big Files).</summary>
    public virtual bool LoadOnStart => true;
    /// <summary>This tab's line on the Home health score, or null if it doesn't count.</summary>
    public virtual HealthCheck? CheckHealth() => null;
    protected bool Ready => Loaded && !Busy;
    protected virtual int TopHeight => this.S(64);
    public string HeroValue { get; protected set; } = "";
    public string HeroLabel { get; protected set; } = "";
    public string Subtitle { get; protected set; } = "";
    public string? Badge { get; protected set; }
    public int? Count { get; protected set; }
    public bool Loaded { get; private set; }
    bool busy;
    public virtual bool Busy => busy;
    /// <summary>Name on its tab when it sits inside a TabHost (Startup > Services...).</summary>
    public virtual string TabName => Title;
    /// <summary>Small note next to the tab name, like a count.</summary>
    public virtual string TabNote => "";
    public Action<string> Log { get; set; } = _ => { };
    public event Action? Changed;
    /// <summary>A scan or action on this tab just finished (the app uses it to look for a new release).</summary>
    public event Action? ScanFinished;
    /// <summary>Screenshot helper: puts the tab in a state worth showing (dev only).</summary>
    public virtual void ShotPrep(string arg) { }

    protected readonly RowList List = new();
    protected readonly Label Status = new()
    {
        AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        BackColor = Theme.Window, ForeColor = Theme.TextSecondary, Font = Theme.Body,
    };
    protected readonly List<FlatButton> Buttons = [];   // right-aligned, last one is rightmost
    protected FlatButton? SelectAllBtn;
    protected FlatButton? SortBtn;
    protected Control? TopStrip;

    /// <summary>Sort choices for this tab; the first one is the default.</summary>
    protected virtual List<(string Name, Comparison<Row> Compare)> SortOptions => [];

    string SortName
    {
        get
        {
            var opts = SortOptions;
            return AppSettings.Current.Sorts.TryGetValue(Title, out var s) && opts.Any(o => o.Name == s) ? s : opts[0].Name;
        }
    }

    protected void AddSort()
    {
        SortBtn = new FlatButton { Glyph = Theme.GlyphSort };
        SortBtn.Text = "Sort: " + SortOptions.MaxBy(o => o.Name.Length).Name;
        SortBtn.Size = SortBtn.Measure();          // sized for the longest choice so it never jumps
        SortBtn.Text = "Sort: " + SortName;
        SortBtn.Click += (_, _) =>
        {
            var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Body, ShowCheckMargin = true, ShowImageMargin = false };
            foreach (var (name, _) in SortOptions)
            {
                var item = new ToolStripMenuItem(name) { Checked = name == SortName, Padding = new Padding(0, 4, 0, 4) };
                item.Click += (_, _) =>
                {
                    AppSettings.Current.Sorts[Title] = name;
                    AppSettings.Current.Save();
                    SortBtn.Text = "Sort: " + name;
                    SortBtn.Invalidate();
                    ApplySort();
                };
                menu.Items.Add(item);
            }
            menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
            menu.Show(SortBtn, new Point(0, SortBtn.Height + this.S(4)));
        };
        Controls.Add(SortBtn);
    }

    protected void ApplySort()
    {
        if (SortOptions.Count == 0) return;
        var cmp = SortOptions.First(o => o.Name == SortName).Compare;
        List.Rows = List.Rows.OrderBy(r => r, Comparer<Row>.Create(cmp)).ToList();
        List.Invalidate();
    }

    public void Resort() => ApplySort();

    /// <summary>Called after a refresh: re-sorts if Auto sort is on in Settings.</summary>
    protected void AutoSort() { if (AppSettings.Current.AutoSort) ApplySort(); }

    protected static int ByTitle(Row a, Row b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
    protected static Comparison<Row> SelectedFirst => (a, b) => b.Selected.CompareTo(a.Selected) is var c and not 0 ? c : ByTitle(a, b);

    protected Page()
    {
        Controls.Add(List);
        Controls.Add(Status);
        List.Toggled += _ => OnSelectionChanged();
    }

    protected FlatButton AddButton(string text, bool primary, Func<Task> onClick)
    {
        var b = new FlatButton { Text = text, Primary = primary };
        b.Size = b.Measure();
        b.Click += async (_, _) => { if (!Busy) await onClick(); };
        Buttons.Add(b);
        Controls.Add(b);
        return b;
    }

    protected void AddSelectAll()
    {
        SelectAllBtn = new FlatButton { Text = "Deselect all" };
        SelectAllBtn.Size = SelectAllBtn.Measure();   // sized for the longer label so it never jumps
        SelectAllBtn.Click += (_, _) =>
        {
            if (Busy) return;
            var rows = List.Rows.Where(r => !r.Locked && !r.Pending).ToList();
            bool all = rows.Count > 0 && rows.All(r => r.Selected);
            foreach (var r in rows) r.Selected = !all;
            OnSelectionChanged();
        };
        Controls.Add(SelectAllBtn);
    }

    protected void SetTop(Control c) { TopStrip = c; Controls.Add(c); }

    protected virtual void OnSelectionChanged()
    {
        if (SelectAllBtn != null)
        {
            var rows = List.Rows.Where(r => !r.Locked && !r.Pending).ToList();
            SelectAllBtn.Text = rows.Count > 0 && rows.All(r => r.Selected) ? "Deselect all" : "Select all";
            SelectAllBtn.Enabled = !Busy && rows.Count > 0;
            SelectAllBtn.Invalidate();
        }
        List.Invalidate();
        RaiseChanged();
    }

    protected void RaiseChanged() => Changed?.Invoke();

    protected void RaiseScanFinished() => ScanFinished?.Invoke();

    protected void SetBusy(bool on)
    {
        busy = on;
        foreach (var b in Buttons) b.Enabled = !on;
        List.Frozen = on;   // not Enabled = false: a disabled list can't scroll
        List.Invalidate();
        OnSelectionChanged();
        if (!on) ScanFinished?.Invoke();
    }

    public async Task EnsureLoadedAsync()
    {
        if (Loaded) return;
        Loaded = true;
        await RefreshAsync();
    }

    public abstract Task RefreshAsync();

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int w = Width, h = Height, gap = this.S(16);
        int top = 0;
        if (TopStrip != null) { TopStrip.Bounds = new Rectangle(0, 0, w, TopHeight); top = TopStrip.Bottom + gap; }
        int bh = this.S(40), by = h - bh;
        int x = w;
        for (int i = Buttons.Count - 1; i >= 0; i--)
        {
            x -= Buttons[i].Width;
            Buttons[i].Location = new Point(x, by);
            x -= this.S(10);
        }
        int left = 0;
        if (SelectAllBtn != null) { SelectAllBtn.Location = new Point(left, by); left = SelectAllBtn.Right + this.S(10); }
        if (SortBtn != null) { SortBtn.Location = new Point(left, by); left = SortBtn.Right + this.S(10); }
        left += this.S(4);
        Status.Bounds = new Rectangle(left, by, Math.Max(0, x - left), bh);
        List.Bounds = new Rectangle(0, top, w, Math.Max(0, by - gap - top));
    }
}

public sealed class CleanerPage : Page
{
    List<JunkItem> items = [];
    readonly Dictionary<JunkItem, Row> rows = [];
    bool building, rescanQueued;
    readonly HashSet<string> cleanedNow = [];   // cleaned this session: shown unticked until you tick them again
    readonly SegmentTabs cats = new();
    JunkCategory active = JunkCategory.Disk;

    public override string Title => "Cleaner";
    protected override int TopHeight => this.S(48);

    public CleanerPage()
    {
        SetTop(cats);
        UpdateTabs();
        cats.ActiveChanged += i => ShowCategory((JunkCategory)i);
        List.ShowBars = true;
        List.EmptyText = "Finding junk on this PC...";
        AddSelectAll();
        AddSort();
        AddButton("Copy report", false, () => { Clipboard.SetText(Report.Build(items, null)); Status.Text = "Report copied to clipboard"; return Task.CompletedTask; });
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Clean selected", true, CleanAsync);
        Subtitle = "Junk found on this PC";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Size", (a, b) => ((JunkItem)b.Tag!).LastSize.CompareTo(((JunkItem)a.Tag!).LastSize)),
        ("Name", ByTitle),
    ];

    // Only the open tab (Disk, Browser...) counts and gets cleaned, ticks in other tabs wait for their turn
    long SelectedTotal() => items.Where(i => i.Category == active && i.Selected && i.LastBlocker == null && Allowed(i)).Sum(i => i.LastSize);

    static bool Allowed(JunkItem i) => !i.RequiresAdmin || Util.IsAdmin;
    static string Items(int n) => $"{n} item{(n == 1 ? "" : "s")}";

    protected override void OnSelectionChanged()
    {
        if (!building)
        {
            var s = AppSettings.Current;
            bool changed = false;
            foreach (var (it, r) in rows)
            {
                it.Selected = r.Selected;
                if (cleanedNow.Contains(it.Id)) { if (!it.Selected) continue; cleanedNow.Remove(it.Id); }   // unticked after cleaning: not a new choice to save
                if (Allowed(it) && s.Ticked(it) != it.Selected) { s.CleanerChoices[it.Id] = it.Selected; changed = true; }
            }
            if (changed) s.Save();
        }
        UpdateHero();
        base.OnSelectionChanged();
    }

    void UpdateHero()
    {
        if (items.Count == 0 || items.Any(i => rows[i].Pending)) { HeroValue = "Scanning"; HeroLabel = "checking junk spots..."; return; }
        if (active == JunkCategory.Privacy)
        {
            HeroValue = items.Where(i => i.Category == active && i.Selected).Sum(i => i.LastCount).ToString();
            HeroLabel = "privacy items selected, never auto-cleaned";
            return;
        }
        HeroValue = Report.Fmt(SelectedTotal());
        HeroLabel = $"selected in {active}, {Report.Fmt(items.Where(Allowed).Sum(i => i.LastSize))} found in all";
    }

    public override HealthCheck? CheckHealth()
    {
        {
            long junk = items.Where(Allowed).Sum(i => i.LastSize);
            int pen = HealthScore.JunkPenalty(junk);
            return HealthScore.Level("Junk", pen == 0 ? "Barely any junk" : $"{Report.Fmt(junk)} of junk to clean", pen, Ready);
        }
    }

    /// <summary>Re-detects what's on this PC (new apps, your folders) and rebuilds the rows.</summary>
    void Rebuild()
    {
        building = true;
        var s = AppSettings.Current;
        items = Catalog.Discover(s);
        rows.Clear();
        foreach (var it in items)
        {
            bool allowed = Allowed(it);
            it.Selected = allowed && s.Ticked(it) && !cleanedNow.Contains(it.Id);
            rows[it] = new Row
            {
                Tag = it, Title = it.Name, Sub = it.Note, Selected = it.Selected, Pending = true,
                Locked = !allowed, Warn = allowed ? null : "Needs admin, hit Run as admin to clean this",
            };
        }
        List.Rows = items.Where(i => i.Category == active).Select(i => rows[i]).ToList();
        building = false;
        UpdateTabs();
    }

    /// <summary>Disk / Browser / Driver / Windows tabs, each with how much junk it found. Ticks in every tab get cleaned.</summary>
    void ShowCategory(JunkCategory c)
    {
        active = c;
        List.Rows = items.Where(i => i.Category == c).Select(i => rows[i]).ToList();
        List.EmptyText = items.Count == 0 ? "Finding junk on this PC..." : "Nothing like this on this PC";
        if (Ready) ApplySort();
        List.ScrollToTop();
        OnSelectionChanged();
    }

    void UpdateTabs()
    {
        cats.Items = Enum.GetValues<JunkCategory>().Select(c =>
        {
            var mine = items.Where(i => i.Category == c && Allowed(i)).ToList();
            string note = items.Count == 0 || items.Any(i => i.Category == c && rows[i].Pending) ? ""
                : c == JunkCategory.Privacy ? mine.Sum(i => i.LastCount).ToString() : Report.Fmt(mine.Sum(i => i.LastSize));
            return (c.ToString(), note);
        }).ToList();
        cats.Invalidate();
    }

    public override void ShotPrep(string arg) { if (int.TryParse(arg, out var i)) cats.Select(i); }

    void SyncRows()
    {
        long max = Math.Max(1, items.Max(i => i.LastSize));
        foreach (var (it, r) in rows)
        {
            r.Right = it.ShowsCount ? Items(it.LastCount) : Report.Fmt(it.LastSize);
            r.Bar = it.ShowsCount ? -1 : it.LastSize > 0 ? (float)it.LastSize / max : 0;
            if (r.Locked) continue;
            r.Dim = it.LastBlocker != null;
            r.Warn = it.LastBlocker != null ? $"{AppName(it.LastBlocker)} is open, close it to clean this" : null;
        }
        UpdateTabs();
    }

    static string AppName(string p) => p switch
    {
        "msedge" => "Edge", "chrome" => "Chrome", "AfterFX" => "After Effects", "steam" => "Steam",
        "steamwebhelper" => "Steam", "slack" => "Slack", "Code" => "VS Code", "brave" => "Brave",
        "firefox" => "Firefox", "opera" => "Opera", "vivaldi" => "Vivaldi", "UnrealEditor" => "Unreal Editor", _ => p,
    };

    public override async Task RefreshAsync()
    {
        if (Busy) { rescanQueued = true; return; }
        SetBusy(true);
        Badge = null;
        Status.Text = "Finding junk on this PC...";
        Rebuild();
        UpdateHero();
        RaiseChanged();
        foreach (var it in items)
        {
            Status.Text = $"Scanning {it.Name}...";
            it.LastSize = await Util.OnSta(it.Measure);
            it.LastBlocker = it.RunningBlocker();
            rows[it].Pending = false;
            SyncRows();
            List.Invalidate();
        }
        Subtitle = $"{items.Count} junk spots found on this PC, scanned {Util.Clock(DateTime.Now)}";
        Status.Text = "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
        if (rescanQueued) { rescanQueued = false; await RefreshAsync(); }
    }

    async Task CleanAsync()
    {
        var picked = items.Where(i => i.Category == active && i.Selected && Allowed(i)).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        string? warn = picked.Any(i => i is RecycleBinItem) ? "The Recycle Bin gets emptied for good. No undo." : null;
        using (var dlg = new ConfirmDialog(active == JunkCategory.Privacy ? $"Clear {picked.Count} privacy list{(picked.Count == 1 ? "" : "s")}?" : $"Clean {Report.Fmt(SelectedTotal())}?",
                   $"Deletes junk from {picked.Count} spots. Anything in use gets skipped.", warn))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        var before = Report.FreeSpace();
        long freed = 0;
        Log($"--- Clean {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        foreach (var it in picked) cleanedNow.Add(it.Id);
        foreach (var it in picked)
        {
            Status.Text = $"Cleaning {it.Name}...";
            var r = await Util.OnSta(it.Clean);
            freed += r.FreedBytes;
            Log(r.SkippedReason != null
                ? $"{it.Name}: skipped, {r.SkippedReason}"
                : it.ShowsCount ? $"{it.Name}: cleared {Items(r.Cleared)}"
                : $"{it.Name}: freed {Report.Fmt(r.FreedBytes)}" + (r.FilesInUse > 0 ? $" ({r.FilesInUse} files in use, left alone)" : ""));
        }
        var after = Report.FreeSpace();
        foreach (var (drive, b) in before)
            if (after.TryGetValue(drive, out var a) && a - b >= 1L << 20)
                Log($"{drive} +{Report.Fmt(a - b)} (now {Report.Fmt(a)} free)");
        SetBusy(false);
        await RefreshAsync();
        Badge = $"Freed {Report.Fmt(freed)}";
        Status.Text = "Done, details in the log below";
        RaiseChanged();
    }
}

public sealed class StartupPage : Page
{
    public override string Title => "Startup";
    public override string TabName => "Apps";

    public StartupPage()
    {
        List.Mode = RowMode.Switch;
        List.EmptyText = "Loading startup apps...";
        List.Toggled += OnToggled;
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        Subtitle = "Apps that open when Windows starts";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Enabled", SelectedFirst),
        ("Name", ByTitle),
    ];

    void OnToggled(Row row)
    {
        var e = (StartupEntry)row.Tag!;
        if (StartupManager.SetEnabled(e, row.Selected))
        {
            Log($"{e.Name}: {(row.Selected ? "on" : "off")} at startup");
            Status.Text = $"{e.Name} turned {(row.Selected ? "on" : "off")}. Takes effect next time you sign in.";
        }
        else
        {
            row.Selected = !row.Selected;
            Status.Text = $"Couldn't change {e.Name}. It needs admin.";
        }
        UpdateHero();
        List.Invalidate();
        RaiseChanged();
    }

    public override HealthCheck? CheckHealth()
    {
        {
            int on = List.Rows.Count(r => r.Selected);
            return HealthScore.Level("Startup apps", $"{on} app{(on == 1 ? "" : "s")} start with Windows", HealthScore.StartupPenalty(on), Ready);
        }
    }

    void UpdateHero()
    {
        int on = List.Rows.Count(r => r.Selected);
        HeroValue = on.ToString();
        HeroLabel = $"of {List.Rows.Count} apps start with Windows";
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Loading...";
        var entries = await Util.OnSta(StartupManager.List);
        List.Rows = entries.Select(e =>
        {
            bool locked = e.ForAllUsers && !Util.IsAdmin;
            var path = StartupManager.ProgramPath(e.Command);
            return new Row
            {
                Tag = e, Selected = e.Enabled, Locked = locked, OpenPath = path.Length > 0 ? path : null,
                Title = e.Name.StartsWith("MicrosoftEdgeAutoLaunch") ? "Microsoft Edge" : e.Name,
                Sub = (e.ForAllUsers ? "All users" + (locked ? ", needs admin to change" : "") : "Just you") + "  ·  " + path,
            };
        }).ToList();
        List.EmptyText = "No startup apps found";
        UpdateHero();
        Status.Text = "";
        AutoSort();
        SetBusy(false);
    }
}

public sealed class UpdatesPage : Page
{
    public override string Title => "App Updates";

    public UpdatesPage()
    {
        List.IgnoreClicked += r =>
        {
            var u = (AppUpdate)r.Tag!;
            Ignore.Add(Ignore.Apps, u.Id, u.Name, $"{u.Current} → {u.Available}");
            List.Rows.Remove(r);
            List.Invalidate();
            Log($"{u.Name}: ignored, undo it in Settings > Ignored");
            OnSelectionChanged();
            RaiseChanged();
        };
        Ignore.Changed += () => { if (Ready && !Busy) _ = RefreshAsync(); };
        List.EmptyText = "Checking for updates...";
        AddSelectAll();
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Update selected", true, UpdateAsync);
        Subtitle = "Outdated apps, updated through winget";
        HeroValue = "...";
        HeroLabel = "checking for updates";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Name", ByTitle),
        ("Publisher", (a, b) => string.Compare(((AppUpdate)a.Tag!).Id, ((AppUpdate)b.Tag!).Id, StringComparison.OrdinalIgnoreCase)),
    ];

    string? error;

    public override HealthCheck? CheckHealth()
    {
        {
            int n = List.Rows.Count(r => !r.Dim);
            if (error != null) return new("App updates", "Couldn't check: " + error, 0, 0, Ready);
            return HealthScore.Level("App updates", n == 0 ? "All your apps are up to date" : $"{n} app{(n == 1 ? "" : "s")} can be updated", HealthScore.AppUpdatesPenalty(n), Ready);
        }
    }

    void UpdateHero()
    {
        HeroValue = List.Rows.Count.ToString();
        int sel = List.Rows.Count(r => r.Selected);
        HeroLabel = List.Rows.Count == 0 ? "everything is up to date" : $"updates available, {sel} selected";
        Count = List.Rows.Count > 0 ? List.Rows.Count : null;
    }

    protected override void OnSelectionChanged() { UpdateHero(); base.OnSelectionChanged(); }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        List.Rows = [];
        List.EmptyText = "Checking for updates... (takes a few seconds)";
        HeroValue = "...";
        HeroLabel = "checking for updates";
        Status.Text = "Asking winget...";
        RaiseChanged();
        (var updates, error) = await Task.Run(Winget.ListUpdates);
        List.Rows = updates.Where(u => !Ignore.Has(Ignore.Apps, u.Id)).Select(u => new Row
        {
            Tag = u, Title = u.Name, Sub = u.Id, Right = $"{u.Current}  →  {u.Available}", CanIgnore = true,
        }).ToList();
        List.EmptyText = error ?? "Everything is up to date";
        List.ScrollToTop();
        Status.Text = error ?? "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    async Task UpdateAsync()
    {
        var picked = List.Rows.Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        using (var dlg = new ConfirmDialog($"Update {picked.Count} app{(picked.Count == 1 ? "" : "s")}?",
                   "Close those apps first. If one fails, it tries other ways, some ask for admin or open the app's installer.", null, "Update"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        int ok = 0;
        bool reboot = false;
        Log($"--- Updates {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        // Apps installed just for you (not for all users): their installers refuse admin, so no admin retry
        var mine = await Task.Run(() => { try { return InstalledApps.List().Where(a => !a.AllUsers).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); } catch { return []; } });
        foreach (var row in picked)
        {
            var u = (AppUpdate)row.Tag!;
            bool userScope = mine.Contains(u.Name);
            bool AskReinstall() => (bool)Invoke(new Func<bool>(() =>
            {
                using var d = new ConfirmDialog($"Reinstall {u.Name}?",
                    "This version can't update in place. It removes the old one, then installs the new one. Your settings usually stay.", null, "Reinstall");
                return d.ShowDialog(FindForm()) == DialogResult.Yes;
            }));
            row.Pending = true;
            row.Warn = null;
            row.Sub = "Updating...";
            List.Invalidate();
            Status.Text = $"Updating {u.Name}...";
            var status = new Progress<string>(s => { Status.Text = $"{u.Name}: {s}"; row.Sub = s; List.Invalidate(); });
            var log = new Progress<string>(Log);
            var res = await Task.Run(() => Winget.UpgradeSmart(u.Id, ((IProgress<string>)status).Report, ((IProgress<string>)log).Report, Util.IsAdmin, userScope, AskReinstall));
            row.Pending = false;
            row.Sub = u.Id;
            reboot |= res.Reboot;
            if (res.Ok)
            {
                ok++; row.Selected = false; row.Right = $"Updated to {u.Available}"; row.Dim = true; row.Locked = true;
                Log($"{u.Name}: updated to {u.Available}" + (res.How != null ? $", worked {res.How}" : "") + (res.Reboot ? ", restart to finish" : ""));
            }
            else { row.Warn = res.Why == "open the app, it updates itself" ? "Open the app, it updates itself" : $"Update failed, {res.Why}"; Log($"{u.Name}: failed, {res.Why}"); }
            List.Invalidate();
        }
        foreach (var r in List.Rows) r.Selected = false;   // action done: ticks cleared
        if (reboot) Log("Restart your PC to finish some updates");
        Status.Text = $"Updated {ok} of {picked.Count}. Hit Rescan to refresh the list.";
        Badge = ok > 0 ? $"Updated {ok} app{(ok == 1 ? "" : "s")}" : null;
        SetBusy(false);
        RaiseChanged();
    }
}

public sealed class ShortcutsPage : Page
{
    public override string Title => "Shortcuts";
    public override string TabName => "Broken shortcuts";

    public ShortcutsPage()
    {
        List.EmptyText = "Looking for broken shortcuts...";
        AddSelectAll();
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Remove selected", true, RemoveAsync);
        Subtitle = "Shortcuts pointing to stuff that's gone";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Location", (a, b) => string.Compare(a.Right, b.Right, StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : ByTitle(a, b)),
        ("Name", ByTitle),
    ];

    public override HealthCheck? CheckHealth()
    {
        {
            int n = List.Rows.Count;
            return HealthScore.Level("Broken shortcuts", n == 0 ? "No broken shortcuts" : $"{n} broken shortcut{(n == 1 ? "" : "s")}", HealthScore.ShortcutPenalty(n), Ready);
        }
    }

    void UpdateHero()
    {
        HeroValue = List.Rows.Count.ToString();
        HeroLabel = List.Rows.Count == 0 ? "no broken shortcuts" : "broken shortcuts found";
        Count = List.Rows.Count > 0 ? List.Rows.Count : null;
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Scanning desktop and Start menu...";
        var found = await Util.OnSta(() => Shortcuts.Find());
        List.Rows = found.Select(s =>
        {
            bool locked = s.ForAllUsers && !Util.IsAdmin;
            return new Row
            {
                Tag = s, Title = Path.GetFileNameWithoutExtension(s.Path), Right = s.Where,
                Sub = (locked ? "Needs admin to remove  ·  " : "") + "Missing: " + s.Target,
                Selected = !locked, Locked = locked,
            };
        }).ToList();
        List.EmptyText = "No broken shortcuts. Nice.";
        Status.Text = "";
        UpdateHero();
        AutoSort();
        SetBusy(false);
        RaiseChanged();
    }

    async Task RemoveAsync()
    {
        var picked = List.Rows.Where(r => r.Selected && !r.Locked).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        using (var dlg = new ConfirmDialog($"Remove {picked.Count} shortcut{(picked.Count == 1 ? "" : "s")}?",
                   "They go to the Recycle Bin, so you can restore them.", null, "Remove"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        int ok = 0;
        foreach (var row in picked)
        {
            var s = (BrokenShortcut)row.Tag!;
            bool done = await Util.OnSta(() => Shortcuts.Remove(s));
            if (done) ok++;
            Log(done ? $"Removed shortcut: {s.Path}" : $"Couldn't remove: {s.Path}");
        }
        SetBusy(false);
        await RefreshAsync();
        foreach (var r in List.Rows) r.Selected = false;   // action done: ticks cleared
        List.Invalidate();
        Badge = ok > 0 ? $"Removed {ok} shortcut{(ok == 1 ? "" : "s")}" : null;
        RaiseChanged();
    }
}

public sealed class DiskHealthPage : Page
{
    readonly DriveStrip drives = new();
    public override string Title => "Disk Health";

    public DiskHealthPage()
    {
        SetTop(drives);
        List.Mode = RowMode.Check;
        List.ShowBars = true;
        List.EmptyText = "Reading your disks...";
        AddSort();
        AddButton("Scan for errors", false, () => RunFix("Scan"));
        AddButton("Fix errors", false, () => RunFix("Fix"));
        AddButton("Optimize", false, () => RunFix("Optimize"));
        AddButton("Rescan", false, RefreshAsync);
        Subtitle = Util.IsAdmin ? "Your disks, health from Windows" : "Your disks. Run as admin to see temperature and wear";
        HeroValue = "...";
        HeroLabel = "checking disks";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Drive letter", (a, b) => string.Compare(Letters(a), Letters(b), StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : ByTitle(a, b)),
        ("Name", ByTitle),
        ("Problems first", (a, b) => ((DiskInfo)a.Tag!).IsHealthy.CompareTo(((DiskInfo)b.Tag!).IsHealthy) is var c and not 0 ? c : ByTitle(a, b)),
    ];

    static string Letters(Row r) => ((DiskInfo)r.Tag!).Letters.FirstOrDefault() ?? "~";

    List<(DiskInfo D, long Free, long Total)> last = [];
    /// <summary>Disk temperatures from the last check (admin only), for the tray icon.</summary>
    public static List<int> LastTemps { get; private set; } = [];

    public override HealthCheck? CheckHealth()
    {
        {
            const string name = "Disks";
            if (last.Count == 0) return new(name, "Couldn't read your disks", 0, 0, Ready);
            static bool Is(DiskInfo d, string h) => d.Health.Equals(h, StringComparison.OrdinalIgnoreCase);
            var failing = last.FirstOrDefault(x => !x.D.IsHealthy && !Is(x.D, "Warning") && !Is(x.D, "Unknown") && x.D.Health.Length > 0).D;
            if (failing != null) return new(name, $"{failing.Name} is failing, back it up now", 30, 2, Ready);
            var warn = last.FirstOrDefault(x => Is(x.D, "Warning")).D;
            if (warn != null) return new(name, $"{warn.Name} has a problem, back it up soon", 15, 2, Ready);
            var low = last.Where(x => x.Total > 0 && x.Free < x.Total * 0.10).SelectMany(x => x.D.Letters).ToList();
            int pen = Math.Min(10, low.Count * 5) + (last.Any(x => x.D.Errors > 0) ? 10 : 0);
            string detail = low.Count > 0 ? $"{string.Join(" ", low)} almost full"
                : last.Any(x => x.D.Errors > 0) ? "A disk has read/write errors"
                : $"All {last.Count} disk{(last.Count == 1 ? "" : "s")} healthy";
            return HealthScore.Level(name, detail, pen, Ready);
        }
    }

    /// <summary>One line about a disk: type, drives on it, space, and the admin-only numbers when we have them.</summary>
    public static string Describe(DiskInfo d, long free, long total)
    {
        var bits = new List<string>();
        string type = string.Join(" ", new[] { d.Media is "SSD" or "HDD" ? d.Media : "", d.Bus is "Unknown" ? "" : d.Bus }.Where(s => s.Length > 0));
        if (type.Length > 0) bits.Add(type);
        if (d.Letters.Count > 0) bits.Add(string.Join(" ", d.Letters));
        bits.Add(total > 0 ? $"{Report.Fmt(free)} free of {Report.Fmt(total)}" : Report.Fmt(d.Size));
        if (d.Temp is { } t) bits.Add($"{t}°C");
        if (d.Wear is { } w && d.Media == "SSD") bits.Add($"{w}% worn");
        if (d.Hours is { } h) bits.Add($"{h:N0} h on");
        return string.Join("  ·  ", bits);
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading disk health...";
        drives.Reload();
        RaiseChanged();
        List<DiskInfo> disks;
        string? error = null;
        try { disks = await Task.Run(Disks.List); }
        catch (Exception e) { disks = []; error = "Couldn't read disk health: " + e.Message; }

        var space = new Dictionary<string, (long Free, long Total)>(StringComparer.OrdinalIgnoreCase);
        foreach (var di in DriveInfo.GetDrives())
            try { if (di.IsReady) space[di.Name.TrimEnd('\\')] = (di.AvailableFreeSpace, di.TotalSize); } catch { }

        LastTemps = disks.Where(d => d.Temp != null).Select(d => d.Temp!.Value).ToList();   // tray hover text
        last = disks.Select(d => (d, d.Letters.Sum(l => space.TryGetValue(l, out var s) ? s.Free : 0),
                                     d.Letters.Sum(l => space.TryGetValue(l, out var s) ? s.Total : 0))).ToList();
        List.Rows = disks.Select(d =>
        {
            long free = d.Letters.Sum(l => space.TryGetValue(l, out var s) ? s.Free : 0);
            long total = d.Letters.Sum(l => space.TryGetValue(l, out var s) ? s.Total : 0);
            bool warn = d.Health.Equals("Warning", StringComparison.OrdinalIgnoreCase);
            bool bad = !d.IsHealthy && !warn && !d.Health.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && d.Health.Length > 0;
            bool low = total > 0 && free < total * 0.10;
            return new Row
            {
                Tag = d, Title = d.Name.Length > 0 ? d.Name : $"Disk {d.Number}", Sub = Describe(d, free, total),
                Right = d.Health.Length > 0 ? d.Health : "Unknown",
                RightColor = d.IsHealthy ? Theme.Good : warn ? Theme.Warning : bad ? Theme.Critical : Theme.TextSecondary,
                Bar = total > 0 ? (float)(total - free) / total : 0,
                BarColor = low ? Theme.Warning : null,
                Warn = bad ? "Windows says this disk is failing, back it up now"
                    : warn ? "Windows sees a problem with this disk, back it up soon"
                    : d.Errors > 0 ? $"{d.Errors} unfixable read/write errors, keep an eye on it"
                    : low ? $"Almost full, {Report.Fmt(free)} free of {Report.Fmt(total)}" : null,
            };
        }).ToList();
        List.EmptyText = error ?? "No disks found";
        Status.Text = error ?? "";
        int healthy = disks.Count(d => d.IsHealthy);
        HeroValue = disks.Count == 0 ? "?" : $"{healthy}/{disks.Count}";
        HeroLabel = disks.Count == 0 ? "couldn't read disks" : healthy == disks.Count ? "disks healthy" : "disks healthy, check the others";
        Count = disks.Count > healthy ? disks.Count - healthy : null;
        AutoSort();
        SetBusy(false);
        RaiseChanged();
    }

    /// <summary>Scan, Fix or Optimize the drives on the ticked disks.</summary>
    async Task RunFix(string what)
    {
        if (!Util.IsAdmin) { Status.Text = "Needs admin, hit Run as admin first"; return; }
        var picked = List.Rows.Where(r => r.Selected).ToList();
        var letters = picked.SelectMany(r => ((DiskInfo)r.Tag!).Letters).Distinct().ToList();
        if (letters.Count == 0) { Status.Text = picked.Count == 0 ? "Tick a disk first" : "Those disks have no drive letters"; return; }
        string on = string.Join(" ", letters);
        var (title, body, ok) = what switch
        {
            "Scan" => ($"Scan {on} for errors?", "Windows checks the file system while you keep working. Nothing gets changed. Big drives take a while.", "Scan"),
            "Fix" => ($"Fix errors on {on}?", "Windows repairs the file system. Other drives go offline for a few seconds, so close files on them. Your Windows drive gets fixed at your next restart.", "Fix"),
            _ => ($"Optimize {on}?", "SSDs get TRIM, hard drives get defragged, Windows picks. Defrag can take a long time on a big hard drive.", "Optimize"),
        };
        using (var dlg = new ConfirmDialog(title, body, null, ok))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        if (what == "Fix") { Status.Text = "Making a restore point..."; if (await RestorePoint.BeforeAsync("fix disk errors") is { } rp) Log(rp); }
        foreach (var l in letters)
        {
            Status.Text = what switch { "Scan" => $"Scanning {l}...", "Fix" => $"Fixing {l}...", _ => $"Optimizing {l}..." };
            string result = await Task.Run(() => what switch { "Scan" => DiskFix.Scan(l), "Fix" => DiskFix.Fix(l), _ => DiskFix.Optimize(l) });
            Log($"{l} {what.ToLowerInvariant()}: {DiskFix.Say(result)}");
        }
        foreach (var r in List.Rows) r.Selected = false;   // action done: ticks cleared
        SetBusy(false);
        Status.Text = "Done, see the log below";
        await RefreshAsync();
        foreach (var r in List.Rows) r.Selected = false;
        List.Invalidate();
    }
}

public sealed class DriverUpdatesPage : Page
{
    public override string Title => "Driver Updates";

    public DriverUpdatesPage()
    {
        List.IgnoreClicked += r =>
        {
            if (r.Tag is not DriverUpdate d) return;
            Ignore.Add(Ignore.Drivers, d.Name, d.Name, d.NewVersion != null ? $"version {d.NewVersion}" : d.Class);
            List.Rows.Remove(r);
            List.Invalidate();
            Log($"{d.Name}: ignored, undo it in Settings > Ignored");
            OnSelectionChanged();
            RaiseChanged();
        };
        Ignore.Changed += () => { if (Ready && !Busy) _ = RefreshAsync(); };
        List.EmptyText = "Checking Windows Update for drivers...";
        AddSelectAll();
        AddSort();
        AddButton("Back up drivers", false, BackupAsync);
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Install selected", true, InstallAsync);
        Subtitle = "Driver updates from Windows Update, plus Device Manager problems";
        HeroValue = "...";
        HeroLabel = "checking drivers";
    }

    static string ClassOf(Row r) => r.Tag switch { DriverUpdate d => d.Class, ProblemDevice p => p.Class, _ => "" };
    static DateTime? DateOf(Row r) => r.Tag is DriverUpdate d ? d.Date : DateTime.MaxValue;   // device problems on top

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Name", ByTitle),
        ("Type", (a, b) => string.Compare(ClassOf(a), ClassOf(b), StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : ByTitle(a, b)),
        ("Newest", (a, b) => Nullable.Compare(DateOf(b), DateOf(a))),
    ];

    string? error;
    int Updates => List.Rows.Count(r => !r.Dim && r.Tag is DriverUpdate);
    int Problems => List.Rows.Count(r => !r.Dim && r.Tag is ProblemDevice { Leftover: false });

    public override HealthCheck? CheckHealth()
    {
        {
            int n = Updates, p = Problems;
            if (error != null && p == 0) return new("Driver updates", "Couldn't check Windows Update", 0, 0, Ready);
            string detail = n + p == 0 ? "Your drivers are up to date"
                : string.Join(", ", new[] { n > 0 ? $"{n} driver update{(n == 1 ? "" : "s")} available" : "", p > 0 ? $"{p} device{(p == 1 ? "" : "s")} not working" : "" }.Where(s => s.Length > 0));
            return HealthScore.Level("Driver updates", detail, HealthScore.DriverPenalty(n + p), Ready);
        }
    }

    void UpdateHero()
    {
        int n = Updates, p = Problems;
        HeroValue = (n + p).ToString();
        HeroLabel = n + p == 0 ? "drivers are up to date"
            : (p > 0 ? $"{n} update{(n == 1 ? "" : "s")}, {p} device problem{(p == 1 ? "" : "s")}" : $"driver update{(n == 1 ? "" : "s")} available")
              + $", {List.Rows.Count(r => r.Selected)} selected";
        Count = n + p > 0 ? n + p : null;
    }

    protected override void OnSelectionChanged() { UpdateHero(); base.OnSelectionChanged(); }

    static string Describe(DriverUpdate d) => string.Join("  ·  ", new[]
    {
        d.Class, d.Manufacturer, d.Date is { } t ? t.ToString("MMM d, yyyy") : "", d.Size > 0 ? Report.Fmt(d.Size) : "",
    }.Where(s => s.Length > 0));

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        List.Rows = [];
        List.EmptyText = "Checking Windows Update and Device Manager... (can take a minute)";
        HeroValue = "...";
        HeroLabel = "checking drivers";
        Status.Text = "Asking Windows Update...";
        RaiseChanged();
        var problemsTask = Task.Run(() => { try { return DeviceManager.Problems(); } catch { return []; } });
        List<DriverUpdate> found = [];
        error = null;
        try
        {
            found = await Util.OnSta(Drivers.Search);
            if (found.Count == 0) { await Task.Delay(3000); found = await Util.OnSta(Drivers.Search); }   // Windows Update sometimes answers empty while busy
            if (found.Count > 0)
            {
                var installed = await Task.Run(() => { try { return Drivers.InstalledVersions(); } catch { return []; } });
                foreach (var d in found) if (installed.TryGetValue(d.Model, out var v)) d.Installed = v;
            }
        }
        catch (Exception e) { error = "Couldn't reach Windows Update: " + e.Message; }
        var problems = await problemsTask;

        // A Windows Update driver made for a broken device says so
        string? FixesFor(DriverUpdate d) => d.HardwareId.Length == 0 ? null
            : problems.FirstOrDefault(p => p.HardwareIds.Contains(d.HardwareId, StringComparer.OrdinalIgnoreCase))?.Name;

        var rows = DeviceManager.Group(problems).Select(p => p.Leftover ? new Row
        {
            // Software-made device with nothing behind it: no driver will ever fix it, so it's not a problem to count
            Tag = p, Title = p.Name + (p.Count > 1 ? $"  ×{p.Count}" : ""), Right = "Safe to ignore", RightColor = Theme.TextSecondary,
            Sub = "Made by an app, not hardware. Usually left over from an uninstalled app",
            Locked = true, Selected = false,
        } : new Row
        {
            Tag = p, Title = p.Name + (p.Count > 1 ? $"  ×{p.Count}" : ""), Right = "Not working", RightColor = Theme.Warning,
            Sub = found.Any(d => FixesFor(d) == p.Name) ? "Windows Update has a driver for it, it's in this list" : $"{p.Class}  ·  Device Manager code {p.Code}",
            Warn = Util.IsAdmin ? $"Device Manager: it {DeviceManager.Explain(p.Code)}" : "Not working, hit Run as admin to fix",
            Locked = !Util.IsAdmin, Selected = Util.IsAdmin,
        }).ToList();
        rows.AddRange(found.Where(d => !Ignore.Has(Ignore.Drivers, d.Name)).Select(d => new Row
        {
            Tag = d, CanIgnore = true, Title = d.Name, Sub = (FixesFor(d) is { } fixes ? $"Fixes {fixes}  ·  " : "") + Describe(d),
            Right = d.Installed != null && d.NewVersion != null ? $"{d.Installed}  →  {d.NewVersion}" : d.NewVersion ?? "",
            Locked = !Util.IsAdmin, Warn = Util.IsAdmin ? null : "Needs admin, hit Run as admin to install",
        }));
        List.Rows = rows;
        List.EmptyText = error ?? "Your drivers are up to date and every device works";
        List.ScrollToTop();
        Status.Text = error ?? "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    /// <summary>Saves every driver that didn't come with Windows to Documents\LightningTune\Driver backups.</summary>
    async Task BackupAsync()
    {
        if (!Util.IsAdmin) { Status.Text = "Backing up drivers needs admin, hit Run as admin"; return; }
        SetBusy(true);
        Status.Text = "Saving every driver that didn't come with Windows... (a minute or two)";
        var (dir, n, err) = await Task.Run(DriverBackup.All);
        if (n > 0)
        {
            Log($"Saved {n} drivers to {dir}");
            Log("To roll one back: Device Manager > the device > Update driver > Browse my computer > pick that folder");
            Util.ShowInExplorer(dir);
            Status.Text = $"Saved {n} drivers";
            Badge = $"Backed up {n} drivers";
        }
        else Status.Text = "Couldn't back up drivers: " + err;
        SetBusy(false);
        RaiseChanged();
    }

    async Task InstallAsync()

    {
        var picked = List.Rows.Where(r => r.Selected && !r.Locked).ToList();
        if (picked.Count == 0) { Status.Text = Util.IsAdmin ? "Nothing ticked" : "Installing drivers needs admin, hit Run as admin"; return; }
        var drivers = picked.Where(r => r.Tag is DriverUpdate).ToList();
        var devices = picked.Where(r => r.Tag is ProblemDevice).ToList();
        string what = string.Join(" and ", new[]
        {
            drivers.Count > 0 ? $"{drivers.Count} driver{(drivers.Count == 1 ? "" : "s")}" : "",
            devices.Count > 0 ? $"fix {devices.Count} device{(devices.Count == 1 ? "" : "s")}" : "",
        }.Where(s => s.Length > 0));
        using (var dlg = new ConfirmDialog(drivers.Count > 0 ? $"Install {what}?" : $"Try to {what}?",
                   "Windows installs the drivers. Broken devices get Device Manager's scan for a driver. Your screen may flicker, some need a restart.", null, "Install"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        foreach (var r in picked) { r.Pending = true; r.Warn = null; }
        List.Invalidate();
        Log($"--- Drivers {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        Status.Text = "Making a restore point...";
        if (await RestorePoint.BeforeAsync("install drivers") is { } rp) Log(rp);
        if (drivers.Count > 0 && AppSettings.Current.DriverBackupFirst)
        {
            Status.Text = "Saving the drivers you have now...";
            var hw = drivers.Select(r => ((DriverUpdate)r.Tag!).HardwareId).ToList();
            var (dir, n, err) = await Task.Run(() => DriverBackup.For(hw));
            if (n > 0) Log($"Saved the old driver{(n == 1 ? "" : "s")} ({n}) to {dir}");
            else if (err != null) Log("No driver backup: " + err);
        }
        int ok = 0;
        bool reboot = false;
        if (drivers.Count > 0)
        {
            Status.Text = "Downloading and installing... (can take a few minutes)";
            try
            {
                var ids = drivers.Select(r => ((DriverUpdate)r.Tag!).Id).ToList();
                var (results, rb) = await Util.OnSta(() => Drivers.Install(ids));
                reboot = rb;
                foreach (var r in drivers)
                {
                    var d = (DriverUpdate)r.Tag!;
                    var res = results.FirstOrDefault(x => x.Id == d.Id);
                    r.Pending = false;
                    if (res?.Ok == true)
                    {
                        ok++;
                        r.Selected = false; r.Dim = true; r.Locked = true; r.Right = "Installed";
                        Log($"{d.Name}: installed {d.NewVersion}");
                    }
                    else
                    {
                        r.Warn = res?.Code == -1 ? "No longer offered, hit Rescan" : "Install failed, see log";
                        Log($"{d.Name}: failed (Windows Update code {res?.Code})");
                    }
                }
            }
            catch (Exception e)
            {
                foreach (var r in drivers) { r.Pending = false; r.Warn = "Install failed, see log"; }
                Log("Driver install failed: " + e.Message);
            }
            List.Invalidate();
        }
        foreach (var r in devices)
        {
            var p = (ProblemDevice)r.Tag!;
            Status.Text = $"Fixing {p.Name}...";
            var code = await Task.Run(() => p.InstanceIds.Select(DeviceManager.Fix).ToList() is var codes && codes.Any(c => c is > 0) ? codes.First(c => c is > 0) : codes.Any(c => c == null) ? null : (int?)0);   // every device in the group
            r.Pending = false;
            if (code == null) { r.Warn = "Scanned it, hit Rescan to see if it works now"; Log($"{p.Name}: scanned, couldn't read its state after"); }
            else if (code == 0)
            {
                ok++;
                r.Selected = false; r.Dim = true; r.Locked = true; r.Right = "Working"; r.RightColor = Theme.Good;
                Log($"{p.Name}: working now");
            }
            else
            {
                r.Warn = $"Still not working, it {DeviceManager.Explain(code.Value)}. Try the maker's website";
                Log($"{p.Name}: still not working (code {code})");
            }
            List.Invalidate();
        }
        foreach (var r in List.Rows) r.Selected = false;   // action done: ticks cleared
        if (reboot) Log("Restart your PC to finish installing drivers");
        Status.Text = $"Done, {ok} of {picked.Count} worked." + (reboot ? " Restart your PC to finish." : "");
        Badge = ok > 0 ? $"Fixed {ok} driver{(ok == 1 ? "" : "s")}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

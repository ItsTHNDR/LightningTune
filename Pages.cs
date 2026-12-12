namespace PcTuneUp;

/// <summary>One tab: a row list, a status line and an action row. Drives the header's big number.</summary>
public abstract class Page : PaintedControl
{
    public abstract string Title { get; }
    public string HeroValue { get; protected set; } = "";
    public string HeroLabel { get; protected set; } = "";
    public string Subtitle { get; protected set; } = "";
    public string? Badge { get; protected set; }
    public int? Count { get; protected set; }
    public bool Loaded { get; private set; }
    public bool Busy { get; private set; }
    public Action<string> Log { get; set; } = _ => { };
    public event Action? Changed;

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

    protected void SetBusy(bool on)
    {
        Busy = on;
        foreach (var b in Buttons) b.Enabled = !on;
        List.Enabled = !on;
        OnSelectionChanged();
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
        if (TopStrip != null) { TopStrip.Bounds = new Rectangle(0, 0, w, this.S(64)); top = TopStrip.Bottom + gap; }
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
    readonly DriveStrip drives = new();
    readonly Dictionary<JunkItem, Row> rows = [];
    bool building, rescanQueued;

    public override string Title => "Cleaner";

    public CleanerPage()
    {
        SetTop(drives);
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
        ("Ticked first", SelectedFirst),
    ];

    long SelectedTotal() => items.Where(i => i.Selected && i.LastBlocker == null && Allowed(i)).Sum(i => i.LastSize);

    static bool Allowed(JunkItem i) => !i.RequiresAdmin || Util.IsAdmin;

    protected override void OnSelectionChanged()
    {
        if (!building)
        {
            var s = AppSettings.Current;
            bool changed = false;
            foreach (var (it, r) in rows)
            {
                it.Selected = r.Selected;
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
        HeroValue = Report.Fmt(SelectedTotal());
        HeroLabel = $"selected to clean, {Report.Fmt(items.Where(Allowed).Sum(i => i.LastSize))} found";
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
            it.Selected = allowed && s.Ticked(it);
            rows[it] = new Row
            {
                Tag = it, Title = it.Name, Sub = it.Note, Selected = it.Selected, Pending = true,
                Locked = !allowed, Warn = allowed ? null : "Needs admin, hit Run as admin to clean this",
            };
        }
        List.Rows = items.Select(i => rows[i]).ToList();
        building = false;
    }

    void SyncRows()
    {
        long max = Math.Max(1, items.Max(i => i.LastSize));
        foreach (var (it, r) in rows)
        {
            r.Right = Report.Fmt(it.LastSize);
            r.Bar = it.LastSize > 0 ? (float)it.LastSize / max : 0;
            if (r.Locked) continue;
            r.Dim = it.LastBlocker != null;
            r.Warn = it.LastBlocker != null ? $"{AppName(it.LastBlocker)} is open, close it to clean this" : null;
        }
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
        drives.Reload();
        foreach (var it in items)
        {
            Status.Text = $"Scanning {it.Name}...";
            it.LastSize = await Util.OnSta(it.Measure);
            it.LastBlocker = it.RunningBlocker();
            rows[it].Pending = false;
            SyncRows();
            List.Invalidate();
        }
        Subtitle = $"{items.Count} junk spots found on this PC, scanned {DateTime.Now:HH:mm}";
        Status.Text = "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
        if (rescanQueued) { rescanQueued = false; await RefreshAsync(); }
    }

    async Task CleanAsync()
    {
        var picked = items.Where(i => i.Selected && Allowed(i)).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        string? warn = picked.Any(i => i is RecycleBinItem) ? "The Recycle Bin gets emptied for good. No undo." : null;
        using (var dlg = new ConfirmDialog($"Clean {Report.Fmt(SelectedTotal())}?",
                   $"Deletes junk from {picked.Count} spots. Anything in use gets skipped.", warn))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        var before = Report.FreeSpace();
        long freed = 0;
        Log($"--- Clean {DateTime.Now:yyyy-MM-dd HH:mm} ---");
        foreach (var it in picked)
        {
            Status.Text = $"Cleaning {it.Name}...";
            var r = await Util.OnSta(it.Clean);
            freed += r.FreedBytes;
            Log(r.SkippedReason != null
                ? $"{it.Name}: skipped, {r.SkippedReason}"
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

    public StartupPage()
    {
        List.Mode = RowMode.Switch;
        List.EmptyText = "Loading startup apps...";
        List.Toggled += OnToggled;
        AddSort();
        AddButton("Refresh", false, RefreshAsync);
        Subtitle = "Apps that open when Windows starts";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Enabled", SelectedFirst),
        ("Name", ByTitle),
        ("Just you first", (a, b) => ((StartupEntry)a.Tag!).ForAllUsers.CompareTo(((StartupEntry)b.Tag!).ForAllUsers) is var c and not 0 ? c : ByTitle(a, b)),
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
                Tag = e, Selected = e.Enabled, Locked = locked,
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
    public override string Title => "Updates";

    public UpdatesPage()
    {
        List.EmptyText = "Checking for updates...";
        AddSelectAll();
        AddSort();
        AddButton("Check again", false, RefreshAsync);
        AddButton("Update selected", true, UpdateAsync);
        Subtitle = "Outdated apps, updated through winget";
        HeroValue = "...";
        HeroLabel = "checking for updates";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Name", ByTitle),
        ("Ticked first", SelectedFirst),
    ];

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
        var (updates, error) = await Task.Run(Winget.ListUpdates);
        List.Rows = updates.Select(u => new Row
        {
            Tag = u, Title = u.Name, Sub = u.Id, Right = $"{u.Current}  →  {u.Available}",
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
                   "Close those apps first. Some installers will ask for admin permission.", null, "Update"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        int ok = 0;
        Log($"--- Updates {DateTime.Now:yyyy-MM-dd HH:mm} ---");
        foreach (var row in picked)
        {
            var u = (AppUpdate)row.Tag!;
            row.Pending = true;
            row.Warn = null;
            row.Sub = "Updating...";
            List.Invalidate();
            Status.Text = $"Updating {u.Name}...";
            string last = "";
            bool success = await Task.Run(() => Winget.Upgrade(u.Id, line => last = line));
            row.Pending = false;
            row.Sub = u.Id;
            if (success) { ok++; row.Selected = false; row.Right = $"Updated to {u.Available}"; row.Dim = true; row.Locked = true; Log($"{u.Name}: updated to {u.Available}"); }
            else { row.Warn = "Update failed, see log"; Log($"{u.Name}: failed. {last}"); }
            List.Invalidate();
        }
        Status.Text = $"Updated {ok} of {picked.Count}. Hit Check again to refresh the list.";
        Badge = ok > 0 ? $"Updated {ok} app{(ok == 1 ? "" : "s")}" : null;
        SetBusy(false);
        RaiseChanged();
    }
}

public sealed class ShortcutsPage : Page
{
    public override string Title => "Shortcuts";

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
        Badge = ok > 0 ? $"Removed {ok} shortcut{(ok == 1 ? "" : "s")}" : null;
        RaiseChanged();
    }
}

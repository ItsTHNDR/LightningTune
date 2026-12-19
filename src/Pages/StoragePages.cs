namespace PcTuneUp;

/// <summary>Storage tabs share one drive picker and one scan of that drive (see StorageState).</summary>
public abstract class StoragePage : Page
{
    protected readonly StorageState State;
    protected readonly DriveStrip Drives = new() { Pickable = true };
    protected DriveScanResult? Scan;
    Task<DriveScanResult>? shown;
    int gen;

    public override bool LoadOnStart => false;

    protected StoragePage(StorageState state)
    {
        State = state;
        SetTop(Drives);
        List.ShowBars = true;
        List.EmptyText = "Open this tab to scan";
        Drives.Reload();
        Drives.Selected = state.Drive;
        Drives.Picked += d => State.Pick(d);
        State.DriveChanged += () =>
        {
            Drives.Selected = State.Drive;
            Drives.Invalidate();
            if (Loaded && Visible) _ = LoadAsync(false);
        };
        State.Progress += n =>
        {
            if (IsHandleCreated && Visible) BeginInvoke(() => { if (Busy) Status.Text = $"Looked at {n:N0} files..."; });
        };
        HeroValue = "...";
        HeroLabel = "pick a drive";
    }

    public override Task RefreshAsync() => LoadAsync(true);

    /// <summary>Another Storage tab scanned again or switched drive: catch up when this one opens.</summary>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && Loaded && !Busy && shown != State.Get()) _ = LoadAsync(false);
    }

    protected async Task LoadAsync(bool fresh)
    {
        int my = ++gen;
        SetBusy(true);
        Drives.Reload();
        Drives.Enabled = true;   // you can switch drive mid-scan
        List.Rows = [];
        List.EmptyText = $"Scanning {State.Drive}... (big drives take a minute or two)";
        HeroValue = "...";
        HeroLabel = $"scanning {State.Drive}";
        Status.Text = $"Scanning {State.Drive}...";
        RaiseChanged();
        DriveScanResult? r = null;
        string? error = null;
        var task = State.Get(fresh);
        try { r = await task; }
        catch (OperationCanceledException) { if (my == gen) await LoadAsync(false); return; }   // another drive or Rescan took over
        catch (Exception e) { error = "Couldn't scan: " + e.Message; }
        if (my != gen) return;
        shown = task;
        Scan = r;
        List.ScrollToTop();
        await ShowScanAsync(r, error, () => my != gen);
        if (my != gen) return;
        SetBusy(false);
        RaiseChanged();
    }

    /// <summary>Fills the rows from the scan (r is null when it failed). stale() turns true if a newer load started.</summary>
    protected abstract Task ShowScanAsync(DriveScanResult? r, string? error, Func<bool> stale);

    /// <summary>Sends the picked rows' paths to the Recycle Bin, with a pending dot on each row while it goes.</summary>
    protected async Task<List<Row>> RecycleAsync(IEnumerable<Row> rows, Func<Row, string> path, Func<string, bool>? check = null)
    {
        var owner = FindForm()?.Handle ?? IntPtr.Zero;
        var gone = new List<Row>();
        foreach (var row in rows)
        {
            var p = path(row);
            row.Pending = true;
            List.Invalidate();
            Status.Text = $"Removing {Path.GetFileName(p)}...";
            bool ok = (check?.Invoke(p) ?? true) && await Util.OnSta(() => RecycleBin.Send(p, owner));
            row.Pending = false;
            if (ok) { gone.Add(row); Log($"Removed {p}, it's in the Recycle Bin"); }
            else { row.Warn = check != null && !check(p) ? "Not empty anymore, left alone" : "Couldn't remove it, it may be open"; Log($"Couldn't remove {p}"); }
        }
        return gone;
    }
}

/// <summary>Biggest files on the picked drive. Files in the same folder are grouped. Delete = Recycle Bin.</summary>
public sealed class BigFilesPage : StoragePage
{
    List<BigFile> files = [];
    public override string Title => "Big Files";
    public override string TabName => "Big files";

    public BigFilesPage(StorageState state) : base(state)
    {
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Delete selected", true, DeleteAsync);
        Subtitle = "Biggest files on the drive you pick. Files in the same folder are grouped";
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
    IEnumerable<Row> FileRows() => List.Rows.SelectMany(r => r.Children ?? [r]);

    void UpdateHero()
    {
        var all = FileRows().ToList();
        HeroValue = Report.Fmt(all.Where(r => r.Selected).Sum(r => F(r).Size));
        HeroLabel = $"selected, {Report.Fmt(all.Sum(r => F(r).Size))} in {all.Count} big files on {State.Drive}";
    }

    void ShowFiles(ISet<string>? open = null)
    {
        var groups = BigFiles.Group(files);
        long max = Math.Max(1, groups.Count > 0 ? groups.Max(x => x.Files.Sum(f => f.Size)) : 1);
        Row FileRow(BigFile f, bool inGroup) => new()
        {
            Tag = f, Title = Path.GetFileName(f.Path), Right = Report.Fmt(f.Size), Bar = (float)f.Size / max, OpenPath = f.Path,
            Sub = $"{f.Kind}  ·  {f.Modified:MMM d, yyyy}" + (inGroup ? "" : $"  ·  {Path.GetDirectoryName(f.Path)}"),
        };
        List.Rows = groups.Select(x =>
        {
            if (x.Folder == null) return FileRow(x.Files[0], false);
            long total = x.Files.Sum(f => f.Size);
            return new Row
            {
                Tag = new BigFile(x.Folder, total, x.Files.Max(f => f.Modified)), OpenPath = x.Folder,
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

    protected override Task ShowScanAsync(DriveScanResult? r, string? error, Func<bool> stale)
    {
        files = r?.Big.Where(f => File.Exists(f.Path)).ToList() ?? [];
        ShowFiles();
        List.EmptyText = error ?? $"No files over {Report.Fmt(BigFiles.MinSize)} on {State.Drive}";
        Status.Text = error ?? $"Looked at {r!.Seen:N0} files on {State.Drive}";
        AutoSort();
        UpdateHero();
        return Task.CompletedTask;
    }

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
        Log($"--- Big files {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        var gone = await RecycleAsync(picked, r => F(r).Path);
        long done = gone.Sum(r => F(r).Size);
        var open = List.Rows.Where(r => r.Expanded).Select(r => F(r).Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warned = FileRows().Where(r => r.Warn != null).ToDictionary(r => F(r).Path, r => r.Warn, StringComparer.OrdinalIgnoreCase);
        files = files.Where(x => File.Exists(x.Path)).ToList();
        ShowFiles(open);
        foreach (var r in FileRows()) r.Warn = warned.GetValueOrDefault(F(r).Path);   // ticks are cleared: fresh rows
        AutoSort();
        Status.Text = $"Deleted {gone.Count} of {picked.Count}. They're in the Recycle Bin, empty it to get the space back.";
        Badge = gone.Count > 0 ? $"Deleted {Report.Fmt(done)}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

/// <summary>Where the space goes: folders biggest first, click one to go inside. Windows and apps count here too.</summary>
public sealed class FoldersPage : StoragePage
{
    string at = "";
    readonly FlatButton up;
    public override string Title => "Folders";

    public FoldersPage(StorageState state) : base(state)
    {
        List.Mode = RowMode.Plain;
        List.Clickable = true;
        List.Clicked += r => { if (r.Tag is string p && Scan != null && Scan.Kids.TryGetValue(p, out var k) && k.Count > 0) Open(p); };
        AddSort();
        up = AddButton("Back", false, () => { if (Scan != null && at.Length > Scan.Root.Length) Open(Path.GetDirectoryName(at)!.TrimEnd('\\')); return Task.CompletedTask; });
        up.Glyph = Theme.GlyphBack;
        up.Size = up.Measure();
        AddButton("Rescan", false, RefreshAsync);
        Subtitle = "Where the space goes, click a folder to look inside";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Size", (a, b) => SizeOf(b).CompareTo(SizeOf(a))),
        ("Name", ByTitle),
    ];

    long SizeOf(Row r) => sizes.GetValueOrDefault(r.Tag!);

    protected override Task ShowScanAsync(DriveScanResult? r, string? error, Func<bool> stale)
    {
        if (r == null) { List.EmptyText = error ?? "Couldn't scan"; Status.Text = error ?? ""; return Task.CompletedTask; }
        at = r.Root;
        Open(at);
        return Task.CompletedTask;
    }

    void Open(string folder)
    {
        var r = Scan!;
        at = folder.TrimEnd('\\');
        var stat = r.Folders.GetValueOrDefault(at);
        var kids = DriveScan.Children(r, at);
        long inKids = kids.Sum(k => k.Stat.Size);
        var rows = new List<(string Title, string Sub, long Size, object Tag, string? Open)>();
        foreach (var (p, s) in kids)
            rows.Add((Path.GetFileName(p), $"{s.Files:N0} file{(s.Files == 1 ? "" : "s")}" + (r.Kids.TryGetValue(p, out var k) && k.Count > 0 ? $"  ·  {k.Count:N0} folder{(k.Count == 1 ? "" : "s")}" : ""), s.Size, p, p));
        long loose = stat.Size - inKids;
        if (loose > 0) rows.Add(("Files in this folder", "Not inside any folder here", loose, loose, null));
        if (at.Length == r.Root.Length)
        {
            try
            {
                var d = new DriveInfo(r.Root);
                long other = d.TotalSize - d.TotalFreeSpace - stat.Size;
                if (other > 1L << 20) rows.Add(("System and locked files", "Restore points, the page file and folders Windows won't let apps read", other, other, null));
            }
            catch { }
        }
        long max = Math.Max(1, rows.Count > 0 ? rows.Max(x => x.Size) : 1);
        long total = Math.Max(1, rows.Sum(x => x.Size));
        List.Rows = rows.Select(x => new Row
        {
            Tag = x.Tag, Title = x.Title, Right = Report.Fmt(x.Size), Bar = (float)x.Size / max, OpenPath = x.Open,
            Sub = $"{x.Sub}  ·  {100.0 * x.Size / total:0.#}%",
        }).ToList();
        sizes = rows.ToDictionary(x => x.Tag, x => x.Size);
        List.Rows = List.Rows.OrderByDescending(SizeOf).ToList();
        List.EmptyText = "Nothing in here";
        List.ScrollToTop();
        AutoSort();
        up.Enabled = !Busy && at.Length > r.Root.Length;
        up.Invalidate();
        HeroValue = Report.Fmt(stat.Size);
        HeroLabel = $"in {at}{(at.Length == 2 ? "\\" : "")}";
        Status.Text = at.Length == 2 ? $"{at}\\, looked at {r.Seen:N0} files" : at;
        RaiseChanged();
    }

    Dictionary<object, long> sizes = [];

    protected override void OnSelectionChanged()
    {
        base.OnSelectionChanged();
        if (Scan != null) { up.Enabled = !Busy && at.Length > Scan.Root.Length; up.Invalidate(); }
    }

    public override void ShotPrep(string arg) { if (Scan != null && Scan.Folders.ContainsKey(arg)) Open(arg); }
}

/// <summary>Same file in more than one place on the drive. Delete the extras (Recycle Bin), one copy always stays.</summary>
public sealed class DuplicatesPage : StoragePage
{
    static readonly Dictionary<DriveScanResult, List<Duplicates.Group>> found = [];
    const int MaxGroups = 500;
    public override string Title => "Duplicates";
    public override string TabNote => groups.Count > 0 ? Report.Fmt(groups.Sum(g => g.Wasted)) : "";
    List<Duplicates.Group> groups = [];

    public DuplicatesPage(StorageState state) : base(state)
    {
        AddSort();
        AddButton("Tick extra copies", false, () =>
        {
            foreach (var g in List.Rows)
            {
                if (g.Children == null) continue;
                for (int i = 0; i < g.Children.Count; i++) g.Children[i].Selected = i > 0;   // keeps the oldest one
                g.Selected = false;
            }
            OnSelectionChanged();
            return Task.CompletedTask;
        });
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Delete selected", true, DeleteAsync);
        Subtitle = "Same video, photo, song, document or archive in more than one place, files over 1 MB";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Space", (a, b) => G(b).Wasted.CompareTo(G(a).Wasted)),
        ("Name", ByTitle),
        ("Copies", (a, b) => G(b).Copies.Count.CompareTo(G(a).Copies.Count) is var c and not 0 ? c : G(b).Wasted.CompareTo(G(a).Wasted)),
    ];

    static Duplicates.Group G(Row r) => (Duplicates.Group)r.Tag!;
    IEnumerable<Row> FileRows() => List.Rows.SelectMany(r => r.Children ?? []);

    void UpdateHero()
    {
        long sel = FileRows().Where(r => r.Selected).Sum(r => ((BigFile)r.Tag!).Size);
        HeroValue = Report.Fmt(sel);
        HeroLabel = groups.Count == 0 ? $"no duplicates on {State.Drive}" : $"selected, {Report.Fmt(groups.Sum(g => g.Wasted))} in extra copies on {State.Drive}";
    }

    protected override void OnSelectionChanged() { if (!Busy) UpdateHero(); base.OnSelectionChanged(); }

    protected override async Task ShowScanAsync(DriveScanResult? r, string? error, Func<bool> stale)
    {
        if (r == null) { groups = []; List.EmptyText = error ?? "Couldn't scan"; Status.Text = error ?? ""; return; }
        if (!found.TryGetValue(r, out var g))
        {
            List.EmptyText = "Comparing files with the same size...";
            Status.Text = "Comparing files...";
            HeroLabel = "comparing files";
            RaiseChanged();
            using var cts = new CancellationTokenSource();
            var watch = new System.Windows.Forms.Timer { Interval = 300 };
            watch.Tick += (_, _) => { if (stale()) cts.Cancel(); };
            watch.Start();
            try
            {
                g = await Task.Run(() => Duplicates.Find(r.Candidates, s => BeginInvoke(() => { if (!stale()) Status.Text = s; }), cts.Token));
                found[r] = g;
            }
            catch (OperationCanceledException) { return; }
            finally { watch.Stop(); watch.Dispose(); }
            if (stale()) return;
        }
        groups = g.Where(x => x.Copies.All(c => File.Exists(c.Path))).Take(MaxGroups).ToList();
        ShowGroups();
        List.EmptyText = $"No duplicate files over 1 MB on {State.Drive}";
        Status.Text = groups.Count == 0 ? "" : $"{groups.Count:N0} files have copies{(g.Count > MaxGroups ? $", showing the top {MaxGroups}" : "")}";
        AutoSort();
        UpdateHero();
    }

    void ShowGroups()
    {
        long max = Math.Max(1, groups.Count > 0 ? groups.Max(x => x.Wasted) : 1);
        List.Rows = groups.Select(x => new Row
        {
            Tag = x, Title = Path.GetFileName(x.Copies[0].Path), Right = Report.Fmt(x.Wasted), Bar = (float)x.Wasted / max,
            Sub = $"{x.Copies.Count} copies  ·  {Report.Fmt(x.Size)} each  ·  {Report.Fmt(x.Wasted)} extra",
            Children = x.Copies.Select((c, i) => new Row
            {
                Tag = c, Title = Path.GetDirectoryName(c.Path) ?? c.Path, OpenPath = c.Path, Right = Report.Fmt(c.Size),
                Sub = $"Changed {c.Modified:MMM d, yyyy}" + (i == 0 ? "  ·  oldest copy" : ""),
            }).ToList(),
        }).ToList();
    }

    async Task DeleteAsync()
    {
        var picked = FileRows().Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked. Tick extra copies picks all but the oldest in each"; return; }
        // One copy always stays: if every copy of a file is ticked, the oldest is kept
        int kept = 0;
        foreach (var g in List.Rows.Where(r => r.Children != null && r.Children.All(c => c.Selected)))
        {
            g.Children![0].Selected = false;
            picked.Remove(g.Children[0]);
            kept++;
        }
        long total = picked.Sum(r => ((BigFile)r.Tag!).Size);
        using (var dlg = new ConfirmDialog($"Delete {picked.Count} cop{(picked.Count == 1 ? "y" : "ies")}, {Report.Fmt(total)}?",
                   "They go to the Recycle Bin, so you can still get them back. The space frees up when you empty the bin.",
                   kept > 0 ? $"You ticked every copy of {kept} file{(kept == 1 ? "" : "s")}, the oldest one stays." : null, "Delete"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) { List.Invalidate(); return; }

        SetBusy(true);
        Log($"--- Duplicates {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        var gone = (await RecycleAsync(picked, r => ((BigFile)r.Tag!).Path)).Select(r => ((BigFile)r.Tag!).Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        long freed = picked.Where(r => gone.Contains(((BigFile)r.Tag!).Path)).Sum(r => ((BigFile)r.Tag!).Size);
        groups = groups.Select(g => g with { Copies = g.Copies.Where(c => !gone.Contains(c.Path)).ToList() }).Where(g => g.Copies.Count > 1).ToList();
        if (Scan != null) found[Scan] = groups;
        ShowGroups();
        AutoSort();
        Status.Text = $"Deleted {gone.Count} of {picked.Count}. They're in the Recycle Bin, empty it to get the space back.";
        Badge = gone.Count > 0 ? $"Deleted {Report.Fmt(freed)}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    public override void ShotPrep(string arg)
    {
        if (arg == "expand") foreach (var g in List.Rows.Take(2)) g.Expanded = true;
        List.Invalidate();
    }
}

/// <summary>Folders with nothing in them, left behind by apps you removed. Remove = Recycle Bin, checked again first.</summary>
public sealed class EmptyFoldersPage : StoragePage
{
    public override string Title => "Empty folders";
    public override string TabNote => Scan == null || Busy ? "" : List.Rows.Count.ToString();

    public EmptyFoldersPage(StorageState state) : base(state)
    {
        List.ShowBars = false;
        AddSelectAll();
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Remove selected", true, RemoveAsync);
        Subtitle = "App folders left empty in AppData and Documents after an uninstall";
    }

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Location", (a, b) => string.Compare(P(a), P(b), StringComparison.OrdinalIgnoreCase)),
        ("Oldest", (a, b) => ((BigFile)a.Tag!).Modified.CompareTo(((BigFile)b.Tag!).Modified)),
        ("Name", ByTitle),
    ];

    static string P(Row r) => ((BigFile)r.Tag!).Path;

    void UpdateHero()
    {
        int sel = List.Rows.Count(r => r.Selected);
        HeroValue = List.Rows.Count.ToString();
        HeroLabel = $"empty folders on {State.Drive}, {sel} selected";
    }

    protected override void OnSelectionChanged() { if (!Busy) UpdateHero(); base.OnSelectionChanged(); }

    protected override Task ShowScanAsync(DriveScanResult? r, string? error, Func<bool> stale)
    {
        var old = DateTime.Now.AddDays(-30);
        List.Rows = (r?.Empty ?? []).Where(d => Directory.Exists(d.Path)).Select(d => new Row
        {
            Tag = d, Title = Path.GetFileName(d.Path), OpenPath = d.Path,
            Sub = $"{Path.GetDirectoryName(d.Path)}  ·  changed {d.Modified:MMM d, yyyy}",
            Selected = d.Modified < old,   // fresh ones may be in use by an app right now
        }).ToList();
        List.EmptyText = error ?? $"No empty folders on {State.Drive}";
        Status.Text = error ?? (List.Rows.Count > 0 ? "Folders changed in the last 30 days aren't ticked" : "");
        AutoSort();
        UpdateHero();
        return Task.CompletedTask;
    }

    async Task RemoveAsync()
    {
        var picked = List.Rows.Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        using (var dlg = new ConfirmDialog($"Remove {picked.Count} empty folder{(picked.Count == 1 ? "" : "s")}?",
                   "Each one gets checked again first, anything with a file in it now stays. They go to the Recycle Bin.", null, "Remove"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Log($"--- Empty folders {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        var gone = await RecycleAsync(picked, P, DriveScan.StillEmpty);
        foreach (var r in gone) List.Rows.Remove(r);
        if (Scan != null) Scan.Empty = Scan.Empty.Where(d => Directory.Exists(d.Path)).ToList();
        foreach (var r in List.Rows) r.Selected = false;   // action done: ticks cleared
        Status.Text = $"Removed {gone.Count} of {picked.Count}";
        Badge = gone.Count > 0 ? $"Removed {gone.Count} folder{(gone.Count == 1 ? "" : "s")}" : null;
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

namespace PcTuneUp;

/// <summary>
/// One sidebar tab holding a few pages behind segment tabs (Startup = Apps + Services). The header, health line and
/// badges come from the open page; health comes from the first page.
/// </summary>
public sealed class TabHost : Page
{
    readonly string title;
    readonly Page[] tabs;
    readonly SegmentTabs seg = new();
    int active;

    public override string Title => title;
    public override bool LoadOnStart => tabs[0].LoadOnStart;
    public override bool Busy => tabs[active].Busy;
    protected override int TopHeight => this.S(48);
    public Page Active => tabs[active];
    public IReadOnlyList<Page> Tabs => tabs;

    public TabHost(string title, params Page[] tabs)
    {
        this.title = title;
        this.tabs = tabs;
        SetTop(seg);
        List.Visible = false;
        Status.Visible = false;
        foreach (var t in tabs)
        {
            t.Visible = t == tabs[0];
            t.Log = line => Log(line);
            t.Changed += () => { if (t == Active) Sync(); else UpdateTabs(); RaiseChanged(); };
            t.ScanFinished += RaiseScanFinished;
            Controls.Add(t);
        }
        seg.ActiveChanged += i => _ = Show(i);
        UpdateTabs();
        Sync();
    }

    public async Task Show(int i)
    {
        if (i < 0 || i >= tabs.Length) return;
        if (seg.Active != i) { seg.Select(i); return; }   // comes back here through ActiveChanged
        active = i;
        foreach (var t in tabs) t.Visible = t == Active;
        PerformLayout();
        Sync();
        RaiseChanged();
        await Active.EnsureLoadedAsync();
    }

    void UpdateTabs()
    {
        seg.Items = tabs.Select(t => (t.TabName, t.TabNote)).ToList();
        seg.Invalidate();
    }

    void Sync()
    {
        var p = Active;
        HeroValue = p.HeroValue;
        HeroLabel = p.HeroLabel;
        Subtitle = p.Subtitle;
        Badge = p.Badge;
        Count = tabs.Select(t => t.Count).Where(c => c != null).Sum() is int n && n > 0 ? n : null;
        UpdateTabs();
    }

    public override HealthCheck? CheckHealth() => tabs[0].CheckHealth();

    public override async Task RefreshAsync()
    {
        // The open tab, plus the one Home's health line comes from
        var work = new List<Task> { Active.Loaded ? Active.RefreshAsync() : Active.EnsureLoadedAsync() };
        if (Active != tabs[0] && tabs[0].CheckHealth() != null) work.Add(tabs[0].Loaded ? tabs[0].RefreshAsync() : tabs[0].EnsureLoadedAsync());
        await Task.WhenAll(work);
    }

    /// <summary>"1" opens the second tab, "1:x" also hands "x" to that tab.</summary>
    public override void ShotPrep(string arg)
    {
        var parts = arg.Split(':', 2);
        if (int.TryParse(parts[0], out var i)) { _ = Show(i); if (parts.Length > 1) tabs[i].ShotPrep(parts[1]); }
        else Active.ShotPrep(arg);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (tabs == null) return;
        int top = TopHeight + this.S(16);
        foreach (var t in tabs) t.Bounds = new Rectangle(0, top, Width, Math.Max(0, Height - top));
    }
}

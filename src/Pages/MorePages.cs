namespace PcTuneUp;

/// <summary>Uninstaller > Bloatware: Store apps Windows came with. Removed for you only, they can come back from the Store.</summary>
public sealed class BloatwarePage : Page
{
    public override string Title => "Bloatware";
    public override bool LoadOnStart => false;
    public override string TabNote => Loaded && !Busy ? List.Rows.Count.ToString() : "";

    public BloatwarePage()
    {
        List.EmptyText = "Looking for apps Windows came with...";
        AddSelectAll();
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        AddButton("Remove selected", true, RemoveAsync);
        Subtitle = "Apps Windows came with. Removed just for you, the Microsoft Store can bring them back";
    }

    static BloatApp B(Row r) => (BloatApp)r.Tag!;

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Safe first", (a, b) => B(a).SomeUseIt.CompareTo(B(b).SomeUseIt) is var c and not 0 ? c : ByTitle(a, b)),
        ("Name", ByTitle),
    ];

    void UpdateHero()
    {
        HeroValue = List.Rows.Count.ToString();
        HeroLabel = $"preinstalled apps, {List.Rows.Count(r => r.Selected)} selected";
    }

    protected override void OnSelectionChanged() { UpdateHero(); base.OnSelectionChanged(); }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading Store apps...";
        List<BloatApp> apps;
        string? error = null;
        try { apps = await Task.Run(Bloat.List); }
        catch (Exception e) { apps = []; error = "Couldn't read Store apps: " + e.Message; }
        List.Rows = apps.Select(a => new Row
        {
            Tag = a, Title = a.Name, Sub = a.Note + (a.Version.Length > 0 ? $"  ·  v{a.Version}" : ""),
            Right = a.SomeUseIt ? "Some use it" : "Safe to remove", RightColor = a.SomeUseIt ? Theme.TextSecondary : Theme.Good,
        }).ToList();
        List.EmptyText = error ?? "None of the usual preinstalled apps are here";
        Status.Text = error ?? "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }

    async Task RemoveAsync()
    {
        var picked = List.Rows.Where(r => r.Selected).ToList();
        if (picked.Count == 0) { Status.Text = "Nothing ticked"; return; }
        var names = picked.Select(r => r.Title).ToList();
        using (var dlg = new ConfirmDialog($"Remove {picked.Count} app{(picked.Count == 1 ? "" : "s")}?",
                   $"{string.Join(", ", names.Take(4))}{(names.Count > 4 ? $" and {names.Count - 4} more" : "")}. Just for you, you can get them back from the Microsoft Store.", null, "Remove"))
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;

        SetBusy(true);
        Log($"--- Bloatware {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---");
        Status.Text = "Making a restore point...";
        if (await RestorePoint.BeforeAsync("remove apps") is { } rp) Log(rp);
        int ok = 0;
        foreach (var row in picked)
        {
            var a = B(row);
            row.Pending = true;
            row.Warn = null;
            List.Invalidate();
            Status.Text = $"Removing {a.Name}...";
            var why = await Task.Run(() => Bloat.Remove(a));
            row.Pending = false;
            if (why == null) { ok++; Log($"{a.Name}: removed"); }
            else { row.Warn = "Not removed, " + why; Log($"{a.Name}: {why}"); }
            List.Invalidate();
        }
        SetBusy(false);
        await RefreshAsync();
        Status.Text = $"Removed {ok} of {picked.Count}";
        Badge = ok > 0 ? $"Removed {ok} app{(ok == 1 ? "" : "s")}" : null;
        RaiseChanged();
    }
}

/// <summary>Startup > Services: Windows services most people can switch off. Off = disabled and stopped; on = back how it was.</summary>
public sealed class ServicesPage : Page
{
    public override string Title => "Services";
    public override bool LoadOnStart => false;

    public ServicesPage()
    {
        List.Mode = RowMode.Switch;
        List.EmptyText = "Reading services...";
        List.Toggled += r => _ = ToggleAsync(r);
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        Subtitle = Util.IsAdmin ? "Windows services most people can turn off. Off = it never starts" : "Windows services most people can turn off. Run as admin to change them";
    }

    static ServiceInfo Sv(Row r) => (ServiceInfo)r.Tag!;

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Suggested", (a, b) => Array.FindIndex(TweakServices.Known, k => k.Name == Sv(a).Name).CompareTo(Array.FindIndex(TweakServices.Known, k => k.Name == Sv(b).Name))),
        ("Name", ByTitle),
        ("On first", SelectedFirst),
    ];

    void UpdateHero()
    {
        int off = List.Rows.Count(r => !r.Selected);
        HeroValue = off.ToString();
        HeroLabel = $"of {List.Rows.Count} turned off";
    }

    async Task ToggleAsync(Row row)
    {
        var s = Sv(row);
        bool on = row.Selected;
        SetBusy(true);
        if (!on)
        {
            Status.Text = "Making a restore point...";
            if (await RestorePoint.BeforeAsync("turn off services") is { } rp) Log(rp);
        }
        Status.Text = $"Turning {s.Title} {(on ? "on" : "off")}...";
        var why = await Task.Run(() => TweakServices.Set(s, on));
        if (why == null)
        {
            Log($"Service {s.Title} ({s.Name}): {(on ? "on" : "off")}");
            Status.Text = $"{s.Title} is {(on ? "on" : "off")}";
        }
        else
        {
            row.Selected = !on;
            Status.Text = $"Couldn't change {s.Title}: {why}";
            Log($"Service {s.Name}: {why}");
        }
        SetBusy(false);
        await RefreshAsync();
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading services...";
        List<ServiceInfo> list;
        string? error = null;
        try { list = await Task.Run(TweakServices.List); }
        catch (Exception e) { list = []; error = "Couldn't read services: " + e.Message; }
        bool printer = list.Any(s => s.Name == "Spooler") && await Task.Run(TweakServices.HasRealPrinter);
        List.Rows = list.Select(s => new Row
        {
            Tag = s, Title = s.Title, Selected = TweakServices.IsOn(s), Locked = !Util.IsAdmin,
            Sub = $"{s.Note}  ·  {s.Display}  ·  {(s.State.Equals("Running", StringComparison.OrdinalIgnoreCase) ? "running" : "not running")}",
            Warn = s.Name == "Spooler" && printer && TweakServices.IsOn(s) ? "You have a printer, keep this on" : null,
        }).ToList();
        List.EmptyText = error ?? "None of these services are on this PC";
        Status.Text = error ?? (Util.IsAdmin ? "" : "Changing services needs admin");
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

/// <summary>Shortcuts > Right-click menu: extra entries apps add to Explorer's right-click menu. Switching off hides, never deletes.</summary>
public sealed class ContextMenuPage : Page
{
    public override string Title => "Right-click menu";
    public override bool LoadOnStart => false;
    public override string TabNote => List.Rows.Count(r => ((MenuEntry)r.Tag!).Dead && r.Selected) is var n && n > 0 ? $"{n} dead" : "";

    public ContextMenuPage()
    {
        List.Mode = RowMode.Switch;
        List.EmptyText = "Reading the right-click menu...";
        List.Toggled += OnToggled;
        AddSort();
        AddButton("Rescan", false, RefreshAsync);
        Subtitle = "What apps added to the right-click menu (Show more options). Off hides it, nothing gets deleted";
    }

    static MenuEntry M(Row r) => (MenuEntry)r.Tag!;

    protected override List<(string, Comparison<Row>)> SortOptions =>
    [
        ("Dead first", (a, b) => M(b).Dead.CompareTo(M(a).Dead) is var c and not 0 ? c : ByTitle(a, b)),
        ("Name", ByTitle),
        ("On first", SelectedFirst),
    ];

    void OnToggled(Row row)
    {
        var m = M(row);
        if (RightClickMenu.Set(m, row.Selected))
        {
            Log($"Right-click menu: {m.Name} {(row.Selected ? "shown" : "hidden")}");
            Status.Text = $"{m.Name} {(row.Selected ? "shows again" : "is hidden")}" + (m.IsVerb ? "" : ". If it still shows, restart your PC");
        }
        else
        {
            row.Selected = !row.Selected;
            Status.Text = $"Couldn't change {m.Name}, it needs admin";
        }
        UpdateHero();
        List.Invalidate();
        RaiseChanged();
    }

    void UpdateHero()
    {
        int on = List.Rows.Count(r => r.Selected);
        HeroValue = on.ToString();
        HeroLabel = $"of {List.Rows.Count} extra entries shown";
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading the right-click menu...";
        List<MenuEntry> list;
        string? error = null;
        try { list = await Task.Run(RightClickMenu.List); }
        catch (Exception e) { list = []; error = "Couldn't read it: " + e.Message; }
        List.Rows = list.Select(m =>
        {
            bool locked = RightClickMenu.NeedsAdmin(m) && !Util.IsAdmin;
            return new Row
            {
                Tag = m, Title = m.Name, Selected = m.Enabled, Locked = locked, OpenPath = m.Dead ? null : m.Target,
                Sub = $"On {m.Where}  ·  {m.Target}" + (locked ? "  ·  needs admin to change" : ""),
                Warn = m.Dead && m.Enabled ? "Its app is gone, switch it off" : null,
            };
        }).ToList();
        List.EmptyText = error ?? "No extra entries, just Windows' own";
        Status.Text = error ?? "";
        AutoSort();
        SetBusy(false);
        UpdateHero();
        RaiseChanged();
    }
}

/// <summary>Network: what you're connected to, ping, DNS server, and the usual fixes.</summary>
public sealed class NetworkPage : Page
{
    List<NetAdapter> adapters = [];
    long? ping;
    public override string Title => "Network";
    public override bool LoadOnStart => false;

    public NetworkPage()
    {
        List.Mode = RowMode.Plain;
        List.Clickable = true;
        List.Clicked += r => { if (r.Tag is string action && !Busy) _ = RunAsync(action, r); };
        List.EmptyText = "Checking your connection...";
        AddButton("Recheck", false, RefreshAsync);
        Subtitle = "Your connection and quick fixes, click one to run it";
        HeroValue = "...";
        HeroLabel = "checking connection";
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Checking your connection...";
        (adapters, ping) = await Task.Run(() => (NetFix.Adapters(), NetFix.Ping()));
        Build();
        Status.Text = "";
        SetBusy(false);
        RaiseChanged();
    }

    void Build()
    {
        var a = adapters.FirstOrDefault();
        string admin = Util.IsAdmin ? "" : "  ·  needs admin";
        var rows = new List<Row>
        {
            new()
            {
                Title = a?.Name ?? "Not connected", Right = ping is { } p ? $"{p} ms" : "Offline",
                RightColor = ping is not { } ms ? Theme.Critical : ms < 50 ? Theme.Good : ms < 120 ? Theme.Warning : Theme.Critical,
                Sub = a == null ? "No network with internet found" : $"IP {a.Ip}  ·  router {a.Gateway}" + (a.Speed > 0 ? $"  ·  link {a.Speed / 1_000_000:N0} Mbps" : ""),
            },
            new()
            {
                Tag = "dns", Title = "DNS server", Right = a == null ? "" : NetFix.ProviderOf(a),
                Sub = (a == null || a.Dns.Length == 0 ? "None" : string.Join(", ", a.Dns)) + "  ·  click to switch" + admin,
            },
            new() { Tag = "flush", Title = "Clear DNS cache", Right = "Run", Sub = "Fixes sites that won't load or show an old version" },
            new() { Tag = "test", Title = "Test connection", Right = "Run", Sub = "Pings Cloudflare and Google" },
            new() { Tag = "renew", Title = "Get a new IP", Right = "Run", Sub = "Asks your router for a fresh address, internet drops a few seconds" + admin },
            new() { Tag = "reset", Title = "Reset network", Right = "Run", Sub = "Puts Windows' network settings back to default, needs a restart. Try this last" + admin },
        };
        List.Rows = rows;
        List.Invalidate();
        HeroValue = ping is { } q ? $"{q} ms" : "Offline";
        HeroLabel = ping != null ? "ping to Cloudflare" : "can't reach the internet";
    }

    async Task RunAsync(string action, Row row)
    {
        if (action is "renew" or "reset" or "dns" && !Util.IsAdmin) { Status.Text = "That needs admin, hit Run as admin"; return; }
        if (action == "dns") { PickDns(row); return; }
        if (action is "renew" or "reset")
        {
            using var dlg = new ConfirmDialog(action == "renew" ? "Get a new IP?" : "Reset network settings?",
                action == "renew" ? "Your internet drops for a few seconds while the router hands out a new address."
                    : "Winsock and TCP/IP go back to Windows' defaults. Wi-Fi passwords stay. Restart your PC after.", null, action == "renew" ? "Renew" : "Reset");
            if (dlg.ShowDialog(FindForm()) != DialogResult.Yes) return;
        }
        SetBusy(true);
        row.Pending = true;
        List.Invalidate();
        if (action == "reset") { Status.Text = "Making a restore point..."; if (await RestorePoint.BeforeAsync("reset network") is { } rp) Log(rp); }
        Status.Text = row.Title + "...";
        string result = action switch
        {
            "flush" => await Task.Run(NetFix.FlushDns),
            "renew" => await Task.Run(NetFix.RenewIp),
            "reset" => await Task.Run(NetFix.Reset),
            _ => await Task.Run(() =>
            {
                var c = NetFix.Ping("1.1.1.1");
                var g = NetFix.Ping("8.8.8.8");
                return c == null && g == null ? "Can't reach the internet" : $"Cloudflare {(c is { } x ? $"{x} ms" : "no answer")}, Google {(g is { } y ? $"{y} ms" : "no answer")}";
            }),
        };
        row.Pending = false;
        Log("Network: " + result);
        SetBusy(false);
        await RefreshAsync();
        Status.Text = result;
    }

    void PickDns(Row row)
    {
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Body, ShowCheckMargin = true, ShowImageMargin = false };
        var now = adapters.FirstOrDefault() is { } a ? NetFix.ProviderOf(a) : "";
        foreach (var (name, servers, note) in NetFix.Providers)
        {
            var item = new ToolStripMenuItem($"{name}  ({note})") { Checked = name == now, Padding = new Padding(0, 4, 0, 4) };
            item.Click += async (_, _) =>
            {
                SetBusy(true);
                Status.Text = $"Switching DNS to {name}...";
                var why = await Task.Run(() => NetFix.SetDns(adapters, servers));
                Log(why == null ? $"Network: DNS set to {name}" : $"Network: couldn't set DNS, {why}");
                SetBusy(false);
                await RefreshAsync();
                Status.Text = why == null ? $"DNS is {name} now" : $"Couldn't switch DNS: {why}";
            };
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }
}

/// <summary>Battery: how much it holds compared to new, charge cycles, and Windows' full report. Only on PCs with a battery.</summary>
public sealed class BatteryPage : Page
{
    List<BatteryInfo> batteries = [];
    public override string Title => "Battery";

    public BatteryPage()
    {
        List.Mode = RowMode.Plain;
        List.ShowBars = true;
        List.EmptyText = "Reading the battery...";
        AddButton("Full report", false, () => Task.Run(BatteryReport.OpenFullReport));
        AddButton("Recheck", false, RefreshAsync);
        Subtitle = "How your battery is holding up";
        HeroValue = "...";
        HeroLabel = "reading battery";
    }

    public override HealthCheck? CheckHealth()
    {
        if (batteries.Count == 0) return new("Battery", "Reading the battery", 0, 0, Ready);
        int h = batteries.Min(b => b.Health);
        int pen = h >= 80 ? 0 : h >= 60 ? 4 : 8;
        return HealthScore.Level("Battery", $"Holds {h}% of what it did new", pen, Ready);
    }

    public override async Task RefreshAsync()
    {
        SetBusy(true);
        Status.Text = "Reading the battery report...";
        batteries = await Task.Run(BatteryReport.Read);
        var ps = SystemInformation.PowerStatus;
        var rows = new List<Row>();
        foreach (var b in batteries)
        {
            rows.Add(new Row
            {
                Title = b.Maker.Length > 0 ? $"{b.Maker} battery" : b.Name, Right = $"{b.Health}%", Bar = b.Health / 100f,
                RightColor = b.Health >= 80 ? Theme.Good : b.Health >= 60 ? Theme.Warning : Theme.Critical,
                BarColor = b.Health >= 80 ? null : Theme.Warning,
                Sub = $"Holds {b.FullMWh:N0} of {b.DesignMWh:N0} mWh it held new" + (b.Cycles is { } c ? $"  ·  {c:N0} charge cycles" : "") + (b.Chemistry.Length > 0 ? $"  ·  {b.Chemistry}" : ""),
                Warn = b.Health < 60 ? "Worn out, a new battery would last a lot longer" : null,
            });
        }
        if (ps.BatteryLifePercent is >= 0 and <= 1)
            rows.Add(new Row
            {
                Title = "Charge now", Right = $"{ps.BatteryLifePercent * 100:0}%", Bar = ps.BatteryLifePercent,
                Sub = ps.PowerLineStatus == PowerLineStatus.Online ? "Plugged in" : ps.BatteryLifeRemaining > 0 ? $"{TimeSpan.FromSeconds(ps.BatteryLifeRemaining):h\\h\\ mm\\m} left" : "On battery",
            });
        List.Rows = rows;
        List.EmptyText = "Couldn't read the battery";
        Status.Text = "";
        HeroValue = batteries.Count > 0 ? $"{batteries.Min(b => b.Health)}%" : "?";
        HeroLabel = batteries.Count > 0 ? "battery health, compared to new" : "couldn't read the battery";
        SetBusy(false);
        RaiseChanged();
    }
}

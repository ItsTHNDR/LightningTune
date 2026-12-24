using System.Drawing.Imaging;

namespace PcTuneUp;

public sealed class MainForm : Form
{
    readonly Header header = new();
    readonly TabBar tabs = new();
    readonly HomePage home = new();
    readonly List<Page> pages;
    readonly LogCard log = new();
    readonly FlatButton adminBtn = new() { Glyph = Theme.GlyphShield };
    readonly FlatButton gearBtn = new() { Glyph = Theme.GlyphSettings };
    readonly SettingsPanel settings;
    readonly DimOverlay overlay = new() { Visible = false };
    readonly UpdateToast toast = new() { Visible = false };
    readonly NotifyIcon tray = new();
    ReleaseInfo? newRelease;
    string? dismissedTag;
    DateTime lastUpdateCheck = DateTime.MinValue;
    readonly System.Windows.Forms.Timer updateTimer = new() { Interval = 60 * 60 * 1000 };
    bool checkingUpdate, holdMinimize;
    readonly bool startInTray;
    readonly System.Windows.Forms.Timer slide = new() { Interval = 10 };
    bool settingsOpen;
    readonly string? shotPath;
    readonly int shotTab;
    readonly bool shotDialog;

    Page Active => pages[tabs.Active];
    static TabHost StorageTab() { var s = new StorageState(); return new TabHost("Storage", new BigFilesPage(s), new FoldersPage(s), new DuplicatesPage(s), new EmptyFoldersPage(s)); }
    static string AdminText => Util.IsAdmin ? "Admin mode" : "Run as admin";

    public MainForm(string? shotPath = null, int shotTab = 0, bool shotDialog = false, bool startMinimized = false, bool startInTray = false)
    {
        pages =
        [
            home, new CleanerPage(), StorageTab(), new TabHost("Uninstaller", new UninstallerPage(), new BloatwarePage()), new TabHost("Startup", new StartupPage(), new ServicesPage()),
            new UpdatesPage(), new DriverUpdatesPage(), new TabHost("Shortcuts", new ShortcutsPage(), new ContextMenuPage()), new DiskHealthPage(), new NetworkPage(),
        ];
        if (BatteryReport.HasBattery) pages.Add(new BatteryPage());
        home.Others = pages.Skip(1).ToList();
        home.GoTo += p => tabs.Select(pages.IndexOf(p));
        this.shotPath = shotPath;
        this.shotTab = shotTab;
        this.shotDialog = shotDialog;
        Text = Program.AppName + (Util.IsAdmin ? " (Admin)" : "");
        Icon = AppIcon.Get() ?? Icon;
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(940), this.S(680));
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(Math.Min(this.S(1180), work.Width - this.S(40)), Math.Min(this.S(960), work.Height - this.S(60)));
        this.startInTray = startInTray;
        if (startInTray) { Opacity = 0; ShowInTaskbar = false; }   // starts hidden in the tray (Run on startup + Start in tray)
        else if (startMinimized) { WindowState = FormWindowState.Minimized; holdMinimize = true; }   // stays on the taskbar
        if (shotPath != null) Program.Shooting = true;
        if (Program.QuietShot) { StartPosition = FormStartPosition.Manual; Location = new Point(-20000, -20000); ShowInTaskbar = false; }   // screenshots render off-screen, nothing pops up

        // Admin button: relaunches elevated. Turns into a quiet label once we are admin.
        adminBtn.Text = AdminText;
        new ToolTip().SetToolTip(adminBtn, AdminText);
        adminBtn.Enabled = !Util.IsAdmin;
        adminBtn.Size = adminBtn.Measure();
        adminBtn.Click += (_, _) => { if (Util.RelaunchAsAdmin("--relaunch")) Quit(); };
        gearBtn.Size = gearBtn.Measure();
        gearBtn.Click += (_, _) => ToggleSettings(true);
        toast.Open += OpenUpdate;
        toast.Dismiss += () => { dismissedTag = newRelease?.Tag; toast.Visible = false; };
        SetUpTray();

        settings = new SettingsPanel(() => { foreach (var p in pages) p.Resort(); }, () => _ = pages[0].RefreshAsync(), ApplyTheme) { Visible = false };
        settings.CloseRequested += () => ToggleSettings(false);
        overlay.Click += (_, _) => ToggleSettings(false);
        slide.Tick += (_, _) => SlideStep();

        tabs.Pages = pages;
        Controls.AddRange([header, tabs, adminBtn, gearBtn, log, toast]);
        foreach (var p in pages)
        {
            p.Visible = p == pages[0];
            p.Log = line => log.Add(line);
            p.ScanFinished += () => _ = CheckUpdateAsync(false);   // a scan finished: quick look for a new release (at most every 10 min)
            p.Changed += () =>
            {
                if (p != home) home.Recalc();
                if (p == Active) SyncHeader();
                tabs.Invalidate();
            };
            Controls.Add(p);
        }
        Controls.Add(overlay);
        Controls.Add(settings);
        tabs.ActiveChanged += async _ =>
        {
            foreach (var p in pages) p.Visible = p == Active;
            SyncHeader();
            await Active.EnsureLoadedAsync();
        };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && settingsOpen) ToggleSettings(false); };

        Shown += async (_, _) =>
        {
            if (this.startInTray) HideToTray(quiet: true);
            if (this.shotPath == null) tray.Visible = true;   // always in the tray while open
            if (this.shotPath == null) ListenForShow();
            if (this.shotPath == null && AutoStart.Migrate()) log.Add("Fixed Run on startup, it starts with Windows again");   // old PcTuneUp entry was switched off
            if (this.shotPath == null) _ = CheckUpdateAsync(true);
            if (this.shotPath == null) { updateTimer.Tick += (_, _) => _ = CheckUpdateAsync(true); updateTimer.Tick += (_, _) => _ = BackgroundCheckAsync(); updateTimer.Start(); StartTrayStats(); }   // and every hour while it runs, tray included
            if (Program.StartNote != null) log.Add(Program.StartNote);
            if (this.shotPath == null) ReportAutoClean();   // screenshots don't use up the notice
            await home.EnsureLoadedAsync();
            var cleaner = pages[1].EnsureLoadedAsync();   // junk scan first, then everything else at once (driver check is slow)
            var rest = Task.WhenAll(pages.Skip(2).Where(p => p.LoadOnStart).Select(p => p.EnsureLoadedAsync()));
            if (this.shotPath == null) _ = ShowWhatsNew();
            await cleaner;
            await rest;
            if (this.shotPath == null)
            {
                AppSettings.Current.LastBackgroundCheck = DateTime.Now;   // opening the app is a check too
                AppSettings.Current.Save();
                if (this.startInTray) ReportChecks("Checked at startup");
            }
            if (this.shotPath != null) await Snap(this.shotPath);
        };
    }

    /// <summary>Once after an update (or a newer exe), shows this version's release notes.</summary>
    async Task ShowWhatsNew()
    {
        var s = AppSettings.Current;
        var now = Updater.Current.ToString(3);
        bool show = WhatsNew.ShouldShow(s.LastVersionSeen, Updater.Current, Program.JustUpdated);
        if (s.LastVersionSeen != now) { s.LastVersionSeen = now; s.Save(); }
        if (show) await WhatsNewDialog.ShowFor(this, true);
    }

    /// <summary>Tells you in the log if a scheduled auto-clean ran since you last opened the app.</summary>
    void ReportAutoClean()
    {
        var s = AppSettings.Current;
        var disk = AppSettings.Load();
        s.LastAutoClean = disk.LastAutoClean;
        s.LastAutoCleanFreed = disk.LastAutoCleanFreed;
        if (s.LastAutoClean is { } t && (s.LastSeenAutoClean == null || t > s.LastSeenAutoClean))
        {
            log.Add($"Auto-clean ran {t:MMM d}, {Util.Clock(t)} and freed {Report.Fmt(s.LastAutoCleanFreed)}");
            s.LastSeenAutoClean = t;
            s.Save();
        }
    }

    // ---- New update popup ----

    /// <summary>Looks for a newer release on GitHub. force = skip the 10 minute wait (app start). Never downloads anything.</summary>
    async Task CheckUpdateAsync(bool force)
    {
        if (checkingUpdate || (!force && DateTime.Now - lastUpdateCheck < TimeSpan.FromMinutes(10))) return;
        checkingUpdate = true;
        lastUpdateCheck = DateTime.Now;
        try { if (await Updater.CheckAsync() is { } rel) ShowUpdate(rel); }
        catch { /* offline or GitHub busy: try again after the next scan */ }
        finally { checkingUpdate = false; }
    }

    void ShowUpdate(ReleaseInfo rel)
    {
        bool fresh = newRelease?.Tag != rel.Tag;
        newRelease = rel;
        gearBtn.Dot = true;
        gearBtn.Invalidate();
        if (fresh) log.Add($"Update available: {Updater.Show(rel.Version)}, click the popup above the gear to update");
        if (dismissedTag == rel.Tag) return;
        toast.Version = Updater.Show(rel.Version);
        toast.Visible = true;
        PerformLayout();
        toast.BringToFront();
        toast.Invalidate();
        if (!Visible && fresh) tray.ShowBalloonTip(6000, "Update Available!", $"{Updater.Show(rel.Version)} is out. Open {Program.AppName} to update.", ToolTipIcon.Info);
    }

    /// <summary>Popup clicked: open Settings at Check for updates, which downloads it and turns into Update now.</summary>
    void OpenUpdate()
    {
        dismissedTag = newRelease?.Tag;
        toast.Visible = false;
        ToggleSettings(true);
        settings.RevealUpdates();
        _ = settings.CheckForUpdatesAsync();
    }

    // ---- Tray hover stats ----
    readonly System.Windows.Forms.Timer statsTimer = new() { Interval = 2000 };
    DateTime lastHover = DateTime.MinValue, lastStats = DateTime.MinValue;

    void StartTrayStats()
    {
        LiveStats.SampleCpu();
        statsTimer.Tick += (_, _) =>
        {
            LiveStats.SampleCpu();   // cheap; the GPU is only read while you hover
            if (DateTime.Now - lastHover < TimeSpan.FromSeconds(10)) UpdateTrayText();
        };
        statsTimer.Start();
        tray.MouseMove += (_, _) =>
        {
            lastHover = DateTime.Now;
            if (DateTime.Now - lastStats > TimeSpan.FromSeconds(1.5)) UpdateTrayText();
        };
    }

    void UpdateTrayText()
    {
        lastStats = DateTime.Now;
        try { tray.Text = AppSettings.Current.TrayStats ? LiveStats.TrayText(DiskHealthPage.LastTemps) : Program.AppName; }
        catch { tray.Text = Program.AppName; }
    }

    // ---- Background checks ----

    IEnumerable<Page> CheckPages() => pages.Where(p => p is UpdatesPage or DriverUpdatesPage or DiskHealthPage);

    /// <summary>Every hour: if a check is due (Settings > Background checks), looks for app updates, driver updates and disk problems.</summary>
    async Task BackgroundCheckAsync()
    {
        var s = AppSettings.Current;
        TimeSpan? every = s.BackgroundChecks switch { "Daily" => TimeSpan.FromDays(1), "Weekly" => TimeSpan.FromDays(7), _ => null };
        if (every == null || shotPath != null) return;
        if (s.LastBackgroundCheck is { } t && DateTime.Now - t < every) return;
        var targets = CheckPages().Where(p => !p.Busy).ToList();
        if (targets.Count == 0) return;
        s.LastBackgroundCheck = DateTime.Now;
        s.Save();
        await Task.WhenAll(targets.Select(p => p.Loaded ? p.RefreshAsync() : p.EnsureLoadedAsync()));
        ReportChecks("Background check");
    }

    /// <summary>Puts what needs you in the log, and in a tray note when the window is hidden.</summary>
    void ReportChecks(string what)
    {
        var needs = CheckPages().Select(p => p.CheckHealth()).Where(c => c is { Ready: true, Level: > 0 }).Select(c => c!.Detail).ToList();
        log.Add(needs.Count == 0 ? $"{what}: all good" : $"{what}: {string.Join(", ", needs)}");
        if (needs.Count > 0 && (!Visible || WindowState == FormWindowState.Minimized))
            tray.ShowBalloonTip(8000, $"{Program.AppName} found something", string.Join("\n", needs), ToolTipIcon.Info);
    }

    // ---- System tray ----

    void SetUpTray()
    {
        tray.Icon = AppIcon.Get() ?? SystemIcons.Application;
        tray.Text = Program.AppName;
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Body, ShowImageMargin = false };
        var open = new ToolStripMenuItem("Open " + Program.AppName) { Font = new Font(Theme.Body, FontStyle.Bold), Padding = new Padding(0, 4, 0, 4) };
        open.Click += (_, _) => RestoreFromTray();
        var exit = new ToolStripMenuItem("Exit") { Padding = new Padding(0, 4, 0, 4) };
        exit.Click += (_, _) => Quit();
        menu.Items.AddRange([open, exit]);
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) RestoreFromTray(); };
        tray.BalloonTipClicked += (_, _) => RestoreFromTray();
    }

    void HideToTray(bool quiet = false)
    {
        Hide();
        tray.Visible = true;
        var s = AppSettings.Current;
        if (!quiet && !s.TrayTipShown)
        {
            tray.ShowBalloonTip(5000, Program.AppName, "Still running down here. Click the icon to open it again.", ToolTipIcon.Info);
            s.TrayTipShown = true;
            s.Save();
        }
    }

    void RestoreFromTray()
    {
        if (!ShowInTaskbar) ShowInTaskbar = true;
        Opacity = 1;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();   // the tray icon stays, it's there the whole time the app runs
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized) holdMinimize = false;
        else if (Visible && !holdMinimize && shotPath == null && AppSettings.Current.MinimizeToTray) HideToTray();
    }

    /// <summary>Set by Quit: the X hides to the tray, this really exits (tray Exit, updates, Run as admin).</summary>
    bool quitting;
    public void Quit() { quitting = true; Close(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && shotPath == null && e.CloseReason == CloseReason.UserClosing && AppSettings.Current.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        base.OnFormClosing(e);
    }

    /// <summary>Opening the app again while it runs (Start menu, desktop) brings this window back instead of a second copy.</summary>
    void ListenForShow()
    {
        if (Program.ShowSignal is not { } signal) return;
        new Thread(() =>
        {
            while (signal.WaitOne())
            {
                if (IsDisposed || Disposing) return;
                try { BeginInvoke(RestoreFromTray); } catch { return; }
            }
        }) { IsBackground = true, Name = "show signal" }.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        tray.Visible = false;
        tray.Dispose();
        base.OnFormClosed(e);
    }

    void SyncHeader()
    {
        var p = Active;
        header.Subtitle = p.Subtitle;
        header.Badge = p.Badge;
        header.HeroValue = p.HeroValue;
        header.HeroLabel = p.HeroLabel;
        header.Invalidate();
    }

    int DrawerW => Math.Min(this.S(400), ClientSize.Width - this.S(80));

    void ToggleSettings(bool open)
    {
        if (open == settingsOpen) return;
        settingsOpen = open;
        if (open)
        {
            // Reflect what's really set in Windows
            AppSettings.Current.RunOnStartup = AutoStart.IsSet();
            AppSettings.Current.AutoClean = AutoCleanTask.Exists();
            settings.RefreshSummary();
            TakeSnapshot();
            overlay.Bounds = new Rectangle(Point.Empty, ClientSize);
            overlay.Visible = true;
            overlay.BringToFront();
            settings.Bounds = new Rectangle(ClientSize.Width, 0, DrawerW, ClientSize.Height);
            settings.Visible = true;
            settings.BringToFront();
            settings.Invalidate();
        }
        slide.Start();
    }

    /// <summary>Picture of the window behind the drawer (client area only; Form.DrawToBitmap would include the title bar).</summary>
    void TakeSnapshot()
    {
        var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
        using (var g = Graphics.FromImage(bmp)) g.Clear(Theme.Window);
        foreach (Control c in Controls.Cast<Control>().Reverse())
            if (c.Visible && c != overlay && c != settings && c.Width > 0 && c.Height > 0)
                c.DrawToBitmap(bmp, c.Bounds);
        overlay.Snapshot?.Dispose();
        overlay.Snapshot = bmp;
    }

    /// <summary>Switches the whole window to another theme right away.</summary>
    void ApplyTheme(Palette p)
    {
        Theme.Apply(p);
        Theme.Restyle(this);
        if (settingsOpen) { TakeSnapshot(); overlay.Invalidate(); }
    }

    void SlideStep()
    {
        int target = settingsOpen ? ClientSize.Width - DrawerW : ClientSize.Width;
        int x = settings.Left + (target - settings.Left) / 2;
        if (Math.Abs(target - x) <= 2) x = target;
        settings.Left = x;
        if (x == target)
        {
            slide.Stop();
            if (!settingsOpen) { settings.Visible = false; overlay.Visible = false; }
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (settings == null) return;
        int p = this.S(24), w = ClientSize.Width - p * 2, h = ClientSize.Height;
        header.Bounds = new Rectangle(p, p, w, this.S(64));
        int top = header.Bottom + this.S(20);

        // Sidebar: tabs on the left, Run as admin + settings at its bottom
        int side = this.S(216);
        int by = h - p - this.S(40);
        gearBtn.Location = new Point(p + side - gearBtn.Width, by);
        adminBtn.Text = AdminText;
        adminBtn.Size = new Size(gearBtn.Left - this.S(8) - p, this.S(40));
        if (adminBtn.Measure().Width > adminBtn.Width) adminBtn.Text = "Admin";
        adminBtn.Location = new Point(p, by);
        tabs.Bounds = new Rectangle(p, top, side, Math.Max(0, by - this.S(12) - top));
        int th = this.S(62) + toast.ArrowH;
        toast.Bounds = new Rectangle(p, by - this.S(6) - th, side, th);
        toast.ArrowX = gearBtn.Left + gearBtn.Width / 2 - p;

        int cx = p + side + this.S(20), cw = w - side - this.S(20);
        log.Bounds = new Rectangle(cx, h - p - this.S(86), cw, this.S(86));
        foreach (var pg in pages) pg.Bounds = new Rectangle(cx, top, cw, log.Top - this.S(16) - top);
        if (settingsOpen)
        {
            overlay.Bounds = new Rectangle(Point.Empty, ClientSize);
            settings.Bounds = new Rectangle(ClientSize.Width - DrawerW, 0, DrawerW, h);
        }
    }

    protected override bool ShowWithoutActivation => Program.QuietShot;   // off-screen screenshots never take focus

    // --screenshot path [tab] (tab 10 = settings, 11 = auto-clean picker, 12 = what's new, 13 = update popup, 14 = themes) / --screenshot-dialog path: save a preview image, then close
    async Task Snap(string path)
    {
        if (Environment.GetEnvironmentVariable("PCTUNEUP_SWITCH_THEME") is { } live) ApplyTheme(Themes.ByName(live));   // tests a live switch
        if (shotTab is 10 or 11)
        {
            ToggleSettings(true);
            await Task.Delay(600);
            if (shotTab == 10) await settings.CheckForUpdatesAsync();
            if (Environment.GetEnvironmentVariable("PCTUNEUP_SHOT_ARG") == "bottom") settings.ToBottom();
        }
        else
        {
            tabs.Select(Environment.GetEnvironmentVariable("PCTUNEUP_SHOT_PAGE") is { } sp ? int.Parse(sp) : shotTab);   // PAGE = past 9 (Battery)
            await Task.Delay(300);
            for (int i = 0; i < 600 && Active.Busy; i++) await Task.Delay(200);   // slow tabs (Big Files) finish first
            if (Environment.GetEnvironmentVariable("PCTUNEUP_SHOT_ARG") is { } arg) { Active.ShotPrep(arg); await Task.Delay(400); for (int i = 0; i < 900 && Active.Busy; i++) await Task.Delay(200); }
            if (shotTab == 13) { await CheckUpdateAsync(true); await Task.Delay(400); }   // update popup (run with PCTUNEUP_PRETEND_VERSION)
        }
        await Task.Delay(300);
        Form target = this;
        Form? dlg = null;
        if (shotDialog)
        {
            dlg = shotTab == 11 ? new AutoCleanPicker { StartPosition = FormStartPosition.Manual }
                : shotTab == 14 ? new ThemePicker(_ => { }) { StartPosition = FormStartPosition.Manual }
                : shotTab == 15 ? new CreateThemeDialog { StartPosition = FormStartPosition.Manual }
                : shotTab == 16 ? new IgnoredDialog { StartPosition = FormStartPosition.Manual }
                : shotTab == 12 ? new WhatsNewDialog("Updated to " + Updater.CurrentText,
                    WhatsNew.Lines(await Updater.NotesAsync(Environment.GetEnvironmentVariable("PCTUNEUP_NOTES_TAG") ?? "v0.1.2") ?? "")) { StartPosition = FormStartPosition.Manual }
                : new ConfirmDialog("Install 1 driver?", "Windows installs the drivers. Broken devices get Device Manager's scan for a driver. Your screen may flicker, some need a restart.",
                "The Recycle Bin gets emptied for good. No undo.") { StartPosition = FormStartPosition.Manual };
            dlg.Location = new Point(Left + (Width - dlg.Width) / 2, Top + (Height - dlg.Height) / 2);
            dlg.Show(this);
            target = dlg;
        }
        if (!Program.QuietShot) { target.TopMost = true; target.Activate(); }
        await Task.Delay(shotTab == 11 ? 4000 : 900);
        using var bmp = Program.QuietShot ? DrawClient(target) : CopyScreen(target);
        bmp.Save(path, ImageFormat.Png);
        dlg?.Close();
        Close();
    }

    /// <summary>Draws a window's inside (no title bar) without it being on screen. Children first-to-last = top-to-bottom.</summary>
    static Bitmap DrawClient(Form f)
    {
        var bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height);
        using (var g = Graphics.FromImage(bmp)) g.Clear(f.BackColor);
        var bg = new PaintEventArgs(Graphics.FromImage(bmp), new Rectangle(Point.Empty, f.ClientSize));
        try { typeof(Control).GetMethod("OnPaint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(f, [bg]); }   // the form's own painting (dialog titles)
        finally { bg.Graphics.Dispose(); }
        foreach (Control c in f.Controls.Cast<Control>().Reverse())
            if (c.Visible && c.Width > 0 && c.Height > 0) c.DrawToBitmap(bmp, c.Bounds);
        return bmp;
    }

    /// <summary>Copies the window off the screen, title bar included (PCTUNEUP_SHOT_SCREEN=1).</summary>
    static Bitmap CopyScreen(Form f)
    {
        var area = Theme.VisibleBounds(f);
        var bmp = new Bitmap(area.Width, area.Height);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return bmp;
    }
}

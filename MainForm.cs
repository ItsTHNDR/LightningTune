using System.Drawing.Imaging;

namespace PcTuneUp;

public sealed class MainForm : Form
{
    readonly Header header = new();
    readonly TabBar tabs = new();
    readonly List<Page> pages = [new CleanerPage(), new StartupPage(), new UpdatesPage(), new DriverUpdatesPage(), new ShortcutsPage(), new DiskHealthPage()];
    readonly LogCard log = new();
    readonly FlatButton adminBtn = new() { Glyph = Theme.GlyphShield };
    readonly FlatButton gearBtn = new() { Glyph = Theme.GlyphSettings };
    readonly SettingsPanel settings;
    readonly DimOverlay overlay = new() { Visible = false };
    readonly System.Windows.Forms.Timer slide = new() { Interval = 10 };
    bool settingsOpen;
    readonly string? shotPath;
    readonly int shotTab;
    readonly bool shotDialog;

    Page Active => pages[tabs.Active];
    static string AdminText => Util.IsAdmin ? "Running as admin" : "Run as admin";

    public MainForm(string? shotPath = null, int shotTab = 0, bool shotDialog = false, bool startMinimized = false)
    {
        this.shotPath = shotPath;
        this.shotTab = shotTab;
        this.shotDialog = shotDialog;
        Text = Program.AppName + (Util.IsAdmin ? " (Admin)" : "");
        Icon = AppIcon.Get() ?? Icon;
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(820), this.S(640));
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(this.S(1080), Math.Min(this.S(960), work.Height - this.S(60)));
        if (startMinimized) WindowState = FormWindowState.Minimized;

        // Admin button: relaunches elevated. Turns into a quiet label once we are admin.
        adminBtn.Text = AdminText;
        new ToolTip().SetToolTip(adminBtn, AdminText);
        adminBtn.Enabled = !Util.IsAdmin;
        adminBtn.Size = adminBtn.Measure();
        adminBtn.Click += (_, _) => { if (Util.RelaunchAsAdmin()) Close(); };
        gearBtn.Size = gearBtn.Measure();
        gearBtn.Click += (_, _) => ToggleSettings(true);

        settings = new SettingsPanel(() => { foreach (var p in pages) p.Resort(); }, () => _ = pages[0].RefreshAsync(), ApplyTheme) { Visible = false };
        settings.CloseRequested += () => ToggleSettings(false);
        overlay.Click += (_, _) => ToggleSettings(false);
        slide.Tick += (_, _) => SlideStep();

        tabs.Pages = pages;
        Controls.AddRange([header, tabs, adminBtn, gearBtn, log]);
        foreach (var p in pages)
        {
            p.Visible = p == pages[0];
            p.Log = line => log.Box.AppendText(line + "\r\n");
            p.Changed += () => { if (p == Active) SyncHeader(); PerformLayout(); tabs.Invalidate(); };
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
            if (Program.StartNote != null) log.Box.AppendText(Program.StartNote + "\r\n");
            ReportAutoClean();
            await pages[0].EnsureLoadedAsync();
            await Task.WhenAll(pages.Skip(1).Select(p => p.EnsureLoadedAsync()));   // fills the tab counts (driver check is slow, so all at once)
            if (this.shotPath != null) await Snap(this.shotPath);
        };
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
            log.Box.AppendText($"Auto-clean ran {t:MMM d, HH:mm} and freed {Report.Fmt(s.LastAutoCleanFreed)}\r\n");
            s.LastSeenAutoClean = t;
            s.Save();
        }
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
        int ty = header.Bottom + this.S(18);
        gearBtn.Location = new Point(p + w - gearBtn.Width, ty);
        // Admin button shows just the shield when the tabs need the room
        adminBtn.Text = AdminText;
        adminBtn.Size = adminBtn.Measure();
        if (tabs.NeededWidth(this.S(14)) > gearBtn.Left - this.S(26) - adminBtn.Width - p) { adminBtn.Text = ""; adminBtn.Size = adminBtn.Measure(); }
        adminBtn.Location = new Point(gearBtn.Left - this.S(10) - adminBtn.Width, ty);
        tabs.Bounds = new Rectangle(p, ty, adminBtn.Left - this.S(16) - p, this.S(40));
        log.Bounds = new Rectangle(p, h - p - this.S(86), w, this.S(86));
        int top = tabs.Bottom + this.S(14);
        foreach (var pg in pages) pg.Bounds = new Rectangle(p, top, w, log.Top - this.S(16) - top);
        if (settingsOpen)
        {
            overlay.Bounds = new Rectangle(Point.Empty, ClientSize);
            settings.Bounds = new Rectangle(ClientSize.Width - DrawerW, 0, DrawerW, h);
        }
    }

    // --screenshot path [tab] (tab 10 = settings, 11 = auto-clean picker) / --screenshot-dialog path: save a preview image, then close
    async Task Snap(string path)
    {
        if (Environment.GetEnvironmentVariable("PCTUNEUP_SWITCH_THEME") is { } live) ApplyTheme(Themes.ByName(live));   // tests a live switch
        if (shotTab is 10 or 11)
        {
            ToggleSettings(true);
            await Task.Delay(600);
            if (shotTab == 10) await settings.CheckForUpdatesAsync();
        }
        else tabs.Select(shotTab);
        await Task.Delay(300);
        Form target = this;
        Form? dlg = null;
        if (shotDialog)
        {
            dlg = shotTab == 11 ? new AutoCleanPicker { StartPosition = FormStartPosition.Manual }
                : new ConfirmDialog("Clean 5.2 GB?", "Deletes junk from 10 spots. Anything in use gets skipped.",
                "The Recycle Bin gets emptied for good. No undo.") { StartPosition = FormStartPosition.Manual };
            dlg.Location = new Point(Left + (Width - dlg.Width) / 2, Top + (Height - dlg.Height) / 2);
            dlg.Show(this);
            target = dlg;
        }
        target.TopMost = true;
        target.Activate();
        await Task.Delay(shotTab == 11 ? 4000 : 900);
        using var bmp = new Bitmap(target.Width, target.Height);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(target.Location, Point.Empty, target.Size);
        }
        catch { target.DrawToBitmap(bmp, new Rectangle(Point.Empty, target.Size)); }
        bmp.Save(path, ImageFormat.Png);
        dlg?.Close();
        Close();
    }
}

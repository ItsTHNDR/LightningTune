namespace PcTuneUp;

/// <summary>Right-side settings drawer. Every change saves right away.</summary>
public sealed class SettingsPanel : PaintedControl
{
    abstract record Item;
    sealed record HeaderItem(string Text) : Item;
    sealed record SwitchItem(string Title, string Desc, Func<bool> Get, Func<bool, bool> Set, Func<bool>? IsEnabled = null) : Item;
    sealed record ChoiceItem(string Title, string[] Options, Func<string> Get, Func<string, bool> Set, Func<bool>? IsEnabled = null) : Item;
    sealed record InfoItem(Func<string> Text) : Item;
    sealed record ActionItem(string Title, Func<string> Desc, Func<string> Button, Action Do, Func<bool>? IsEnabled = null) : Item;
    sealed record FolderListItem : Item;
    sealed record AppItem(MoreApp App) : Item;

    readonly List<Item> items;
    readonly List<(Rectangle Rect, Item? Item, string? Option)> hits = [];
    public event Action? CloseRequested;
    string? error;
    int hoverHit = -1;

    static AppSettings S => AppSettings.Current;

    int scroll, contentHeight;
    bool revealUpdates;
    int updatesY;

    /// <summary>Scrolls Check for updates into view next paint (the update popup opens the drawer there).</summary>
    public void RevealUpdates() { revealUpdates = true; Invalidate(); }

    /// <summary>Scrolls to the end (screenshots only).</summary>
    public void ToBottom()
    {
        using (var b = new Bitmap(Width, Height)) DrawToBitmap(b, ClientRectangle);   // finds out how long it is
        scroll = Math.Max(0, contentHeight - Height + this.S(60));
        Invalidate();
    }

    readonly Action foldersChanged;

    readonly Action<Palette> themeChanged;

    public SettingsPanel(Action onAutoSortChanged, Action onFoldersChanged, Action<Palette> onThemeChanged)
    {
        foldersChanged = onFoldersChanged;
        themeChanged = onThemeChanged;
        items =
        [
            new HeaderItem("GENERAL"),
            new SwitchItem("Always run as admin", "Asks for admin each time you open the app",
                () => S.AlwaysAdmin, v => { S.AlwaysAdmin = v; S.Save(); return true; }),
            new SwitchItem("Run on startup", "Opens LightningTune minimized when Windows starts",
                () => S.RunOnStartup, v =>
                {
                    if (!AutoStart.Set(v)) return Fail("Couldn't change the startup entry");
                    S.RunOnStartup = v; S.Save(); return true;
                }),
            new SwitchItem("Start in tray", "When Windows starts, it waits in the tray with no window",
                () => S.StartInTray, v => { S.StartInTray = v; S.Save(); return true; }, () => S.RunOnStartup),
            new SwitchItem("Close to tray", "Closing keeps it running next to the clock, Exit from the tray icon", () => S.CloseToTray, v => { S.CloseToTray = v; S.Save(); return true; }),
            new SwitchItem("Minimize to tray", "Minimizing hides it next to the clock",
                () => S.MinimizeToTray, v => { S.MinimizeToTray = v; S.Save(); return true; }),
            new SwitchItem("Live stats on tray icon", "Hover the tray icon for CPU, RAM and GPU",
                () => S.TrayStats, v => { S.TrayStats = v; S.Save(); return true; }),
            new SwitchItem("Auto sort", "Keeps every list in its chosen sort order",
                () => S.AutoSort, v => { S.AutoSort = v; S.Save(); if (v) onAutoSortChanged(); return true; }),

            new HeaderItem("APPEARANCE"),
            new ActionItem("Theme", () => Theme.Current.Name is "Dark" or "Light" ? Theme.Current.Name : $"{Theme.Current.Name}, {(Theme.Current.Dark ? "dark" : "light")}", () => "Change Theme", OpenThemes),

            new HeaderItem("BACKGROUND CHECKS"),
            new ChoiceItem("Check for problems", ["Off", "Daily", "Weekly"], () => S.BackgroundChecks, v => { S.BackgroundChecks = v; S.Save(); return true; }),
            new InfoItem(() => S.BackgroundChecks == "Off" ? "Off. It only checks when you open it"
                : "Looks for app updates, driver updates and disk problems while it sits in the tray, and pops a note when something needs you"
                  + (S.LastBackgroundCheck is { } bc ? $". Last check {bc:MMM d}, {Util.Clock(bc)}" : "")),

            new HeaderItem("SAFETY"),
            new SwitchItem("Restore point first", "Before drivers, disk fixes, removing apps, services or a network reset",
                () => S.RestorePointFirst, v => { S.RestorePointFirst = v; S.Save(); return true; }),
            new SwitchItem("Back up drivers first", "Saves the old driver before installing a new one",
                () => S.DriverBackupFirst, v => { S.DriverBackupFirst = v; S.Save(); return true; }),
            new ActionItem("Restore point", () => restoreText ?? (S.LastRestorePoint is { } rt ? $"Last one {rt:MMM d}, {Util.Clock(rt)}" : Util.IsAdmin ? "Make one now" : "Needs admin"),
                () => "Make one", MakeRestorePoint, () => Util.IsAdmin && !makingRestore),
            new ActionItem("System Restore", () => "Go back to an older restore point", () => "Open", RestorePoint.OpenSystemRestore),
            new ActionItem("Driver backups", () => "Saved drivers in Documents", () => "Open",
                () => { Directory.CreateDirectory(DriverBackup.Root); Util.ShowInExplorer(DriverBackup.Root); }),

            new HeaderItem("UPDATES"),
            new ActionItem("Check for updates", UpdateText, UpdateButton, UpdateClicked, () => upd is not (Upd.Checking or Upd.Downloading or Upd.Installing)),
            new ActionItem("What's new", () => $"What changed in {Updater.CurrentText}", () => "Show", () => { if (FindForm() is { } f) _ = WhatsNewDialog.ShowFor(f, false); }),
            new ActionItem("Ignored", () => AppSettings.Current.Ignored.Count is var n && n == 0 ? "Updates you hide show up here" : $"{n} update{(n == 1 ? "" : "s")} hidden", () => "Show",
                () => { using var d = new IgnoredDialog(); d.ShowDialog(FindForm()); Invalidate(); }),

            new HeaderItem("CLEANER"),
            new ActionItem("Your folders", () => "Extra junk folders to clean, like a render cache", () => "Add", () => AddFolder(onFoldersChanged)),
            new FolderListItem(),

            new HeaderItem("AUTO-CLEAN"),
            new SwitchItem("Auto-clean", "Cleans the junk you pick on a schedule",
                () => S.AutoClean, v =>
                {
                    bool ok = v ? AutoCleanTask.Register(S.AutoCleanFrequency, S.AutoCleanTime) : AutoCleanTask.Remove();
                    if (!ok) return Fail("Windows Task Scheduler said no");
                    S.AutoClean = v; S.Save(); return true;
                }),
            new ChoiceItem("How often", ["Daily", "Weekly", "Monthly"], () => S.AutoCleanFrequency,
                v => Reschedule(v, S.AutoCleanTime), () => S.AutoClean),
            new ChoiceItem("Time", ["09:00", "12:00", "18:00", "21:00"], () => S.AutoCleanTime,
                v => Reschedule(S.AutoCleanFrequency, v), () => S.AutoClean),
            new ActionItem("Customize", () => pickSummary, () => "Pick", OpenPicker),
            new InfoItem(ScheduleText),
            new InfoItem(() => S.LastAutoClean is { } t
                ? $"Last run {t:MMM d}, {Util.Clock(t)}, freed {Report.Fmt(S.LastAutoCleanFreed)}"
                : "Hasn't run yet"),

            new HeaderItem("MORE FROM ITSTHNDR"),
            .. MoreApp.All.Select(a => new AppItem(a)),
        ];
    }

    bool Fail(string message) { error = message; return false; }

    string? restoreText;
    bool makingRestore;

    async void MakeRestorePoint()
    {
        makingRestore = true;
        restoreText = "Making a restore point... (can take a minute)";
        Invalidate();
        var (_, line) = await Task.Run(() => RestorePoint.Make("made by hand"));
        restoreText = line;
        makingRestore = false;
        Invalidate();
    }

    // ---- Check for updates ----
    enum Upd { Idle, Checking, Latest, Downloading, Ready, Installing, Failed }
    Upd upd = Upd.Idle;
    ReleaseInfo? release;
    string? downloaded;
    int downloadPct;

    string UpdateText() => upd switch
    {
        Upd.Checking => "Checking for updates...",
        Upd.Latest => "You have the latest update",
        Upd.Downloading => $"Update available: {Updater.Show(release!.Version)}, downloading {downloadPct}%",
        Upd.Ready => $"Update available: {Updater.Show(release!.Version)}",
        Upd.Installing => "Updating, the app will restart...",
        Upd.Failed => "Couldn't check for updates",
        _ => $"You're on {Updater.CurrentText}",
    };

    string UpdateButton() => upd switch
    {
        Upd.Ready or Upd.Installing => "Update now",
        Upd.Checking or Upd.Downloading => "...",
        _ => "Check",
    };

    void UpdateClicked()
    {
        if (upd == Upd.Ready) InstallUpdate();
        else _ = CheckForUpdatesAsync();
    }

    /// <summary>Checks GitHub; if there's a newer release it downloads it right away.</summary>
    public async Task CheckForUpdatesAsync()
    {
        if (upd is Upd.Checking or Upd.Downloading or Upd.Installing) return;
        upd = Upd.Checking;
        error = null;
        Invalidate();
        try
        {
            release = await Updater.CheckAsync();
            if (release == null) { upd = Upd.Latest; Invalidate(); return; }
            upd = Upd.Downloading;
            downloadPct = 0;
            Invalidate();
            downloaded = await Updater.DownloadAsync(release, new Progress<int>(p => { downloadPct = p; Invalidate(); }));
            upd = Upd.Ready;
        }
        catch (HttpRequestException) { upd = Upd.Failed; Fail("No connection to GitHub, try again later"); }
        catch (Exception e) when (upd == Upd.Downloading) { upd = Upd.Failed; Fail("Download failed: " + e.Message); }
        catch (Exception e) { upd = Upd.Failed; Fail(e.Message); }
        Invalidate();
    }

    void InstallUpdate()
    {
        if (downloaded == null || !File.Exists(downloaded)) { upd = Upd.Idle; _ = CheckForUpdatesAsync(); return; }
        upd = Upd.Installing;
        Invalidate();
        Update();
        try
        {
            Updater.Install(downloaded);
            if (FindForm() is MainForm m) m.Quit(); else FindForm()?.Close();   // really exit so the update can swap the exe
        }
        catch (Exception e) { upd = Upd.Ready; Fail("Couldn't update: " + e.Message); Invalidate(); }
    }

    string pickSummary = "Pick which junk it deletes";

    /// <summary>Counts what auto-clean will delete (re-checked when the drawer opens).</summary>
    public void RefreshSummary()
    {
        var c = AutoClean.Candidates(S);
        pickSummary = $"Deletes {c.Count(S.AutoCleans)} of {c.Count} junk spots";
        Invalidate();
    }

    void OpenPicker()
    {
        using var dlg = new AutoCleanPicker();
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) RefreshSummary();
    }

    void AddFolder(Action changed)
    {
        using var dlg = new FolderBrowserDialog { Description = "Pick a junk folder. Everything inside it gets cleaned.", UseDescriptionForTitle = true };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        var path = dlg.SelectedPath.TrimEnd('\\');
        if (FolderGuard.WhyNot(path) is { } why) { Fail(why); return; }
        if (S.CustomFolders.Contains(path, StringComparer.OrdinalIgnoreCase)) { Fail("That folder is already in the list"); return; }
        S.CustomFolders.Add(path);
        S.Save();
        RefreshSummary();
        changed();
    }

    void OpenThemes()
    {
        using var dlg = new ThemePicker(p => SetTheme(p.Name));
        dlg.ShowDialog(FindForm());
        Invalidate();
    }

    void SetTheme(string name)
    {
        var p = Themes.ByName(name);
        S.Theme = p.Name;
        S.Save();
        themeChanged(p);
    }

    void RemoveFolder(string path)
    {
        S.CustomFolders.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        S.CleanerChoices.Remove("custom:" + path);
        S.Save();
        RefreshSummary();
        foldersChanged();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int max = Math.Max(0, contentHeight - Height + this.S(60));
        int next = Math.Clamp(scroll - e.Delta / 120 * this.S(48), 0, max);
        if (next != scroll) { scroll = next; hoverHit = -1; Invalidate(); }
    }

    static bool Reschedule(string freq, string time)
    {
        if (S.AutoClean && !AutoCleanTask.Register(freq, time)) return false;
        S.AutoCleanFrequency = freq;
        S.AutoCleanTime = time;
        S.Save();
        return true;
    }

    static string ScheduleText()
    {
        if (!S.AutoClean) return "Auto-clean is off";
        string when = S.AutoCleanFrequency switch
        {
            "Daily" => "every day",
            "Monthly" => "on the 1st of every month",
            _ => "every Sunday",
        };
        return $"Runs {when} at {Util.Clock(S.AutoCleanTime)}. If the PC is off, it runs next time it's on.";
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = hits.FindIndex(h => h.Rect.Contains(e.Location) && CanUse(h.Item));
        if (i != hoverHit) { hoverHit = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hoverHit = -1; Invalidate(); }

    static bool CanUse(Item? item) => item switch
    {
        SwitchItem s => s.IsEnabled?.Invoke() ?? true,
        ChoiceItem c => c.IsEnabled?.Invoke() ?? true,
        ActionItem a => a.IsEnabled?.Invoke() ?? true,
        _ => true,
    };

    protected override void OnMouseClick(MouseEventArgs e)
    {
        var hit = hits.FirstOrDefault(h => h.Rect.Contains(e.Location));
        if (hit.Rect.IsEmpty) return;
        if (hit.Item == null) { CloseRequested?.Invoke(); return; }
        if (!CanUse(hit.Item)) return;
        error = null;
        UseWaitCursor = true;
        if (hit.Item is ActionItem a) a.Do();
        else if (hit.Item is AppItem m) { if (!m.App.Open()) error = "Couldn't open the browser"; }
        else if (hit.Item is FolderListItem && hit.Option != null) RemoveFolder(hit.Option);
        else if (hit.Item is SwitchItem s) s.Set(!s.Get());
        else if (hit.Item is ChoiceItem c && hit.Option != null && hit.Option != c.Get() && !c.Set(hit.Option))
            error ??= "Couldn't update the schedule";
        UseWaitCursor = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        g.Clear(Theme.Panel);
        using (var pen = new Pen(Theme.Divider)) g.DrawLine(pen, 0, 0, 0, Height);
        hits.Clear();

        int pad = this.S(26), w = Width - pad * 2, y = this.S(24) - scroll;
        Theme.Text(g, "Settings", Theme.Title, Theme.TextPrimary, new Rectangle(pad, y, w, this.S(36)), TextFormatFlags.VerticalCenter);
        var close = new Rectangle(Width - pad - this.S(34), y + this.S(1), this.S(34), this.S(34));
        if (hoverHit == 0) Theme.FillRound(g, Theme.CardHover, close, this.S(8));
        Theme.Glyph(g, Theme.GlyphClose, Theme.TextSecondary, close);
        hits.Add((close, null, null));
        y += this.S(56);

        foreach (var item in items)
        {
            switch (item)
            {
                case HeaderItem h:
                    y += this.S(12);
                    Theme.Text(g, h.Text, Theme.Section, Theme.TextMuted, new Rectangle(pad, y, w, this.S(20)), TextFormatFlags.VerticalCenter);
                    y += this.S(26);
                    break;

                case SwitchItem s:
                {
                    bool en = CanUse(s), on = s.Get();
                    var row = new Rectangle(pad - this.S(10), y, w + this.S(20), this.S(62));
                    if (hits.Count == hoverHit && en) Theme.FillRound(g, Theme.CardHover, row, this.S(10));
                    hits.Add((row, s, null));
                    int sw = this.S(44), sh = this.S(24);
                    Theme.Text(g, s.Title, Theme.Name, en ? Theme.TextPrimary : Theme.TextMuted, new Rectangle(pad, y + this.S(9), w - sw - this.S(12), this.S(22)), TextFormatFlags.VerticalCenter);
                    Theme.Text(g, s.Desc, Theme.Small, en ? Theme.TextSecondary : Theme.TextMuted, new Rectangle(pad, y + this.S(31), w - sw - this.S(12), this.S(20)), TextFormatFlags.VerticalCenter);
                    var track = new RectangleF(pad + w - sw, y + (row.Height - sh) / 2f, sw, sh);
                    Theme.FillRound(g, !en ? Theme.Track : on ? Theme.Accent : Theme.SwitchOff, track, sh / 2f);
                    float k = sh - this.S(6);
                    using (var b = new SolidBrush(en ? Color.White : Theme.KnobMuted))
                        g.FillEllipse(b, on ? track.Right - this.S(3) - k : track.X + this.S(3), track.Y + this.S(3), k, k);
                    y += row.Height + this.S(2);
                    break;
                }

                case ChoiceItem c:
                {
                    bool en = CanUse(c);
                    Theme.Text(g, c.Title, Theme.Name, en ? Theme.TextPrimary : Theme.TextMuted, new Rectangle(pad, y + this.S(6), w, this.S(22)), TextFormatFlags.VerticalCenter);
                    var seg = new RectangleF(pad, y + this.S(32), w, this.S(36));
                    Theme.FillRound(g, Theme.Field, seg, this.S(9));
                    float ow = (seg.Width - this.S(6)) / c.Options.Length;
                    for (int i = 0; i < c.Options.Length; i++)
                    {
                        var opt = c.Options[i];
                        var r = new RectangleF(seg.X + this.S(3) + i * ow, seg.Y + this.S(3), ow, seg.Height - this.S(6));
                        bool sel = opt == c.Get();
                        if (sel) Theme.FillRound(g, en ? Theme.AccentButton : Theme.PillActive, r, this.S(7));
                        else if (hits.Count == hoverHit && en) Theme.FillRound(g, Theme.Track, r, this.S(7));
                        hits.Add((Rectangle.Round(r), c, opt));
                        Theme.Text(g, c.Title == "Time" ? Util.Clock(opt) : opt, Theme.Body, sel && en ? Color.White : en ? Theme.TextSecondary : Theme.TextMuted, Rectangle.Round(r),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                    y += this.S(78);
                    break;
                }

                case ActionItem a:
                {
                    if (a.Title == "Check for updates") updatesY = y + scroll;
                    var row = new Rectangle(pad - this.S(10), y, w + this.S(20), this.S(62));
                    bool en = CanUse(a);
                    string label = a.Button();
                    int bw = Math.Max(this.S(64), TextRenderer.MeasureText(label, Theme.Button).Width + this.S(28)), bh = this.S(30);
                    var btn = new Rectangle(pad + w - bw, y + (row.Height - bh) / 2, bw, bh);
                    Theme.FillRound(g, !en ? Theme.Track : hits.Count == hoverHit ? Theme.AccentButtonHover : Theme.AccentButton, btn, this.S(8));
                    hits.Add((btn, a, null));
                    Theme.Text(g, label, Theme.Button, en ? Color.White : Theme.TextMuted, btn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    Theme.Text(g, a.Title, Theme.Name, Theme.TextPrimary, new Rectangle(pad, y + this.S(9), w - bw - this.S(12), this.S(22)), TextFormatFlags.VerticalCenter);
                    Theme.Text(g, a.Desc(), Theme.Small, Theme.TextSecondary, new Rectangle(pad, y + this.S(31), w - bw - this.S(12), this.S(20)), TextFormatFlags.VerticalCenter);
                    y += row.Height + this.S(2);
                    break;
                }

                case AppItem m:
                {
                    int rh = this.S(62), size = this.S(36), tx = pad + size + this.S(14);
                    int bw = Math.Max(this.S(64), TextRenderer.MeasureText("Get", Theme.Button).Width + this.S(28)), bh = this.S(30);
                    var btn = new Rectangle(pad + w - bw, y + (rh - bh) / 2, bw, bh);
                    g.DrawImage(m.App.Icon(size), new Rectangle(pad, y + (rh - size) / 2, size, size));
                    Theme.FillRound(g, hits.Count == hoverHit ? Theme.AccentButtonHover : Theme.AccentButton, btn, this.S(8));
                    hits.Add((btn, m, null));
                    Theme.Text(g, "Get", Theme.Button, Color.White, btn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    int tw = btn.X - this.S(12) - tx;
                    Theme.Text(g, m.App.Name, Theme.Name, Theme.TextPrimary, new Rectangle(tx, y + this.S(9), tw, this.S(22)), TextFormatFlags.VerticalCenter);
                    Theme.Text(g, m.App.About, Theme.Small, Theme.TextSecondary, new Rectangle(tx, y + this.S(31), tw, this.S(20)), TextFormatFlags.VerticalCenter);
                    y += rh + this.S(2);
                    break;
                }

                case FolderListItem:
                    if (S.CustomFolders.Count == 0)
                    {
                        Theme.Text(g, "No folders added", Theme.Small, Theme.TextMuted, new Rectangle(pad, y, w, this.S(24)), TextFormatFlags.VerticalCenter);
                        y += this.S(30);
                    }
                    foreach (var path in S.CustomFolders.ToList())
                    {
                        var row = new Rectangle(pad, y, w, this.S(38));
                        Theme.FillRound(g, Theme.Field, row, this.S(8));
                        var x = new Rectangle(row.Right - this.S(34), row.Y + this.S(4), this.S(30), this.S(30));
                        if (hits.Count == hoverHit) Theme.FillRound(g, Theme.CardHover, x, this.S(7));
                        hits.Add((x, item, path));
                        Theme.Glyph(g, Theme.GlyphClose, Theme.TextSecondary, x);
                        TextRenderer.DrawText(g, path, Theme.Small,
                            new Rectangle(row.X + this.S(12), row.Y, row.Width - this.S(52), row.Height), Directory.Exists(path) ? Theme.TextPrimary : Theme.TextMuted,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                        y += row.Height + this.S(6);
                    }
                    y += this.S(4);
                    break;

                case InfoItem info:
                    TextRenderer.DrawText(g, info.Text(), Theme.Small, new Rectangle(pad, y + this.S(4), w, this.S(40)), Theme.TextSecondary,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    y += this.S(26) + (TextRenderer.MeasureText(info.Text(), Theme.Small).Width > w ? this.S(18) : 0);
                    break;
            }
        }

        if (error != null)
        {
            y += this.S(10);
            int d = this.S(8);
            using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, pad, y + this.S(6), d, d);
            Theme.Text(g, error, Theme.Small, Theme.TextPrimary, new Rectangle(pad + d + this.S(8), y, w - d - this.S(8), this.S(20)), TextFormatFlags.VerticalCenter);
            y += this.S(24);
        }
        contentHeight = y + scroll;
        if (revealUpdates)
        {
            revealUpdates = false;
            int max = Math.Max(0, contentHeight - Height + this.S(60));
            bool hidden = updatesY - scroll < 0 || updatesY - scroll + this.S(62) > Height - this.S(60);
            if (hidden) { scroll = Math.Clamp(updatesY - this.S(120), 0, max); Invalidate(); }
        }

        var foot = new Rectangle(0, Height - this.S(60), Width, this.S(60));
        using (var fb = new SolidBrush(Theme.Panel)) g.FillRectangle(fb, foot.X + 1, foot.Y, foot.Width, foot.Height);
        Theme.Text(g, "Settings save automatically", Theme.Small, Theme.TextMuted,
            new Rectangle(pad, Height - this.S(44), w, this.S(20)), TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Dimmed snapshot of the window behind the drawer; clicking it closes the drawer.</summary>
public sealed class DimOverlay : PaintedControl
{
    public Bitmap? Snapshot { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Snapshot != null) g.DrawImageUnscaled(Snapshot, 0, 0);
        using var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0));
        g.FillRectangle(b, ClientRectangle);
    }

    protected override void Dispose(bool disposing) { if (disposing) Snapshot?.Dispose(); base.Dispose(disposing); }
}

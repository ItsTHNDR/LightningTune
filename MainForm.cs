using System.Drawing.Imaging;

namespace PcTuneUp;

public sealed class MainForm : Form
{
    readonly List<JunkItem> items = Targets.All();
    readonly Header header = new();
    readonly DriveStrip drives = new();
    readonly JunkList list = new();
    readonly Label status = new()
    {
        AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        BackColor = Theme.Window, ForeColor = Theme.TextSecondary, Font = Theme.Body,
    };
    readonly FlatButton cleanBtn = new() { Text = "Clean selected", Primary = true };
    readonly FlatButton scanBtn = new() { Text = "Rescan" };
    readonly FlatButton copyBtn = new() { Text = "Copy report" };
    readonly LogCard log = new();
    readonly string? shotPath;
    readonly bool shotDialog;
    bool busy;

    public MainForm(string? shotPath = null, bool shotDialog = false)
    {
        this.shotPath = shotPath;
        this.shotDialog = shotDialog;
        Text = "PC TuneUp";
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(760), this.S(620));
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(this.S(960), Math.Min(this.S(940), work.Height - this.S(60)));

        foreach (var it in items) it.Selected = it.DefaultOn;
        list.Items = items;
        list.SelectionChanged += UpdateHero;
        log.Box.Text = "Tick what you want gone, then hit Clean selected. Nothing is deleted until you confirm.\r\n";

        foreach (var b in new[] { cleanBtn, scanBtn, copyBtn }) b.Size = b.Measure();
        Controls.AddRange([header, drives, list, status, cleanBtn, scanBtn, copyBtn, log]);

        scanBtn.Click += async (_, _) => await ScanAsync();
        cleanBtn.Click += async (_, _) => await CleanAsync();
        copyBtn.Click += (_, _) => { Clipboard.SetText(Report.Build(items, log.Box.Text)); status.Text = "Report copied to clipboard"; };
        Shown += async (_, _) =>
        {
            await ScanAsync();
            if (this.shotPath != null) await Snap(this.shotPath);
        };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int p = this.S(24), w = ClientSize.Width - p * 2, h = ClientSize.Height;
        header.Bounds = new Rectangle(p, p, w, this.S(64));
        drives.Bounds = new Rectangle(p, header.Bottom + this.S(20), w, this.S(64));
        log.Bounds = new Rectangle(p, h - p - this.S(86), w, this.S(86));
        int by = log.Top - this.S(16) - cleanBtn.Height;
        cleanBtn.Location = new Point(p + w - cleanBtn.Width, by);
        scanBtn.Location = new Point(cleanBtn.Left - this.S(10) - scanBtn.Width, by);
        copyBtn.Location = new Point(scanBtn.Left - this.S(10) - copyBtn.Width, by);
        status.Bounds = new Rectangle(p + this.S(4), by, copyBtn.Left - p - this.S(14), cleanBtn.Height);
        int top = drives.Bottom + this.S(16);
        list.Bounds = new Rectangle(p, top, w, by - this.S(16) - top);
    }

    /// <summary>Runs work on its own STA thread so the window stays responsive (shell calls want STA).</summary>
    static Task<T> OnSta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception e) { tcs.SetException(e); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }

    void SetBusy(bool on)
    {
        busy = on;
        cleanBtn.Enabled = scanBtn.Enabled = copyBtn.Enabled = list.Enabled = !on;
        UseWaitCursor = on;
    }

    long SelectedTotal() => items.Where(i => i.Selected && i.LastBlocker == null).Sum(i => i.LastSize);

    void UpdateHero()
    {
        if (busy) return;
        long found = items.Sum(i => i.LastSize);
        header.HeroValue = Report.Fmt(SelectedTotal());
        header.HeroLabel = $"selected to clean, {Report.Fmt(found)} found";
        header.Invalidate();
    }

    async Task ScanAsync()
    {
        SetBusy(true);
        header.Badge = null;
        header.HeroValue = "Scanning";
        header.HeroLabel = "checking junk spots...";
        header.Subtitle = $"{items.Count} junk spots";
        header.Invalidate();
        foreach (var it in items) list.Pending.Add(it);
        list.Invalidate();
        drives.Reload();

        foreach (var it in items)
        {
            status.Text = $"Scanning {it.Name}...";
            it.LastSize = await OnSta(it.Measure);
            it.LastBlocker = it.RunningBlocker();
            list.Pending.Remove(it);
            list.Invalidate();
        }

        header.Subtitle = $"{items.Count} junk spots, scanned {DateTime.Now:HH:mm}";
        status.Text = "Click a row to tick or untick it";
        SetBusy(false);
        UpdateHero();
    }

    async Task CleanAsync()
    {
        var picked = items.Where(i => i.Selected).ToList();
        if (picked.Count == 0) { status.Text = "Nothing ticked"; return; }

        string? warn = picked.Any(i => i is RecycleBinItem) ? "The Recycle Bin gets emptied for good. No undo." : null;
        using (var dlg = new ConfirmDialog($"Clean {Report.Fmt(SelectedTotal())}?",
                   $"Deletes junk from {picked.Count} spots. Anything in use gets skipped.", warn))
            if (dlg.ShowDialog(this) != DialogResult.Yes) return;

        SetBusy(true);
        var before = Report.FreeSpace();
        long freed = 0;
        log.Box.AppendText($"\r\n--- Clean {DateTime.Now:yyyy-MM-dd HH:mm} ---\r\n");
        foreach (var it in picked)
        {
            status.Text = $"Cleaning {it.Name}...";
            var r = await OnSta(it.Clean);
            freed += r.FreedBytes;
            log.Box.AppendText(r.SkippedReason != null
                ? $"{it.Name}: skipped, {r.SkippedReason}\r\n"
                : $"{it.Name}: freed {Report.Fmt(r.FreedBytes)}" +
                  (r.FilesInUse > 0 ? $" ({r.FilesInUse} files in use, left alone)" : "") + "\r\n");
        }
        var after = Report.FreeSpace();
        foreach (var (drive, b) in before)
            if (after.TryGetValue(drive, out var a) && a - b >= 1L << 20)
                log.Box.AppendText($"{drive} +{Report.Fmt(a - b)} (now {Report.Fmt(a)} free)\r\n");
        SetBusy(false);

        await ScanAsync();
        header.Badge = $"Freed {Report.Fmt(freed)}";
        header.Invalidate();
        status.Text = "Done, details in the log below";
    }

    // --screenshot / --screenshot-dialog: capture the window (or the confirm dialog) for a preview image
    async Task Snap(string path)
    {
        Form target = this;
        ConfirmDialog? dlg = null;
        if (shotDialog)
        {
            dlg = new ConfirmDialog($"Clean {Report.Fmt(SelectedTotal())}?",
                $"Deletes junk from {items.Count(i => i.Selected)} spots. Anything in use gets skipped.",
                "The Recycle Bin gets emptied for good. No undo.") { StartPosition = FormStartPosition.Manual };
            dlg.Location = new Point(Left + (Width - dlg.Width) / 2, Top + (Height - dlg.Height) / 2);
            dlg.Show(this);
            target = dlg;
        }
        target.TopMost = true;
        target.Activate();
        await Task.Delay(900);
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

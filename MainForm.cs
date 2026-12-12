using System.Drawing.Imaging;

namespace PcTuneUp;

public sealed class MainForm : Form
{
    readonly List<JunkItem> items = Targets.All();
    readonly ListView list = new()
    {
        View = View.Details, CheckBoxes = true, FullRowSelect = true,
        Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };
    readonly Button scanBtn = new() { Text = "Scan", AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
    readonly Button cleanBtn = new() { Text = "Clean selected", AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
    readonly Button copyBtn = new() { Text = "Copy report", AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
    readonly Label status = new() { AutoSize = true, Margin = new Padding(12, 10, 0, 0) };
    readonly TextBox log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Bottom, Height = 150, BackColor = SystemColors.Window,
    };
    readonly string? screenshotPath;
    bool busy;

    public MainForm(string? screenshotPath = null)
    {
        this.screenshotPath = screenshotPath;
        Text = "PC TuneUp";
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(860, 560);
        MinimumSize = new Size(600, 400);
        StartPosition = FormStartPosition.CenterScreen;

        list.Columns.Add("Junk", 240);
        list.Columns.Add("Size", 90, HorizontalAlignment.Right);
        list.Columns.Add("Note", 480);
        foreach (var it in items)
            list.Items.Add(new ListViewItem([it.Name, "...", it.Note]) { Checked = it.DefaultOn, Tag = it });
        list.ItemChecked += (_, _) => { if (!busy) UpdateTotal(); };
        log.Text = "Tick what you want gone, then hit Clean selected. Nothing is deleted until you confirm.\r\n";

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), WrapContents = false };
        bar.Controls.AddRange([scanBtn, cleanBtn, copyBtn, status]);

        // Fill first, then edges (WinForms docks the last-added control first).
        Controls.Add(list);
        Controls.Add(log);
        Controls.Add(bar);

        scanBtn.Click += async (_, _) => await ScanAsync();
        cleanBtn.Click += async (_, _) => await CleanAsync();
        copyBtn.Click += (_, _) => { Clipboard.SetText(Report.Build(items, log.Text)); status.Text = "Report copied"; };
        Shown += async (_, _) =>
        {
            await ScanAsync();
            if (this.screenshotPath != null) await SnapAndClose(this.screenshotPath);
        };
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
        scanBtn.Enabled = cleanBtn.Enabled = copyBtn.Enabled = list.Enabled = !on;
        UseWaitCursor = on;
    }

    IEnumerable<JunkItem> CheckedItems() => list.CheckedItems.Cast<ListViewItem>().Select(r => (JunkItem)r.Tag!);

    void UpdateTotal()
    {
        long total = CheckedItems().Where(i => i.LastBlocker == null).Sum(i => i.LastSize);
        status.Text = $"Selected: {Report.Fmt(total)}";
    }

    async Task ScanAsync()
    {
        SetBusy(true);
        status.Text = "Scanning...";
        foreach (ListViewItem row in list.Items)
        {
            var it = (JunkItem)row.Tag!;
            row.SubItems[1].Text = "...";
            it.LastSize = await OnSta(it.Measure);
            it.LastBlocker = it.RunningBlocker();
            row.SubItems[1].Text = Report.Fmt(it.LastSize);
            row.SubItems[2].Text = it.LastBlocker == null ? it.Note : $"Close {it.LastBlocker} to clean this";
            row.ForeColor = it.LastBlocker == null ? SystemColors.WindowText : Color.Gray;
        }
        SetBusy(false);
        UpdateTotal();
    }

    async Task CleanAsync()
    {
        var picked = CheckedItems().ToList();
        if (picked.Count == 0) { status.Text = "Nothing selected"; return; }

        long total = picked.Where(i => i.LastBlocker == null).Sum(i => i.LastSize);
        var msg = $"Delete about {Report.Fmt(total)} of junk from {picked.Count} items?";
        if (picked.Any(i => i is RecycleBinItem)) msg += "\n\nThe Recycle Bin gets emptied for good. No undo.";
        if (MessageBox.Show(this, msg, "PC TuneUp", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        SetBusy(true);
        var before = Report.FreeSpace();
        log.AppendText($"--- Clean {DateTime.Now:yyyy-MM-dd HH:mm} ---\r\n");
        foreach (var it in picked)
        {
            status.Text = $"Cleaning {it.Name}...";
            var r = await OnSta(it.Clean);
            log.AppendText(r.SkippedReason != null
                ? $"{it.Name}: skipped, {r.SkippedReason}\r\n"
                : $"{it.Name}: freed {Report.Fmt(r.FreedBytes)}" +
                  (r.FilesInUse > 0 ? $" ({r.FilesInUse} files in use, left alone)" : "") + "\r\n");
        }
        var after = Report.FreeSpace();
        foreach (var (drive, b) in before)
            if (after.TryGetValue(drive, out var a) && a - b >= 1L << 20)
                log.AppendText($"{drive} +{Report.Fmt(a - b)} (now {Report.Fmt(a)} free)\r\n");
        SetBusy(false);

        await ScanAsync();
        status.Text = "Done, see log below";
    }

    async Task SnapAndClose(string path)
    {
        TopMost = true;
        Activate();
        await Task.Delay(800);
        using var bmp = new Bitmap(Width, Height);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(Location, Point.Empty, Size);
        }
        catch { DrawToBitmap(bmp, new Rectangle(Point.Empty, Size)); }
        bmp.Save(path, ImageFormat.Png);
        Close();
    }
}

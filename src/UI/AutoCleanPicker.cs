namespace PcTuneUp;

/// <summary>Pick exactly which junk spots the scheduled auto-clean deletes. Separate from the Cleaner tab's ticks.</summary>
public sealed class AutoCleanPicker : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly List<JunkItem> items;
    readonly List<Row> rows = [];   // every spot; the list shows the ones in the picked tab
    readonly SegmentTabs cats = new();
    readonly RowList list = new() { Mode = RowMode.Check };
    readonly FlatButton save = new() { Text = "Save", Primary = true };
    readonly FlatButton cancel = new() { Text = "Cancel" };
    readonly FlatButton all = new() { Text = "Deselect all" };
    bool closed;

    public AutoCleanPicker()
    {
        var s = AppSettings.Current;
        items = AutoClean.Candidates(s);
        foreach (var it in items)
            rows.Add(new Row
            {
                Tag = it, Title = it.Name, Selected = s.AutoCleans(it), Pending = true,
                Sub = it is RecycleBinItem ? "Empties it for good, no undo" : it.Note,
            });

        Text = Program.AppName;
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(this.S(580), Math.Min(this.S(720), work.Height - this.S(80)));

        int p = this.S(24);
        cats.Bounds = new Rectangle(p, this.S(92), ClientSize.Width - p * 2, this.S(46));
        list.Bounds = new Rectangle(p, this.S(150), ClientSize.Width - p * 2, ClientSize.Height - this.S(150) - this.S(88));
        foreach (var b in new[] { save, cancel, all }) b.Size = b.Measure();
        all.Width = Math.Max(all.Width, new FlatButton { Text = "Select all" }.Measure().Width);
        save.Location = new Point(ClientSize.Width - p - save.Width, ClientSize.Height - p - save.Height);
        cancel.Location = new Point(save.Left - this.S(10) - cancel.Width, save.Top);
        all.Location = new Point(p, save.Top);

        cats.ActiveChanged += _ => ShowTab();
        list.Toggled += _ => { SyncAll(); Invalidate(); };
        all.Click += (_, _) =>
        {
            bool on = !AllOn();
            foreach (var r in list.Rows) r.Selected = on;
            SyncAll();
            list.Invalidate();
            Invalidate();
        };
        save.Click += (_, _) =>
        {
            s.AutoCleanChoices = rows.ToDictionary(r => ((JunkItem)r.Tag!).Id, r => r.Selected);
            s.Save();
            DialogResult = DialogResult.OK;
            Close();
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.AddRange([cats, list, save, cancel, all]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        FormClosed += (_, _) => closed = true;
        UpdateTabs();
        ShowTab();
    }

    /// <summary>Same Disk / Browser / Driver / Windows tabs as the Cleaner.</summary>
    void ShowTab()
    {
        var c = (JunkCategory)cats.Active;
        list.Rows = rows.Where(r => ((JunkItem)r.Tag!).Category == c).ToList();
        list.EmptyText = "Nothing like this on this PC";
        list.ScrollToTop();
        list.Invalidate();
        SyncAll();
    }

    void UpdateTabs()
    {
        cats.Items = Enum.GetValues<JunkCategory>().Select(c =>
        {
            var mine = rows.Where(r => ((JunkItem)r.Tag!).Category == c).ToList();
            string note = mine.Count == 0 ? "" : $"{mine.Count(r => r.Selected)}/{mine.Count}";
            return (c.ToString(), note);
        }).ToList();
        cats.Invalidate();
    }

    bool AllOn() => list.Rows.Count > 0 && list.Rows.All(r => r.Selected);
    void SyncAll()
    {
        all.Text = AllOn() ? "Deselect all" : "Select all";
        all.Enabled = list.Rows.Count > 0;
        all.Invalidate();
        UpdateTabs();
    }

    /// <summary>Fills in sizes after the window shows; nothing is deleted here.</summary>
    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (var r in rows)
        {
            var it = (JunkItem)r.Tag!;
            it.LastSize = await Util.OnSta(it.Measure);
            if (closed) return;
            r.Right = Report.Fmt(it.LastSize);
            r.Pending = false;
            list.Invalidate();
            Invalidate();
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "What auto-clean deletes", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(18), w, this.S(34)));
        var picked = rows.Where(r => r.Selected).ToList();
        string size = rows.Any(r => r.Pending) ? "" : $", about {Report.Fmt(picked.Sum(r => ((JunkItem)r.Tag!).LastSize))} right now";
        Theme.Text(g, $"{picked.Count} of {rows.Count} spots{size}. Same safety rules as the Cleaner.", Theme.Body, Theme.TextSecondary,
            new Rectangle(p, this.S(56), w, this.S(24)));
    }
}

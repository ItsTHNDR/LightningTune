namespace PcTuneUp;

/// <summary>Pick exactly which junk spots the scheduled auto-clean deletes. Separate from the Cleaner tab's ticks.</summary>
public sealed class AutoCleanPicker : Form
{
    readonly List<JunkItem> items;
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
            list.Rows.Add(new Row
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
        ClientSize = new Size(this.S(560), this.S(660));

        int p = this.S(24);
        list.Bounds = new Rectangle(p, this.S(96), ClientSize.Width - p * 2, ClientSize.Height - this.S(96) - this.S(88));
        foreach (var b in new[] { save, cancel, all }) b.Size = b.Measure();
        all.Width = Math.Max(all.Width, new FlatButton { Text = "Select all" }.Measure().Width);
        save.Location = new Point(ClientSize.Width - p - save.Width, ClientSize.Height - p - save.Height);
        cancel.Location = new Point(save.Left - this.S(10) - cancel.Width, save.Top);
        all.Location = new Point(p, save.Top);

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
            s.AutoCleanChoices = list.Rows.ToDictionary(r => ((JunkItem)r.Tag!).Id, r => r.Selected);
            s.Save();
            DialogResult = DialogResult.OK;
            Close();
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.AddRange([list, save, cancel, all]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        FormClosed += (_, _) => closed = true;
        SyncAll();
    }

    bool AllOn() => list.Rows.All(r => r.Selected);
    void SyncAll() => all.Text = AllOn() ? "Deselect all" : "Select all";

    /// <summary>Fills in sizes after the window shows; nothing is deleted here.</summary>
    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        long max = 1;
        foreach (var r in list.Rows)
        {
            var it = (JunkItem)r.Tag!;
            it.LastSize = await Util.OnSta(it.Measure);
            if (closed) return;
            max = Math.Max(max, it.LastSize);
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
        var picked = list.Rows.Where(r => r.Selected).ToList();
        string size = list.Rows.Any(r => r.Pending) ? "" : $", about {Report.Fmt(picked.Sum(r => ((JunkItem)r.Tag!).LastSize))} right now";
        Theme.Text(g, $"{picked.Count} of {list.Rows.Count} spots{size}. Same safety rules as the Cleaner.", Theme.Body, Theme.TextSecondary,
            new Rectangle(p, this.S(56), w, this.S(24)));
    }
}

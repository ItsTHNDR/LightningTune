namespace PcTuneUp;

/// <summary>Updates you ignored, and which tab each came from. Tick some and hit Stop ignoring to bring them back.</summary>
public sealed class IgnoredDialog : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly RowList list = new() { Mode = RowMode.Check, EmptyText = "Nothing ignored. Hit Ignore on an App or Driver update to hide it here." };
    readonly FlatButton unignore = new() { Text = "Stop ignoring", Primary = true };
    readonly FlatButton done = new() { Text = "Done" };

    public IgnoredDialog()
    {
        Text = Program.AppName;
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        ClientSize = new Size(this.S(600), this.S(520));

        int p = this.S(24);
        foreach (var b in new[] { unignore, done }) b.Size = b.Measure();
        unignore.Location = new Point(ClientSize.Width - p - unignore.Width, ClientSize.Height - p - unignore.Height);
        done.Location = new Point(unignore.Left - this.S(10) - done.Width, unignore.Top);
        list.Bounds = new Rectangle(p, this.S(88), ClientSize.Width - p * 2, unignore.Top - this.S(16) - this.S(88));
        list.Toggled += _ => Sync();
        unignore.Click += (_, _) =>
        {
            var picked = list.Rows.Where(r => r.Selected).Select(r => (IgnoredItem)r.Tag!).ToList();
            if (picked.Count == 0) return;
            Ignore.Remove(picked);
            Fill();
        };
        done.Click += (_, _) => Close();
        Controls.AddRange([list, unignore, done]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Fill();
    }

    void Fill()
    {
        list.Rows = AppSettings.Current.Ignored.OrderBy(i => i.Where).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(i => new Row
        {
            Tag = i, Title = i.Name, Right = i.Where,
            Sub = $"Was in {i.Where}  ·  {i.Detail}  ·  ignored {i.When:MMM d}",
        }).ToList();
        list.Invalidate();
        Sync();
    }

    void Sync()
    {
        unignore.Enabled = list.Rows.Any(r => r.Selected);
        unignore.Invalidate();
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "Ignored", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(18), w, this.S(34)));
        int n = list.Rows.Count;
        Theme.Text(g, n == 0 ? "Updates you ignore show up here." : $"{n} update{(n == 1 ? "" : "s")} hidden from their tabs. Tick and Stop ignoring to bring them back.",
            Theme.Body, Theme.TextSecondary, new Rectangle(p, this.S(54), w, this.S(22)));
    }
}

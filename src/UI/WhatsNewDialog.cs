namespace PcTuneUp;

/// <summary>"What's new" popup: shown once after an update, and from Settings.</summary>
public sealed class WhatsNewDialog : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly string title;
    readonly List<(bool Bullet, string Text)> lines;
    readonly FlatButton ok = new() { Text = "Nice", Primary = true };

    public WhatsNewDialog(string title, List<(bool Bullet, string Text)> lines)
    {
        this.title = title;
        this.lines = lines.Count > 0 ? lines : [(false, "Couldn't load the notes right now, but you're on the new version.")];
        Text = Program.AppName;
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;

        int w = this.S(480);
        ClientSize = new Size(w, BodyTop + BodyHeight(w) + this.S(84));
        ok.Size = ok.Measure();
        ok.Location = new Point(ClientSize.Width - this.S(24) - ok.Width, ClientSize.Height - this.S(24) - ok.Height);
        ok.Click += (_, _) => Close();
        Controls.Add(ok);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Escape or Keys.Enter) Close(); };
    }

    int BodyTop => this.S(68);
    int TextX => this.S(24) + this.S(18);

    int LineHeight(string text, int w) =>
        TextRenderer.MeasureText(text, Theme.Body, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + this.S(8);

    int BodyHeight(int clientW) => lines.Sum(l => LineHeight(l.Text, clientW - TextX - this.S(24)));

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    /// <summary>Fetches this version's notes from GitHub and shows them.</summary>
    public static async Task ShowFor(IWin32Window owner, bool justUpdated)
    {
        var tag = Updater.CurrentText;
        var body = await Updater.NotesAsync(Updater.CurrentTag);
        using var dlg = new WhatsNewDialog(justUpdated ? $"Updated to {tag}" : $"What's new in {tag}", WhatsNew.Lines(body ?? ""));
        dlg.ShowDialog(owner);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, title, Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        int y = BodyTop, textW = ClientSize.Width - TextX - p;
        foreach (var (bullet, text) in lines)
        {
            int h = LineHeight(text, textW);
            if (bullet)
            {
                int d = this.S(6);
                using var b = new SolidBrush(Theme.Accent);
                g.FillEllipse(b, p + this.S(2), y + this.S(8), d, d);
            }
            TextRenderer.DrawText(g, text, Theme.Body, new Rectangle(bullet ? TextX : p, y, bullet ? textW : w, h),
                bullet ? Theme.TextPrimary : Theme.TextSecondary, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            y += h;
        }
    }
}

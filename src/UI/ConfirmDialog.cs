namespace PcTuneUp;

/// <summary>Dark "are you sure" dialog in the app's style.</summary>
public sealed class ConfirmDialog : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly string title, body;
    readonly string? warning;
    readonly FlatButton ok = new() { Text = "Clean", Primary = true };
    readonly FlatButton cancel = new() { Text = "Cancel" };

    public ConfirmDialog(string title, string body, string? warning, string okText = "Clean")
    {
        this.title = title; this.body = body; this.warning = warning;
        ok.Text = okText;
        Text = Program.AppName;
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        ClientSize = new Size(this.S(440), this.S(warning == null ? 186 : 216));

        ok.Size = ok.Measure();
        cancel.Size = cancel.Measure();
        ok.Location = new Point(ClientSize.Width - this.S(24) - ok.Width, ClientSize.Height - this.S(24) - ok.Height);
        cancel.Location = new Point(ok.Left - this.S(10) - cancel.Width, ok.Top);
        ok.Click += (_, _) => { DialogResult = DialogResult.Yes; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.No; Close(); };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = null;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.No; Close(); } };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, title, Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        TextRenderer.DrawText(g, body, Theme.Body, new Rectangle(p, this.S(60), w, this.S(44)), Theme.TextSecondary,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        if (warning != null)
        {
            int d = this.S(8), y = this.S(106);
            using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, p, y + this.S(6), d, d);
            Theme.Text(g, warning, Theme.Body, Theme.TextPrimary, new Rectangle(p + d + this.S(8), y, w - d - this.S(8), this.S(20)));
        }
    }
}

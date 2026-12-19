namespace PcTuneUp;

/// <summary>Dark "are you sure" dialog in the app's style. Grows to fit its text.</summary>
public sealed class ConfirmDialog : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly string title, body;
    readonly string? warning;
    readonly FlatButton ok = new() { Text = "Clean", Primary = true };
    readonly FlatButton cancel = new() { Text = "Cancel" };
    int bodyH, warnH;
    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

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

        // Wider for long text, then as tall as the wrapped text needs
        int p = this.S(24);
        int width = body.Length + (warning?.Length ?? 0) > 120 ? this.S(520) : this.S(440);
        width = Math.Max(width, TextRenderer.MeasureText(title, Theme.Title).Width + p * 2 + this.S(8));
        int w = width - p * 2;
        bodyH = TextRenderer.MeasureText(body, Theme.Body, new Size(w, int.MaxValue), Wrap).Height;
        warnH = warning == null ? 0 : TextRenderer.MeasureText(warning, Theme.Body, new Size(w - this.S(16), int.MaxValue), Wrap).Height + this.S(10);
        ok.Size = ok.Measure();
        cancel.Size = cancel.Measure();
        ClientSize = new Size(width, this.S(62) + bodyH + warnH + this.S(28) + ok.Height + p);

        ok.Location = new Point(ClientSize.Width - p - ok.Width, ClientSize.Height - p - ok.Height);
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
        TextRenderer.DrawText(g, body, Theme.Body, new Rectangle(p, this.S(62), w, bodyH), Theme.TextSecondary, Wrap);
        if (warning != null)
        {
            int d = this.S(8), y = this.S(62) + bodyH + this.S(10);
            using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, p, y + this.S(6), d, d);
            TextRenderer.DrawText(g, warning, Theme.Body, new Rectangle(p + d + this.S(8), y, w - d - this.S(8), warnH), Theme.TextPrimary, Wrap);
        }
    }
}

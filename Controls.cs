using System.Drawing.Drawing2D;

namespace PcTuneUp;

/// <summary>Base for custom-painted controls: double buffered, anti-aliased.</summary>
public abstract class PaintedControl : Control
{
    protected PaintedControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Window;
    }

    protected Graphics Prep(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }
}

public sealed class FlatButton : PaintedControl
{
    public bool Primary { get; init; }
    /// <summary>Optional icon (Segoe Fluent/MDL2 glyph) drawn before the text, or alone if Text is empty.</summary>
    public string? Glyph { get; set; }
    bool hover, down;

    public FlatButton()
    {
        Cursor = Cursors.Hand;
        Font = Theme.Button;
    }

    public Size Measure()
    {
        if (string.IsNullOrEmpty(Text)) return new(this.S(40), this.S(40));
        int w = TextRenderer.MeasureText(Text, Font).Width + this.S(40);
        if (Glyph != null) w += this.S(24);
        return new(w, this.S(40));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        Color bg, fg;
        if (Primary)
        {
            bg = !Enabled ? Theme.AccentDisabled : down ? Theme.AccentButtonDown : hover ? Theme.AccentButtonHover : Theme.AccentButton;
            fg = Enabled ? Color.White : Theme.TextMuted;
        }
        else
        {
            bg = !Enabled ? Theme.Card : down ? Theme.ButtonDown : hover ? Theme.ButtonHover : Theme.ButtonBg;
            fg = Enabled ? Theme.TextPrimary : Theme.TextMuted;
        }
        Theme.FillRound(g, bg, new RectangleF(0, 0, Width - 1, Height - 1), this.S(9));
        if (Glyph == null) { Theme.Text(g, Text, Font, fg, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
        if (string.IsNullOrEmpty(Text)) { Theme.Glyph(g, Glyph, fg, ClientRectangle); return; }
        int textW = TextRenderer.MeasureText(Text, Font).Width;
        int total = this.S(26) + textW;
        int x = (Width - total) / 2;
        Theme.Glyph(g, Glyph, fg, new Rectangle(x, 0, this.S(20), Height));
        Theme.Text(g, Text, Font, fg, new Rectangle(x + this.S(26), 0, textW + this.S(4), Height), TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Dark style for right-click/drop-down menus.</summary>
public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.TextPrimary : Theme.TextMuted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = e.ImageRectangle;
        using var pen = new Pen(Theme.Accent, 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        g.DrawLines(pen, [
            new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.52f),
            new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f),
            new PointF(r.X + r.Width * 0.8f, r.Y + r.Height * 0.3f)]);
    }

    sealed class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Card;
        public override Color ImageMarginGradientBegin => Theme.Card;
        public override Color ImageMarginGradientMiddle => Theme.Card;
        public override Color ImageMarginGradientEnd => Theme.Card;
        public override Color MenuBorder => Theme.Divider;
        public override Color MenuItemBorder => Theme.CardHover;
        public override Color MenuItemSelected => Theme.CardHover;
        public override Color MenuItemSelectedGradientBegin => Theme.CardHover;
        public override Color MenuItemSelectedGradientEnd => Theme.CardHover;
        public override Color SeparatorDark => Theme.Divider;
        public override Color SeparatorLight => Theme.Divider;
        public override Color CheckBackground => Theme.Card;
        public override Color CheckSelectedBackground => Theme.CardHover;
        public override Color CheckPressedBackground => Theme.CardHover;
    }
}

/// <summary>Logo, title, subtitle on the left; the big "selected" number on the right.</summary>
public sealed class Header : PaintedControl
{
    public string Subtitle { get; set; } = "";
    public string? Badge { get; set; }   // e.g. "Freed 5.1 GB", shown with a green check
    public string HeroValue { get; set; } = "";
    public string HeroLabel { get; set; } = "";

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        int logo = this.S(46);
        var lr = new RectangleF(0, (Height - logo) / 2f, logo, logo);
        Logo.Draw(g, lr, Theme.AccentButton);   // app logo, tile in the theme color

        int x = logo + this.S(14);
        int heroW = this.S(260);
        Theme.Text(g, Program.AppName, Theme.Title, Theme.TextPrimary, new Rectangle(x, this.S(2), Width - x - heroW, this.S(34)));

        var sub = new Rectangle(x, this.S(36), Width - x - heroW, this.S(22));
        if (Badge != null)
        {
            int d = this.S(16);
            var cr = new RectangleF(x, sub.Y + (sub.Height - d) / 2f, d, d);
            using (var b = new SolidBrush(Theme.Good)) g.FillEllipse(b, cr);
            using (var pen = new Pen(Color.White, this.S(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, [
                    new PointF(cr.X + d * 0.27f, cr.Y + d * 0.52f),
                    new PointF(cr.X + d * 0.44f, cr.Y + d * 0.68f),
                    new PointF(cr.X + d * 0.74f, cr.Y + d * 0.34f)]);
            sub.X += d + this.S(8);
            Theme.Text(g, Badge, Theme.Body, Theme.TextPrimary, sub, TextFormatFlags.VerticalCenter);
        }
        else Theme.Text(g, Subtitle, Theme.Body, Theme.TextSecondary, sub, TextFormatFlags.VerticalCenter);

        var heroR = new Rectangle(Width - heroW, -this.S(4), heroW, this.S(48));
        Theme.Text(g, HeroValue, Theme.Hero, Theme.TextPrimary, heroR, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        Theme.Text(g, HeroLabel, Theme.Small, Theme.TextSecondary,
            new Rectangle(Width - heroW, this.S(42), heroW, this.S(20)), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>One card per fixed drive with a used-space meter. Under 10% free turns the meter amber with a "Low" label.</summary>
public sealed class DriveStrip : PaintedControl
{
    List<(string Name, long Free, long Total)> drives = [];
    readonly List<RectangleF> cards = [];
    int hover = -1;

    /// <summary>Pickable: click a card to choose that drive (Big Files). Selected gets an accent ring.</summary>
    public bool Pickable { get; init; }
    public string? Selected { get; set; }
    public event Action<string>? Picked;
    public IReadOnlyList<string> Names => drives.Select(d => d.Name).ToList();

    int At(Point p) => cards.FindIndex(c => c.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Pickable) return;
        int i = At(e.Location);
        if (i != hover) { hover = i; Cursor = i >= 0 && Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = At(e.Location);
        if (Pickable && Enabled && i >= 0) Picked?.Invoke(drives[i].Name);
    }

    public void Reload()
    {
        drives = [];
        foreach (var d in DriveInfo.GetDrives())
        {
            try { if (d.IsReady && d.DriveType == DriveType.Fixed) drives.Add((d.Name.TrimEnd('\\'), d.AvailableFreeSpace, d.TotalSize)); }
            catch { }
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        cards.Clear();
        if (drives.Count == 0) return;
        int gap = this.S(12);
        float w = (Width - gap * (drives.Count - 1)) / (float)drives.Count;
        for (int i = 0; i < drives.Count; i++)
        {
            var (name, free, total) = drives[i];
            var r = new RectangleF(i * (w + gap), 0, w, Height - 1);
            cards.Add(r);
            bool picked = Pickable && string.Equals(name, Selected, StringComparison.OrdinalIgnoreCase);
            Theme.FillRound(g, i == hover && Enabled ? Theme.CardHover : Theme.Card, r, this.S(12));
            if (picked)
            {
                using var path = Theme.Round(RectangleF.Inflate(r, -1, -1), this.S(11));
                using var pen = new Pen(Theme.Accent, this.S(2));
                g.DrawPath(pen, path);
            }

            int pad = this.S(16);
            bool low = total > 0 && free < total * 0.10;
            var line = new Rectangle((int)r.X + pad, this.S(10), (int)w - pad * 2, this.S(22));
            Theme.Text(g, name, Theme.Name, Theme.TextPrimary, line, TextFormatFlags.VerticalCenter);

            string freeText = (low ? "Low, " : "") + Report.Fmt(free) + " free";
            var size = TextRenderer.MeasureText(freeText, Theme.Small);
            Theme.Text(g, freeText, Theme.Small, low ? Theme.TextPrimary : Theme.TextSecondary, line, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            if (low)
            {
                int d = this.S(8);
                using var b = new SolidBrush(Theme.Warning);
                g.FillEllipse(b, line.Right - size.Width - d - this.S(2), line.Y + (line.Height - d) / 2f, d, d);
            }

            var bar = new RectangleF(r.X + pad, Height - this.S(22), w - pad * 2, this.S(8));
            Theme.FillRound(g, Theme.Track, bar, this.S(4));
            float used = total > 0 ? (float)(total - free) / total : 0;
            if (used > 0)
                Theme.FillRound(g, low ? Theme.Warning : Theme.Accent,
                    new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * used), bar.Height), this.S(4));
        }
    }
}

/// <summary>Rounded card that hosts a borderless dark TextBox (the log).</summary>
public sealed class LogCard : PaintedControl
{
    public TextBox Box { get; } = new()
    {
        Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.None, // wheel still scrolls
        BackColor = Theme.Card, ForeColor = Theme.TextSecondary, Font = Theme.Mono, TabStop = false,
    };

    public LogCard() { Controls.Add(Box); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Scrollbars(Box); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        int p = this.S(14);
        Box.Bounds = new Rectangle(p, this.S(10), Width - p - this.S(6), Height - this.S(20));
        base.OnLayout(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        Theme.FillRound(g, Theme.Card, new RectangleF(0, 0, Width - 1, Height - 1), this.S(14));
    }
}

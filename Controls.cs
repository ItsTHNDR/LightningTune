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
    bool hover, down;

    public FlatButton()
    {
        Cursor = Cursors.Hand;
        Font = Theme.Button;
    }

    public Size Measure() => new(TextRenderer.MeasureText(Text, Font).Width + this.S(40), this.S(40));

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
            bg = !Enabled ? Theme.Hex("#1F3550") : down ? Theme.AccentButtonDown : hover ? Theme.AccentButtonHover : Theme.AccentButton;
            fg = Enabled ? Color.White : Theme.TextMuted;
        }
        else
        {
            bg = !Enabled ? Theme.Card : down ? Theme.Hex("#242424") : hover ? Theme.Hex("#343434") : Theme.Hex("#2A2A2A");
            fg = Enabled ? Theme.TextPrimary : Theme.TextMuted;
        }
        Theme.FillRound(g, bg, new RectangleF(0, 0, Width - 1, Height - 1), this.S(9));
        Theme.Text(g, Text, Font, fg, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
        Theme.FillRound(g, Theme.AccentButton, lr, this.S(12));

        // Gauge glyph: half ring + needle
        using (var pen = new Pen(Color.White, this.S(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float pad = this.S(11);
            var ring = new RectangleF(lr.X + pad, lr.Y + pad + this.S(4), logo - pad * 2, logo - pad * 2);
            g.DrawArc(pen, ring, 180, 180);
            var c = new PointF(ring.X + ring.Width / 2, ring.Y + ring.Height / 2);
            g.DrawLine(pen, c, new PointF(c.X + ring.Width * 0.30f, c.Y - ring.Height * 0.30f));
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(dot, c.X - this.S(2.5f), c.Y - this.S(2.5f), this.S(5), this.S(5));
        }

        int x = logo + this.S(14);
        int heroW = this.S(260);
        Theme.Text(g, "PC TuneUp", Theme.Title, Theme.TextPrimary, new Rectangle(x, this.S(2), Width - x - heroW, this.S(34)));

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
        if (drives.Count == 0) return;
        int gap = this.S(12);
        float w = (Width - gap * (drives.Count - 1)) / (float)drives.Count;
        for (int i = 0; i < drives.Count; i++)
        {
            var (name, free, total) = drives[i];
            var r = new RectangleF(i * (w + gap), 0, w, Height - 1);
            Theme.FillRound(g, Theme.Card, r, this.S(12));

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

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScrollbars(Box); }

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

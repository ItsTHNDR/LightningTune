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

/// <summary>The junk rows: custom checkbox, name, note, size bar, size. Wheel to scroll.</summary>
public sealed class JunkList : PaintedControl
{
    static readonly Dictionary<string, string> AppNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["msedge"] = "Edge", ["chrome"] = "Chrome", ["AfterFX"] = "After Effects",
        ["Discord"] = "Discord", ["Unity"] = "Unity", ["Unity Hub"] = "Unity Hub",
    };

    public List<JunkItem> Items { get; set; } = [];
    public HashSet<JunkItem> Pending { get; } = [];
    public event Action? SelectionChanged;

    int scroll, hover = -1;
    int RowH => this.S(56);
    int Pad => this.S(8);
    int MaxScroll => Math.Max(0, Items.Count * RowH + Pad * 2 - Height);

    public static string AppName(string process) => AppNames.TryGetValue(process, out var n) ? n : process;

    int IndexAt(Point p)
    {
        int i = (p.Y + scroll - Pad) / RowH;
        return p.Y + scroll - Pad >= 0 && i < Items.Count ? i : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scroll = Math.Clamp(scroll - e.Delta * RowH / 120, 0, MaxScroll);
        hover = IndexAt(e.Location);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { scroll = Math.Clamp(scroll, 0, MaxScroll); base.OnResize(e); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (i != hover) { hover = i; Cursor = i >= 0 && Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (!Enabled || i < 0) return;
        Items[i].Selected = !Items[i].Selected;
        SelectionChanged?.Invoke();
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var card = new RectangleF(0, 0, Width - 1, Height - 1);
        using var clip = Theme.Round(card, this.S(14));
        using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, clip);
        g.SetClip(clip);

        long max = Math.Max(1, Items.Count == 0 ? 1 : Items.Max(i => i.LastSize));
        int sizeW = this.S(78), barW = Math.Min(this.S(170), Width / 4), right = Width - this.S(22);
        int textX = this.S(56);
        int textW = right - sizeW - this.S(16) - barW - this.S(20) - textX;

        for (int i = 0; i < Items.Count; i++)
        {
            int top = Pad + i * RowH - scroll;
            if (top + RowH < 0 || top > Height) continue;
            var it = Items[i];
            bool blocked = it.LastBlocker != null;
            bool pending = Pending.Contains(it);

            if (i == hover && Enabled)
                Theme.FillRound(g, Theme.CardHover, new RectangleF(this.S(6), top + 1, Width - this.S(12), RowH - 2), this.S(10));
            else if (i > 0 && i - 1 != hover)
                using (var pen = new Pen(Theme.Divider, 1)) g.DrawLine(pen, textX, top, right, top);

            // Checkbox
            float cb = this.S(20);
            var cr = new RectangleF(this.S(20), top + (RowH - cb) / 2f, cb, cb);
            if (it.Selected)
            {
                Theme.FillRound(g, Theme.Accent, cr, this.S(6));
                using var pen = new Pen(Color.White, this.S(2.2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, [
                    new PointF(cr.X + cb * 0.26f, cr.Y + cb * 0.52f),
                    new PointF(cr.X + cb * 0.43f, cr.Y + cb * 0.69f),
                    new PointF(cr.X + cb * 0.75f, cr.Y + cb * 0.33f)]);
            }
            else
            {
                using var path = Theme.Round(new RectangleF(cr.X + 0.75f, cr.Y + 0.75f, cb - 1.5f, cb - 1.5f), this.S(6));
                using var pen = new Pen(Theme.Hex("#5A5A5A"), this.S(1.5f));
                g.DrawPath(pen, path);
            }

            // Name + note
            Theme.Text(g, it.Name, Theme.Name, blocked ? Theme.TextSecondary : Theme.TextPrimary,
                new Rectangle(textX, top + this.S(8), textW, this.S(22)), TextFormatFlags.VerticalCenter);
            var noteR = new Rectangle(textX, top + this.S(29), textW, this.S(20));
            if (blocked)
            {
                int d = this.S(8);
                using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, noteR.X, noteR.Y + (noteR.Height - d) / 2f, d, d);
                noteR.X += d + this.S(7);
                Theme.Text(g, $"{AppName(it.LastBlocker!)} is open, close it to clean this", Theme.Small, Theme.TextSecondary, noteR, TextFormatFlags.VerticalCenter);
            }
            else Theme.Text(g, it.Note, Theme.Small, Theme.TextSecondary, noteR, TextFormatFlags.VerticalCenter);

            // Size bar + size
            var bar = new RectangleF(right - sizeW - this.S(16) - barW, top + RowH / 2f - this.S(4), barW, this.S(8));
            Theme.FillRound(g, Theme.Track, bar, this.S(4));
            if (!pending && it.LastSize > 0)
            {
                float w = Math.Max(bar.Height, barW * (float)it.LastSize / max);
                Theme.FillRound(g, it.Selected && !blocked ? Theme.Accent : Theme.Hex("#5A5A5A"),
                    new RectangleF(bar.X, bar.Y, w, bar.Height), this.S(4));
            }
            Theme.Text(g, pending ? "..." : Report.Fmt(it.LastSize), Theme.Name,
                pending || it.LastSize == 0 ? Theme.TextMuted : Theme.TextPrimary,
                new Rectangle(right - sizeW, top, sizeW, RowH), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        // Thin scroll indicator
        if (MaxScroll > 0)
        {
            int content = Items.Count * RowH + Pad * 2;
            float th = Math.Max(this.S(30), Height * (float)Height / content);
            float ty = (Height - th) * scroll / MaxScroll;
            Theme.FillRound(g, Theme.Hex("#3C3C3C"), new RectangleF(Width - this.S(9), ty + this.S(6), this.S(4), th - this.S(12)), this.S(2));
        }
        g.ResetClip();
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

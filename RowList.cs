using System.Drawing.Drawing2D;

namespace PcTuneUp;

public sealed class Row
{
    public object? Tag { get; init; }
    public string Title { get; set; } = "";
    public string Sub { get; set; } = "";
    public string Right { get; set; } = "";
    public float Bar { get; set; } = -1;      // 0..1 share for the size bar, -1 = no bar
    public bool Selected { get; set; }
    public bool Dim { get; set; }             // grayed out (e.g. its app is open)
    public string? Warn { get; set; }         // amber-dot note shown instead of Sub
    public bool Pending { get; set; }         // shows "..." on the right
    public bool Locked { get; set; }          // can't be toggled
    public Color? RightColor { get; set; }    // e.g. green "Healthy"
    public Color? BarColor { get; set; }      // e.g. amber when a disk is nearly full
}

public enum RowMode { Check, Switch, Plain }   // Plain = info rows, nothing to toggle

/// <summary>Scrollable card of rows: checkbox (or on/off switch), title, note, optional size bar, right text.</summary>
public sealed class RowList : PaintedControl
{
    public List<Row> Rows { get; set; } = [];
    public RowMode Mode { get; set; } = RowMode.Check;
    public bool ShowBars { get; set; }
    public string EmptyText { get; set; } = "";
    public event Action<Row>? Toggled;

    int scroll, hover = -1;
    int RowH => this.S(56);
    int Pad => this.S(8);
    int MaxScroll => Math.Max(0, Rows.Count * RowH + Pad * 2 - Height);

    int IndexAt(Point p)
    {
        int y = p.Y + scroll - Pad;
        int i = y / RowH;
        return y >= 0 && i < Rows.Count ? i : -1;
    }

    public void ScrollToTop() { scroll = 0; Invalidate(); }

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
        if (i != hover)
        {
            hover = i;
            Cursor = i >= 0 && Enabled && !Rows[i].Locked && Mode != RowMode.Plain ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (!Enabled || Mode == RowMode.Plain || i < 0 || Rows[i].Locked || Rows[i].Pending) return;
        Rows[i].Selected = !Rows[i].Selected;
        Toggled?.Invoke(Rows[i]);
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

        if (Rows.Count == 0)
        {
            Theme.Text(g, EmptyText, Theme.Body, Theme.TextSecondary, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            g.ResetClip();
            return;
        }

        int right = Width - this.S(22);
        int rightW = Math.Clamp(Rows.Max(r => TextRenderer.MeasureText(r.Right, Theme.Name).Width) + this.S(6), this.S(70), this.S(300));
        int switchW = this.S(44), switchH = this.S(24);
        int textX = Mode == RowMode.Check ? this.S(56) : this.S(22);
        int rightEdge = Mode == RowMode.Switch ? right - switchW - this.S(16) : right;   // where right text ends
        int barW = ShowBars ? Math.Min(this.S(170), Width / 4) : 0;
        int textW = rightEdge - rightW - (ShowBars ? barW + this.S(16) : 0) - this.S(20) - textX;

        for (int i = 0; i < Rows.Count; i++)
        {
            int top = Pad + i * RowH - scroll;
            if (top + RowH < 0 || top > Height) continue;
            var row = Rows[i];
            bool dim = row.Dim || row.Locked;

            if (i == hover && Enabled && !row.Locked && Mode != RowMode.Plain)
                Theme.FillRound(g, Theme.CardHover, new RectangleF(this.S(6), top + 1, Width - this.S(12), RowH - 2), this.S(10));
            else if (i > 0 && (i - 1 != hover || Mode == RowMode.Plain))
                using (var pen = new Pen(Theme.Divider, 1)) g.DrawLine(pen, textX, top, right, top);

            if (Mode == RowMode.Plain) { }
            else if (Mode == RowMode.Check) DrawCheck(g, row, new RectangleF(this.S(20), top + (RowH - this.S(20)) / 2f, this.S(20), this.S(20)));
            else DrawSwitch(g, row, new RectangleF(right - switchW, top + (RowH - switchH) / 2f, switchW, switchH));

            Theme.Text(g, row.Title, Theme.Name, dim ? Theme.TextSecondary : Theme.TextPrimary,
                new Rectangle(textX, top + this.S(8), textW, this.S(22)), TextFormatFlags.VerticalCenter);
            var noteR = new Rectangle(textX, top + this.S(29), textW, this.S(20));
            if (row.Warn != null)
            {
                int d = this.S(8);
                using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, noteR.X, noteR.Y + (noteR.Height - d) / 2f, d, d);
                noteR.X += d + this.S(7);
                noteR.Width -= d + this.S(7);
                Theme.Text(g, row.Warn, Theme.Small, Theme.TextSecondary, noteR, TextFormatFlags.VerticalCenter);
            }
            else Theme.Text(g, row.Sub, Theme.Small, Theme.TextSecondary, noteR, TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis);

            if (ShowBars)
            {
                var bar = new RectangleF(rightEdge - rightW - this.S(16) - barW, top + RowH / 2f - this.S(4), barW, this.S(8));
                Theme.FillRound(g, Theme.Track, bar, this.S(4));
                if (!row.Pending && row.Bar > 0)
                    Theme.FillRound(g, row.BarColor ?? (row.Selected && !row.Dim ? Theme.Accent : Theme.Hex("#5A5A5A")),
                        new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, barW * row.Bar), bar.Height), this.S(4));
            }
            var rightText = row.Pending ? "..." : row.Right;
            Theme.Text(g, rightText, Theme.Name, row.Pending || dim ? Theme.TextMuted : row.RightColor ?? Theme.TextPrimary,
                new Rectangle(rightEdge - rightW, top, rightW, RowH), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        if (MaxScroll > 0)
        {
            int content = Rows.Count * RowH + Pad * 2;
            float th = Math.Max(this.S(30), Height * (float)Height / content);
            float ty = (Height - th) * scroll / MaxScroll;
            Theme.FillRound(g, Theme.Hex("#3C3C3C"), new RectangleF(Width - this.S(9), ty + this.S(6), this.S(4), th - this.S(12)), this.S(2));
        }
        g.ResetClip();
    }

    void DrawCheck(Graphics g, Row row, RectangleF cr)
    {
        float cb = cr.Width;
        if (row.Selected)
        {
            Theme.FillRound(g, row.Locked ? Theme.Hex("#3A4A5E") : Theme.Accent, cr, this.S(6));
            using var pen = new Pen(Color.White, this.S(2.2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [
                new PointF(cr.X + cb * 0.26f, cr.Y + cb * 0.52f),
                new PointF(cr.X + cb * 0.43f, cr.Y + cb * 0.69f),
                new PointF(cr.X + cb * 0.75f, cr.Y + cb * 0.33f)]);
        }
        else
        {
            using var path = Theme.Round(new RectangleF(cr.X + 0.75f, cr.Y + 0.75f, cb - 1.5f, cb - 1.5f), this.S(6));
            using var pen = new Pen(Theme.Hex(row.Locked ? "#3A3A3A" : "#5A5A5A"), this.S(1.5f));
            g.DrawPath(pen, path);
        }
    }

    void DrawSwitch(Graphics g, Row row, RectangleF r)
    {
        var on = row.Selected;
        var track = row.Locked ? (on ? Theme.Hex("#2B4566") : Theme.Hex("#333333")) : on ? Theme.Accent : Theme.Hex("#4A4A4A");
        Theme.FillRound(g, track, r, r.Height / 2);
        float k = r.Height - this.S(6);
        float kx = on ? r.Right - this.S(3) - k : r.X + this.S(3);
        using var b = new SolidBrush(row.Locked ? Theme.Hex("#9A9A9A") : Color.White);
        g.FillEllipse(b, kx, r.Y + this.S(3), k, k);
    }
}

/// <summary>Pill tabs with an optional count badge.</summary>
public sealed class TabBar : PaintedControl
{
    public List<Page> Pages { get; set; } = [];
    public int Active { get; private set; }
    public event Action<int>? ActiveChanged;
    int hover = -1;
    readonly List<Rectangle> rects = [];

    /// <summary>Width all tabs need with the given side padding per tab.</summary>
    public int NeededWidth(int pad) =>
        Pages.Sum(p => TextRenderer.MeasureText(p.Title, Theme.Button).Width + pad
            + (p.Count is { } c ? TextRenderer.MeasureText(c.ToString(), Theme.Small).Width + this.S(18) : 0)) + this.S(6) * Math.Max(0, Pages.Count - 1);

    void Measure()
    {
        rects.Clear();
        int x = 0, pad = this.S(32);
        while (pad > this.S(14) && NeededWidth(pad) > Width) pad -= this.S(2);   // squeeze when the window is narrow
        foreach (var p in Pages)
        {
            int w = TextRenderer.MeasureText(p.Title, Theme.Button).Width + pad;
            if (p.Count is { } c) w += TextRenderer.MeasureText(c.ToString(), Theme.Small).Width + this.S(18);
            rects.Add(new Rectangle(x, 0, w, Height));
            x += w + this.S(6);
        }
    }

    public void Select(int i)
    {
        if (i == Active || i < 0 || i >= Pages.Count) return;
        Active = i;
        Invalidate();
        ActiveChanged?.Invoke(i);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = rects.FindIndex(r => r.Contains(e.Location));
        if (i != hover) { hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e) => Select(rects.FindIndex(r => r.Contains(e.Location)));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        Measure();
        for (int i = 0; i < Pages.Count; i++)
        {
            var r = rects[i];
            bool active = i == Active;
            if (active) Theme.FillRound(g, Theme.Card, new RectangleF(r.X, r.Y, r.Width, r.Height - 1), this.S(10));
            else if (i == hover) Theme.FillRound(g, Theme.Hex("#1A1A1A"), new RectangleF(r.X, r.Y, r.Width, r.Height - 1), this.S(10));

            var p = Pages[i];
            int textW = TextRenderer.MeasureText(p.Title, Theme.Button).Width;
            var tr = new Rectangle(r.X + this.S(16), r.Y, textW + this.S(4), r.Height);
            Theme.Text(g, p.Title, Theme.Button, active ? Theme.TextPrimary : Theme.TextSecondary, tr, TextFormatFlags.VerticalCenter);
            if (p.Count is { } c)
            {
                var cs = c.ToString();
                int cw = TextRenderer.MeasureText(cs, Theme.Small).Width + this.S(10);
                var pill = new RectangleF(tr.Right + this.S(4), r.Y + (r.Height - this.S(20)) / 2f, cw, this.S(20));
                Theme.FillRound(g, active ? Theme.Hex("#333333") : Theme.Hex("#262626"), pill, this.S(10));
                Theme.Text(g, cs, Theme.Small, active ? Theme.TextPrimary : Theme.TextSecondary, Rectangle.Round(pill),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (active)
                Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + this.S(16), r.Bottom - this.S(4), textW, this.S(3)), this.S(1.5f));
        }
    }
}

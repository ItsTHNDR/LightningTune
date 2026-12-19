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
    /// <summary>A folder group (Big Files): ticking it ticks all of these, clicking its name opens it.</summary>
    public List<Row>? Children { get; set; }
    public bool Expanded { get; set; }
    /// <summary>File or folder the row is about: shows a folder button that opens it in Explorer.</summary>
    public string? OpenPath { get; set; }
    /// <summary>Shows an "Ignore" button right after the checkbox (App and Driver Updates).</summary>
    public bool CanIgnore { get; set; }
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
    /// <summary>The row's Ignore button was clicked.</summary>
    public event Action<Row>? IgnoreClicked;
    public bool Clickable { get; set; }       // Plain rows that open something (Home tab)
    public event Action<Row>? Clicked;
    /// <summary>Busy: nothing can be ticked or clicked, but the list still scrolls.</summary>
    public bool Frozen { get; set; }

    bool Hoverable(Row r) => Enabled && !Frozen && !r.Locked && (Mode != RowMode.Plain || Clickable);

    /// <summary>Rows as shown: open groups list their files under them.</summary>
    List<(Row Row, bool Child)> Shown()
    {
        var list = new List<(Row, bool)>(Rows.Count);
        foreach (var r in Rows)
        {
            list.Add((r, false));
            if (r.Children != null && r.Expanded) foreach (var c in r.Children) list.Add((c, true));
        }
        return list;
    }

    int Indent => this.S(28);

    int scroll, hover = -1;
    int RowH => this.S(56);
    int Pad => this.S(8);
    int MaxScroll => Math.Max(0, Shown().Count * RowH + Pad * 2 - Height);

    int IndexAt(Point p)
    {
        int y = p.Y + scroll - Pad;
        int i = y / RowH;
        return y >= 0 && i < Shown().Count ? i : -1;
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
        bool onFolder = OnFolder(i, e.Location) || OnIgnore(i, e.Location);
        if (i != hover || onFolder != hoverFolder)
        {
            hover = i;
            hoverFolder = onFolder;
            Cursor = onFolder || (i >= 0 && Hoverable(Shown()[i].Row)) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    bool hoverFolder;

    /// <summary>Is the point on row i's folder button? Same spot OnPaint draws it.</summary>
    int IgnoreW => TextRenderer.MeasureText("Ignore", Theme.Small).Width + this.S(18);
    bool AnyIgnore => Rows.Any(r => r.CanIgnore);
    Rectangle IgnoreRect(int top) => new(this.S(50), top + (RowH - this.S(24)) / 2, IgnoreW, this.S(24));

    /// <summary>Is the point on row i's Ignore button?</summary>
    bool OnIgnore(int i, Point p)
    {
        var shown = Shown();
        if (i < 0 || i >= shown.Count || !shown[i].Row.CanIgnore || shown[i].Row.Pending) return false;
        return IgnoreRect(Pad + i * RowH - scroll).Contains(p);
    }

    bool OnFolder(int i, Point p)
    {
        var shown = Shown();
        if (i < 0 || i >= shown.Count || shown[i].Row.OpenPath == null) return false;
        int right = Width - this.S(22);
        int edge = Mode == RowMode.Switch ? right - this.S(44) - this.S(16) : right;
        int top = Pad + i * RowH - scroll;
        return new Rectangle(edge - this.S(32), top + (RowH - this.S(32)) / 2, this.S(32), this.S(32)).Contains(p);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverFolder = false; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (OnFolder(i, e.Location)) { Util.ShowInExplorer(Shown()[i].Row.OpenPath!); return; }   // works while busy too, it only opens Explorer
        if (OnIgnore(i, e.Location) && Enabled && !Frozen) { IgnoreClicked?.Invoke(Shown()[i].Row); return; }
        if (i < 0 || !Enabled || Frozen) return;
        var (row, child) = Shown()[i];
        if (Mode == RowMode.Plain) { if (Clickable) Clicked?.Invoke(row); return; }
        if (row.Locked || row.Pending) return;
        if (row.Children != null && e.X > this.S(50))   // folder name: open or close it
        {
            row.Expanded = !row.Expanded;
            scroll = Math.Clamp(scroll, 0, MaxScroll);
            hover = IndexAt(e.Location);
            Invalidate();
            return;
        }
        if (row.Children != null)
        {
            bool on = !row.Children.Where(c => !c.Locked).All(c => c.Selected);
            foreach (var c in row.Children) if (!c.Locked) c.Selected = on;
            row.Selected = on;
        }
        else
        {
            row.Selected = !row.Selected;
            if (child && Rows.FirstOrDefault(g => g.Children?.Contains(row) == true) is { } group)
                group.Selected = group.Children!.All(c => c.Selected);
        }
        Toggled?.Invoke(row);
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

        var shown = Shown();
        int right = Width - this.S(22);
        int rightW = Math.Clamp(shown.Max(r => TextRenderer.MeasureText(r.Row.Right, Theme.Name).Width) + this.S(6), this.S(70), this.S(300));
        int switchW = this.S(44), switchH = this.S(24);
        int baseX = Mode == RowMode.Check ? this.S(56) : this.S(22);
        if (Mode == RowMode.Check && AnyIgnore) baseX += IgnoreW + this.S(8);   // room for the Ignore button
        int rightEdge = Mode == RowMode.Switch ? right - switchW - this.S(16) : right;   // where right text ends
        int barW = ShowBars ? Math.Min(this.S(170), Width / 4) : 0;
        bool folders = shown.Any(r => r.Row.OpenPath != null);
        int folderX = rightEdge - this.S(32);   // folder button sits at the end, the rest moves left
        if (folders) rightEdge -= this.S(42);

        for (int i = 0; i < shown.Count; i++)
        {
            int top = Pad + i * RowH - scroll;
            if (top + RowH < 0 || top > Height) continue;
            var (row, child) = shown[i];
            bool dim = row.Dim || row.Locked;
            int indent = child ? Indent : 0;
            int textX = baseX + indent;

            if (i == hover && Hoverable(row))
                Theme.FillRound(g, Theme.CardHover, new RectangleF(this.S(6), top + 1, Width - this.S(12), RowH - 2), this.S(10));
            else if (i > 0 && (i - 1 != hover || !Hoverable(shown[i - 1].Row)))
                using (var pen = new Pen(Theme.Divider, 1)) g.DrawLine(pen, textX, top, right, top);

            if (Mode == RowMode.Plain) { }
            else if (Mode == RowMode.Check) DrawCheck(g, row, new RectangleF(this.S(20) + indent, top + (RowH - this.S(20)) / 2f, this.S(20), this.S(20)));
            else DrawSwitch(g, row, new RectangleF(right - switchW, top + (RowH - switchH) / 2f, switchW, switchH));
            if (row.CanIgnore && !row.Pending)
            {
                var ir = IgnoreRect(top);
                bool hot = i == hover && hoverFolder && ir.Contains(PointToClient(Cursor.Position));
                Theme.FillRound(g, hot ? Theme.Track : Theme.PillActive, ir, this.S(7));
                Theme.Text(g, "Ignore", Theme.Small, hot ? Theme.TextPrimary : Theme.TextSecondary, ir, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            if (row.Children != null)   // folder group: arrow before the name
            {
                Theme.Glyph(g, row.Expanded ? "" : "", Theme.TextSecondary, new Rectangle(textX - this.S(4), top + this.S(8), this.S(22), this.S(22)));
                textX += this.S(22);
            }
            int textW = rightEdge - rightW - (ShowBars ? barW + this.S(16) : 0) - this.S(20) - textX;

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
                bool on = row.Selected || row.Children?.Any(c => c.Selected) == true;
                if (!row.Pending && row.Bar > 0)
                    Theme.FillRound(g, row.BarColor ?? (on && !row.Dim ? Theme.Accent : Theme.BarIdle),
                        new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, barW * row.Bar), bar.Height), this.S(4));
            }
            if (row.OpenPath != null)
            {
                var fr = new Rectangle(folderX, top + (RowH - this.S(32)) / 2, this.S(32), this.S(32));
                bool hot = i == hover && hoverFolder;
                if (hot) Theme.FillRound(g, Theme.Track, fr, this.S(8));
                Theme.Glyph(g, "\uE838", hot ? Theme.TextPrimary : Theme.TextSecondary, fr);
            }
            var rightText = row.Pending ? "..." : row.Right;
            Theme.Text(g, rightText, Theme.Name, row.Pending || dim ? Theme.TextMuted : row.RightColor ?? Theme.TextPrimary,
                new Rectangle(rightEdge - rightW, top, rightW, RowH), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        if (MaxScroll > 0)
        {
            int content = shown.Count * RowH + Pad * 2;
            float th = Math.Max(this.S(30), Height * (float)Height / content);
            float ty = (Height - th) * scroll / MaxScroll;
            Theme.FillRound(g, Theme.Thumb, new RectangleF(Width - this.S(9), ty + this.S(6), this.S(4), th - this.S(12)), this.S(2));
        }
        g.ResetClip();
    }

    void DrawCheck(Graphics g, Row row, RectangleF cr)
    {
        float cb = cr.Width;
        if (!row.Selected && row.Children?.Any(c => c.Selected) == true)   // some files in the folder ticked
        {
            Theme.FillRound(g, Theme.Accent, cr, this.S(6));
            using var dash = new Pen(Color.White, this.S(2.2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(dash, cr.X + cb * 0.28f, cr.Y + cb / 2, cr.X + cb * 0.72f, cr.Y + cb / 2);
            return;
        }
        if (row.Selected)
        {
            Theme.FillRound(g, row.Locked ? Theme.AccentMuted : Theme.Accent, cr, this.S(6));
            using var pen = new Pen(Color.White, this.S(2.2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [
                new PointF(cr.X + cb * 0.26f, cr.Y + cb * 0.52f),
                new PointF(cr.X + cb * 0.43f, cr.Y + cb * 0.69f),
                new PointF(cr.X + cb * 0.75f, cr.Y + cb * 0.33f)]);
        }
        else
        {
            using var path = Theme.Round(new RectangleF(cr.X + 0.75f, cr.Y + 0.75f, cb - 1.5f, cb - 1.5f), this.S(6));
            using var pen = new Pen(row.Locked ? Theme.CheckBorderLocked : Theme.CheckBorder, this.S(1.5f));
            g.DrawPath(pen, path);
        }
    }

    void DrawSwitch(Graphics g, Row row, RectangleF r)
    {
        var on = row.Selected;
        var track = row.Locked ? (on ? Theme.AccentMuted : Theme.Track) : on ? Theme.Accent : Theme.SwitchOff;
        Theme.FillRound(g, track, r, r.Height / 2);
        float k = r.Height - this.S(6);
        float kx = on ? r.Right - this.S(3) - k : r.X + this.S(3);
        using var b = new SolidBrush(row.Locked ? Theme.KnobMuted : Color.White);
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

    int ItemH => this.S(42);
    int Gap => this.S(4);

    /// <summary>Height the sidebar needs to show every tab.</summary>
    public int NeededHeight => Pages.Count * (ItemH + Gap);

    void Measure()
    {
        rects.Clear();
        int y = 0;
        foreach (var _ in Pages)
        {
            rects.Add(new Rectangle(0, y, Width, ItemH));
            y += ItemH + Gap;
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
            else if (i == hover) Theme.FillRound(g, Theme.Panel, new RectangleF(r.X, r.Y, r.Width, r.Height - 1), this.S(10));

            var p = Pages[i];
            var tr = new Rectangle(r.X + this.S(18), r.Y, r.Width - this.S(18), r.Height);
            if (p.Count is { } c)
            {
                var cs = c.ToString();
                int cw = TextRenderer.MeasureText(cs, Theme.Small).Width + this.S(10);
                var pill = new RectangleF(r.Right - this.S(12) - cw, r.Y + (r.Height - this.S(20)) / 2f, cw, this.S(20));
                Theme.FillRound(g, active ? Theme.PillActive : Theme.ButtonBg, pill, this.S(10));
                Theme.Text(g, cs, Theme.Small, active ? Theme.TextPrimary : Theme.TextSecondary, Rectangle.Round(pill),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                tr.Width = (int)pill.X - this.S(6) - tr.X;
            }
            Theme.Text(g, p.Title, Theme.Button, active ? Theme.TextPrimary : Theme.TextSecondary, tr, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (active)
                Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + this.S(6), r.Y + this.S(11), this.S(3), r.Height - this.S(22)), this.S(1.5f));
        }
    }
}

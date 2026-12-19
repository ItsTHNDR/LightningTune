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
    /// <summary>Small accent dot in the corner (e.g. the gear when an update is out).</summary>
    public bool Dot { get; set; }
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
        if (Dot)
        {
            float d = this.S(10);
            var dr = new RectangleF(Width - d - this.S(5), this.S(5), d, d);
            using (var ring = new SolidBrush(bg)) g.FillEllipse(ring, RectangleF.Inflate(dr, this.S(2), this.S(2)));
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dr);
        }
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
        Logo.Draw(g, lr);   // same teal logo as the app icon, in every theme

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

/// <summary>
/// The log at the bottom: painted lines in a rounded card. The wheel (or dragging the thin bar) scrolls it, and it stops
/// at the last line. New lines keep it pinned to the bottom unless you scrolled up to read. Right-click to copy.
/// </summary>
public sealed class LogCard : PaintedControl
{
    readonly List<string> lines = [];
    readonly List<int> heights = [];
    int scroll, measuredW = -1, dragFrom = -1, dragScroll;
    bool hoverBar;

    public LogCard()
    {
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Body, ShowImageMargin = false };
        menu.Items.Add("Copy log", null, (_, _) => { if (lines.Count > 0) Clipboard.SetText(string.Join("\r\n", lines)); });
        menu.Items.Add("Clear", null, (_, _) => { lines.Clear(); heights.Clear(); scroll = 0; Invalidate(); });
        ContextMenuStrip = menu;
    }

    public IReadOnlyList<string> Lines => lines;

    /// <summary>Adds a line (or several, split on new lines).</summary>
    public void Add(string text)
    {
        bool atBottom = scroll >= MaxScroll - 2;
        foreach (var l in text.Replace("\r\n", "\n").Split('\n')) { lines.Add(l); heights.Add(-1); }
        if (atBottom) scroll = MaxScroll;
        Invalidate();
    }

    int PadX => this.S(14);
    int PadY => this.S(10);
    int TextW => Math.Max(10, Width - PadX - this.S(16));
    int LineH => TextRenderer.MeasureText("Ag", Theme.Mono).Height;
    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

    /// <summary>Wrapped height of each line, redone when the width changes.</summary>
    void Measure()
    {
        if (measuredW != TextW) { measuredW = TextW; for (int i = 0; i < heights.Count; i++) heights[i] = -1; }
        for (int i = 0; i < lines.Count; i++)
            if (heights[i] < 0)
                heights[i] = lines[i].Length == 0 ? LineH : Math.Max(LineH, TextRenderer.MeasureText(lines[i], Theme.Mono, new Size(TextW, int.MaxValue), Wrap).Height);
    }

    int ContentH { get { Measure(); return heights.Sum() + PadY * 2; } }
    int MaxScroll => Math.Max(0, ContentH - Height);

    protected override void OnResize(EventArgs e)
    {
        bool atBottom = scroll >= MaxScroll - 2;
        base.OnResize(e);
        scroll = atBottom ? MaxScroll : Math.Clamp(scroll, 0, MaxScroll);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int next = Math.Clamp(scroll - e.Delta / 120 * LineH * 2, 0, MaxScroll);
        if (next != scroll) { scroll = next; Invalidate(); }
    }

    RectangleF Thumb()
    {
        int content = ContentH;
        float th = Math.Max(this.S(20), Height * (float)Height / content);
        float ty = (Height - th) * scroll / Math.Max(1, MaxScroll);
        return new RectangleF(Width - this.S(12), ty, this.S(12), th);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && MaxScroll > 0 && Thumb().Contains(e.Location)) { dragFrom = e.Y; dragScroll = scroll; Capture = true; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragFrom >= 0)
        {
            float track = Height - Thumb().Height;
            scroll = Math.Clamp(dragScroll + (int)((e.Y - dragFrom) * MaxScroll / Math.Max(1f, track)), 0, MaxScroll);
            Invalidate();
            return;
        }
        bool h = MaxScroll > 0 && e.X >= Width - this.S(16);
        if (h != hoverBar) { hoverBar = h; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e) { dragFrom = -1; Capture = false; base.OnMouseUp(e); }
    protected override void OnMouseLeave(EventArgs e) { if (hoverBar) { hoverBar = false; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var card = new RectangleF(0, 0, Width - 1, Height - 1);
        using var clip = Theme.Round(card, this.S(14));
        using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, clip);
        g.SetClip(clip);
        Measure();
        int y = PadY - scroll;
        for (int i = 0; i < lines.Count; i++)
        {
            int h = heights[i];
            if (y + h > 0 && y < Height)
                TextRenderer.DrawText(g, lines[i], Theme.Mono, new Rectangle(PadX, y, TextW, h), Theme.TextSecondary, Wrap);
            y += h;
        }
        if (MaxScroll > 0)
        {
            var t = Thumb();
            Theme.FillRound(g, hoverBar || dragFrom >= 0 ? Theme.CheckBorder : Theme.Thumb,
                new RectangleF(Width - this.S(9), t.Y + this.S(6), this.S(4), t.Height - this.S(12)), this.S(2));
        }
        g.ResetClip();
    }
}

/// <summary>Row of tabs inside a page (Cleaner: Disk, Browser, Driver, Windows). Each tab can show a small note like a size.</summary>
public sealed class SegmentTabs : PaintedControl
{
    public List<(string Name, string Note)> Items { get; set; } = [];
    public int Active { get; private set; }
    public event Action<int>? ActiveChanged;
    readonly List<RectangleF> rects = [];
    int hover = -1;

    public void Select(int i)
    {
        if (i == Active || i < 0 || i >= Items.Count) return;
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
        rects.Clear();
        if (Items.Count == 0) return;
        var box = new RectangleF(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, Theme.Card, box, this.S(12));
        int pad = this.S(5);
        float w = (box.Width - pad * 2) / Items.Count;
        for (int i = 0; i < Items.Count; i++)
        {
            var r = new RectangleF(pad + i * w, pad, w, box.Height - pad * 2);
            rects.Add(r);
            bool active = i == Active;
            if (active) Theme.FillRound(g, Theme.PillActive, r, this.S(9));
            else if (i == hover) Theme.FillRound(g, Theme.CardHover, r, this.S(9));
            var (name, note) = Items[i];
            int nameW = TextRenderer.MeasureText(name, Theme.Button).Width;
            int noteW = note.Length > 0 ? TextRenderer.MeasureText(note, Theme.Small).Width + this.S(6) : 0;
            int x = (int)(r.X + (r.Width - nameW - noteW) / 2);
            Theme.Text(g, name, Theme.Button, active ? Theme.TextPrimary : Theme.TextSecondary, new Rectangle(x, (int)r.Y, nameW + this.S(4), (int)r.Height), TextFormatFlags.VerticalCenter);
            if (note.Length > 0)
                Theme.Text(g, note, Theme.Small, active ? Theme.TextSecondary : Theme.TextMuted, new Rectangle(x + nameW + this.S(6), (int)r.Y, noteW, (int)r.Height), TextFormatFlags.VerticalCenter);
            if (active) Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + r.Width / 2 - this.S(12), r.Bottom - this.S(5), this.S(24), this.S(3)), this.S(1.5f));
        }
    }
}

/// <summary>TextBox whose placeholder stays while it has focus (WinForms' own hides it on focus).</summary>
public sealed class HintTextBox : TextBox
{
    public string Hint { get; set { field = value; Invalidate(); } } = "";

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Only on paint messages: TextLength itself sends a message here, checking it on every message recurses forever
        bool paint = m.Msg == 0x000F, print = m.Msg is 0x0317 or 0x0318 && m.WParam != IntPtr.Zero;   // WM_PAINT, WM_PRINT(CLIENT) for screenshots
        if (!(paint || print) || Hint.Length == 0 || TextLength > 0) return;
        if (paint) { using var g = CreateGraphics(); DrawHint(g); }
        else { using var g = Graphics.FromHdc(m.WParam); DrawHint(g); }
    }

    void DrawHint(Graphics g) => TextRenderer.DrawText(g, Hint, Font, ClientRectangle, Theme.TextSecondary, BackColor,
        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (TextLength == 0) Invalidate(); }
}

/// <summary>Rounded search field with a magnifier and a clear button.</summary>
public sealed class SearchBox : PaintedControl
{
    public HintTextBox Box { get; } = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Card, ForeColor = Theme.TextPrimary, Font = Theme.Body };
    public event Action<string>? Changed;
    bool hoverClear;

    public SearchBox()
    {
        Controls.Add(Box);
        Cursor = Cursors.IBeam;
        Box.TextChanged += (_, _) => { Changed?.Invoke(Box.Text); Invalidate(); };
        Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && Box.TextLength > 0) { Box.Clear(); e.SuppressKeyPress = true; } };
    }

    public string Placeholder { get => Box.Hint; set => Box.Hint = value; }

    Rectangle ClearRect => new(Width - this.S(40), (Height - this.S(30)) / 2, this.S(30), this.S(30));

    protected override void OnLayout(LayoutEventArgs e)
    {
        int h = Box.PreferredHeight;
        Box.Bounds = new Rectangle(this.S(44), (Height - h) / 2, Math.Max(0, Width - this.S(44) - this.S(48)), h);
        base.OnLayout(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool h = Box.TextLength > 0 && ClearRect.Contains(e.Location);
        if (h != hoverClear) { hoverClear = h; Cursor = h ? Cursors.Hand : Cursors.IBeam; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hoverClear = false; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Box.TextLength > 0 && ClearRect.Contains(e.Location)) Box.Clear();
        Box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        Box.BackColor = Theme.Card;
        Box.ForeColor = Theme.TextPrimary;
        Theme.FillRound(g, Theme.Card, new RectangleF(0, 0, Width - 1, Height - 1), this.S(12));
        Theme.Glyph(g, "", Theme.TextSecondary, new Rectangle(this.S(12), 0, this.S(24), Height));
        if (Box.TextLength > 0)
        {
            if (hoverClear) Theme.FillRound(g, Theme.CardHover, ClearRect, this.S(8));
            Theme.Glyph(g, Theme.GlyphClose, Theme.TextSecondary, ClearRect);
        }
    }
}

/// <summary>"Update Available!" bubble that sits above the settings gear. Click opens the update, X hides it.</summary>
public sealed class UpdateToast : PaintedControl
{
    public string Version { get; set; } = "";
    /// <summary>Where the little arrow points (x inside this control), e.g. the gear's middle.</summary>
    public int ArrowX { get; set; }
    public event Action? Open, Dismiss;
    bool hover, hoverClose;

    public int ArrowH => this.S(9);
    Rectangle CloseRect => new(Width - this.S(36), this.S(9), this.S(28), this.S(28));

    public UpdateToast() { Cursor = Cursors.Hand; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool c = CloseRect.Contains(e.Location);
        if (!hover || c != hoverClose) { hover = true; hoverClose = c; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = hoverClose = false; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (CloseRect.Contains(e.Location)) Dismiss?.Invoke();
        else Open?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var fill = hover && !hoverClose ? Theme.AccentButtonHover : Theme.AccentButton;
        var bubble = new RectangleF(0, 0, Width - 1, Height - 1 - ArrowH);
        Theme.FillRound(g, fill, bubble, this.S(12));
        float ax = Math.Clamp(ArrowX, this.S(20), Width - this.S(20));
        using (var b = new SolidBrush(fill))
            g.FillPolygon(b, new PointF[] { new(ax - ArrowH, bubble.Bottom - 1), new(ax + ArrowH, bubble.Bottom - 1), new(ax, bubble.Bottom + ArrowH) });

        int pad = this.S(16), textW = Width - pad - this.S(40);
        Theme.Text(g, "Update Available!", Theme.Name, Color.White, new Rectangle(pad, this.S(10), textW, this.S(22)), TextFormatFlags.VerticalCenter);
        Theme.Text(g, $"{Version} is out, click to update", Theme.Small, Color.FromArgb(225, 255, 255, 255), new Rectangle(pad, this.S(32), textW, this.S(20)), TextFormatFlags.VerticalCenter);
        if (hoverClose) Theme.FillRound(g, Color.FromArgb(50, 255, 255, 255), CloseRect, this.S(8));
        Theme.Glyph(g, Theme.GlyphClose, Color.White, CloseRect);
    }
}

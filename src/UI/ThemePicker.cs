using System.Drawing.Drawing2D;

namespace PcTuneUp;

/// <summary>Theme window: 8 dark and 4 light themes as little app previews. Clicking one switches the app right away.</summary>
public sealed class ThemePicker : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly ThemeGrid grid = new();
    readonly FlatButton done = new() { Text = "Done", Primary = true };

    public ThemePicker(Action<Palette> apply)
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
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(this.S(720), Math.Min(this.S(680), work.Height - this.S(80)));

        int p = this.S(24);
        done.Size = done.Measure();
        done.Location = new Point(ClientSize.Width - p - done.Width, ClientSize.Height - p - done.Height);
        done.Click += (_, _) => Close();
        grid.Bounds = new Rectangle(p - this.S(4), this.S(84), ClientSize.Width - p * 2 + this.S(14), done.Top - this.S(14) - this.S(84));
        grid.Picked += pal =>
        {
            apply(pal);
            Theme.Restyle(this);
            Invalidate(true);
        };
        Controls.AddRange([grid, done]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Escape or Keys.Enter) Close(); };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "Themes", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(18), w, this.S(34)));
        Theme.Text(g, $"You're on {Theme.Current.Name}. Click one to switch, it changes right away.", Theme.Body, Theme.TextSecondary,
            new Rectangle(p, this.S(54), w, this.S(22)));
    }
}

/// <summary>Scrollable grid of theme previews, dark ones first.</summary>
public sealed class ThemeGrid : PaintedControl
{
    public event Action<Palette>? Picked;
    readonly List<(RectangleF Rect, Palette Pal)> cells = [];
    int scroll, hover = -1, contentH;
    const int Cols = 4;

    int MaxScroll => Math.Max(0, contentH - Height);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int next = Math.Clamp(scroll - e.Delta / 120 * this.S(60), 0, MaxScroll);
        if (next != scroll) { scroll = next; hover = -1; Invalidate(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = cells.FindIndex(c => c.Rect.Contains(e.Location));
        if (i != hover) { hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = cells.FindIndex(c => c.Rect.Contains(e.Location));
        if (i >= 0 && cells[i].Pal.Name != Theme.Current.Name) Picked?.Invoke(cells[i].Pal);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        cells.Clear();
        int m = this.S(4), gap = this.S(14), bar = this.S(10);
        float cw = (Width - m * 2 - bar - gap * (Cols - 1)) / (float)Cols;
        float ph = cw * 0.66f, ch = ph + this.S(30);
        int y = m - scroll;
        foreach (var (label, group) in new[] { ("DARK", Themes.All.Where(t => t.Dark).ToList()), ("LIGHT", Themes.All.Where(t => !t.Dark).ToList()) })
        {
            Theme.Text(g, label, Theme.Section, Theme.TextMuted, new Rectangle(m, y, Width, this.S(20)), TextFormatFlags.VerticalCenter);
            y += this.S(28);
            for (int i = 0; i < group.Count; i++)
            {
                var r = new RectangleF(m + i % Cols * (cw + gap), y + i / Cols * (ch + gap), cw, ph);
                bool sel = group[i].Name == Theme.Current.Name, hov = cells.Count == hover;
                cells.Add((new RectangleF(r.X, r.Y, r.Width, ch), group[i]));
                DrawCard(g, r, group[i], sel, hov);
            }
            y += (group.Count + Cols - 1) / Cols * (int)(ch + gap) + this.S(10);
        }
        contentH = y + scroll;

        if (MaxScroll > 0)
        {
            float th = Math.Max(this.S(30), Height * (float)Height / contentH);
            float ty = (Height - th) * scroll / MaxScroll;
            Theme.FillRound(g, Theme.Thumb, new RectangleF(Width - this.S(6), ty, this.S(4), th), this.S(2));
        }
    }

    /// <summary>A tiny LightningTune window in that theme's colors.</summary>
    void DrawCard(Graphics g, RectangleF r, Palette p, bool sel, bool hov)
    {
        Color C(string hex) => Theme.Hex(hex);
        if (sel || hov) Theme.FillRound(g, sel ? Theme.Accent : Theme.SwitchOff, RectangleF.Inflate(r, this.S(3), this.S(3)), this.S(12));
        Theme.FillRound(g, C(p.Window), r, this.S(10));

        float u = r.Width / 100f;   // layout unit
        // header: logo + title line
        Logo.Draw(g, new RectangleF(r.X + 6 * u, r.Y + 6 * u, 8 * u, 8 * u));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(g, C(p.TextPrimary), new RectangleF(r.X + 17 * u, r.Y + 8 * u, 22 * u, 3 * u), 1.5f * u);
        Theme.FillRound(g, C(p.TextSecondary), new RectangleF(r.Right - 18 * u, r.Y + 7 * u, 12 * u, 5 * u), 2 * u);

        // sidebar: one active tab with the accent bar
        float sy = r.Y + 20 * u;
        for (int i = 0; i < 4; i++)
        {
            var tab = new RectangleF(r.X + 5 * u, sy + i * 9 * u, 22 * u, 7 * u);
            if (i == 1)
            {
                Theme.FillRound(g, C(p.Card), tab, 2 * u);
                Theme.FillRound(g, C(p.Accent), new RectangleF(tab.X + 1.5f * u, tab.Y + 2 * u, 1.2f * u, 3 * u), 0.6f * u);
            }
            Theme.FillRound(g, C(i == 1 ? p.TextPrimary : p.TextSecondary), new RectangleF(tab.X + 5 * u, tab.Y + 2.8f * u, 12 * u, 1.6f * u), 0.8f * u);
        }

        // list card: checkboxes, names, size bars
        var card = new RectangleF(r.X + 31 * u, r.Y + 19 * u, r.Width - 37 * u, r.Height - 33 * u);
        Theme.FillRound(g, C(p.Card), card, 3 * u);
        for (int i = 0; i < 3; i++)
        {
            float ry = card.Y + 3.5f * u + i * 9 * u;
            var box = new RectangleF(card.X + 3 * u, ry, 4.5f * u, 4.5f * u);
            if (i < 2) Theme.FillRound(g, C(p.Accent), box, 1.2f * u);
            else using (var pen = new Pen(C(p.CheckBorder), Math.Max(1f, 0.5f * u))) { using var path = Theme.Round(box, 1.2f * u); g.DrawPath(pen, path); }
            Theme.FillRound(g, C(p.TextPrimary), new RectangleF(box.Right + 3 * u, ry + 0.4f * u, 16 * u, 1.6f * u), 0.8f * u);
            Theme.FillRound(g, C(p.TextSecondary), new RectangleF(box.Right + 3 * u, ry + 3 * u, 11 * u, 1.3f * u), 0.6f * u);
            var track = new RectangleF(card.Right - 22 * u, ry + 1.5f * u, 18 * u, 2 * u);
            Theme.FillRound(g, C(p.Track), track, u);
            Theme.FillRound(g, C(i < 2 ? p.Accent : p.BarIdle), new RectangleF(track.X, track.Y, track.Width * (0.85f - i * 0.25f), track.Height), u);
        }

        // buttons under the card
        Theme.FillRound(g, C(p.ButtonBg), new RectangleF(card.Right - 34 * u, r.Bottom - 11 * u, 14 * u, 6 * u), 1.5f * u);
        Theme.FillRound(g, C(p.AccentButton), new RectangleF(card.Right - 18 * u, r.Bottom - 11 * u, 18 * u, 6 * u), 1.5f * u);

        if (sel)
        {
            float d = this.S(20);
            var dot = new RectangleF(r.Right - d - this.S(6), r.Bottom - d - this.S(6), d, d);
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dot);
            using var pen = new Pen(Color.White, this.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [new PointF(dot.X + d * 0.27f, dot.Y + d * 0.52f), new PointF(dot.X + d * 0.44f, dot.Y + d * 0.68f), new PointF(dot.X + d * 0.74f, dot.Y + d * 0.34f)]);
        }
        Theme.Text(g, p.Name, sel ? Theme.Name : Theme.Body, sel ? Theme.TextPrimary : Theme.TextSecondary,
            new Rectangle((int)r.X, (int)r.Bottom + this.S(6), (int)r.Width, this.S(22)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

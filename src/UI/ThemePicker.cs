using System.Drawing.Drawing2D;

namespace PcTuneUp;

/// <summary>Theme window: Presets (8 dark, 4 light) and Custom (yours, plus Create Theme). Clicking one switches right away.</summary>
public sealed class ThemePicker : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    readonly SegmentTabs tabs = new() { Items = [("Presets", ""), ("Custom", "")] };
    readonly ThemeGrid grid = new();
    readonly FlatButton done = new() { Text = "Done", Primary = true };
    readonly Action<Palette> apply;

    public ThemePicker(Action<Palette> apply)
    {
        this.apply = apply;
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
        ClientSize = new Size(this.S(720), Math.Min(this.S(720), work.Height - this.S(80)));

        int p = this.S(24);
        done.Size = done.Measure();
        done.Location = new Point(ClientSize.Width - p - done.Width, ClientSize.Height - p - done.Height);
        done.Click += (_, _) => Close();
        tabs.Bounds = new Rectangle(p, this.S(86), ClientSize.Width - p * 2, this.S(44));
        int gy = this.S(144);
        grid.Bounds = new Rectangle(p - this.S(4), gy, ClientSize.Width - p * 2 + this.S(14), done.Top - this.S(14) - gy);
        tabs.ActiveChanged += i => { grid.CustomMode = i == 1; grid.Invalidate(); };
        if (AppSettings.Current.CustomThemes.Any(c => c.Name == Theme.Current.Name)) tabs.Select(1);   // open where your theme is
        grid.Picked += Use;
        grid.CreateClicked += () =>
        {
            using var d = new CreateThemeDialog();
            if (d.ShowDialog(this) != DialogResult.OK || d.Made is not { } made) return;
            AppSettings.Current.CustomThemes.Add(made);
            AppSettings.Current.Save();
            Use(Themes.ByName(made.Name));
        };
        grid.CustomRightClicked += (pal, at) =>
        {
            var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Body, ShowImageMargin = false };
            menu.Items.Add("Delete " + pal.Name, null, (_, _) =>
            {
                AppSettings.Current.CustomThemes.RemoveAll(c => c.Name == pal.Name);
                AppSettings.Current.Save();
                if (Theme.Current.Name == pal.Name) Use(Themes.Dark); else grid.Invalidate();
            });
            menu.Show(grid, at);
        };
        Controls.AddRange([tabs, grid, done]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Escape or Keys.Enter) Close(); };
    }

    void Use(Palette pal)
    {
        apply(pal);
        Theme.Restyle(this);
        Invalidate(true);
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

/// <summary>Make a theme from two colors: main (background) and secondary (buttons and highlights). Shows a live preview.</summary>
public sealed class CreateThemeDialog : Form
{
    protected override bool ShowWithoutActivation => Program.QuietShot;
    string main = ThemeMaker.ToHex(Theme.Window), secondary = ThemeMaker.ToHex(Theme.AccentButton);
    readonly FlatButton mainBtn = new() { Text = "Change" }, secBtn = new() { Text = "Change" };
    readonly FlatButton save = new() { Text = "Create", Primary = true }, cancel = new() { Text = "Cancel" };
    readonly ThemeGrid preview = new() { Cols = 1 };
    readonly string name;
    Rectangle mainSwatch, secSwatch;
    public CustomTheme? Made { get; private set; }

    public CreateThemeDialog()
    {
        var taken = AppSettings.Current.CustomThemes.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int n = 1;
        while (taken.Contains($"Custom {n}")) n++;
        name = $"Custom {n}";

        Text = Program.AppName;
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        ClientSize = new Size(this.S(700), this.S(420));

        int p = this.S(24);
        foreach (var b in new[] { mainBtn, secBtn, save, cancel }) b.Size = b.Measure();
        int left = this.S(360);   // preview on the right
        mainSwatch = new Rectangle(p, this.S(110), this.S(36), this.S(36));
        secSwatch = new Rectangle(p, this.S(186), this.S(36), this.S(36));
        mainBtn.Location = new Point(left - p - mainBtn.Width, mainSwatch.Y + (mainSwatch.Height - mainBtn.Height) / 2);
        secBtn.Location = new Point(left - p - secBtn.Width, secSwatch.Y + (secSwatch.Height - secBtn.Height) / 2);
        save.Location = new Point(ClientSize.Width - p - save.Width, ClientSize.Height - p - save.Height);
        cancel.Location = new Point(save.Left - this.S(10) - cancel.Width, save.Top);
        preview.Bounds = new Rectangle(left, this.S(92), ClientSize.Width - left - p + this.S(8), this.S(250));
        mainBtn.Click += (_, _) => Pick(ref main);
        secBtn.Click += (_, _) => Pick(ref secondary);
        save.Click += (_, _) => { Made = new CustomTheme(name, main, secondary); DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.AddRange([mainBtn, secBtn, preview, save, cancel]);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Refresh2();
    }

    void Pick(ref string color)
    {
        using var d = new ColorDialog { Color = Theme.Hex(color), FullOpen = true, AnyColor = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        color = ThemeMaker.ToHex(d.Color);
        Refresh2();
    }

    void Refresh2()
    {
        preview.Fixed = [ThemeMaker.Build(name, main, secondary)];
        preview.Invalidate();
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "Create Theme", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(18), w, this.S(34)));
        Theme.Text(g, "Pick two colors, the shades are made for you.", Theme.Body, Theme.TextSecondary, new Rectangle(p, this.S(54), w, this.S(22)));
        void Swatch(Rectangle r, string hex, string title, string desc)
        {
            Theme.FillRound(g, Theme.Hex(hex), r, this.S(8));
            using (var pen = new Pen(Theme.CheckBorder, 1)) { using var path = Theme.Round(r, this.S(8)); g.DrawPath(pen, path); }
            Theme.Text(g, title, Theme.Name, Theme.TextPrimary, new Rectangle(r.Right + this.S(12), r.Y - this.S(2), this.S(170), this.S(22)));
            Theme.Text(g, desc, Theme.Small, Theme.TextSecondary, new Rectangle(r.Right + this.S(12), r.Y + this.S(18), this.S(170), this.S(20)));
        }
        Swatch(mainSwatch, main, "Main color", "Background");
        Swatch(secSwatch, secondary, "Secondary color", "Buttons and highlights");
    }
}

/// <summary>Scrollable grid of theme previews, dark ones first.</summary>
public sealed class ThemeGrid : PaintedControl
{
    public event Action<Palette>? Picked;
    /// <summary>The "Create Theme" card was clicked (Custom tab).</summary>
    public event Action? CreateClicked;
    /// <summary>Right-click on one of your themes.</summary>
    public event Action<Palette, Point>? CustomRightClicked;
    /// <summary>Custom tab: your themes plus a Create Theme card. Otherwise the 12 presets.</summary>
    public bool CustomMode { get; set; }
    /// <summary>Shows just these, no headers, no clicks (preview in Create Theme).</summary>
    public List<Palette>? Fixed { get; set; }
    readonly List<(RectangleF Rect, Palette? Pal)> cells = [];
    int scroll, hover = -1, contentH;
    public int Cols { get; set; } = 4;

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
        if (i < 0 || Fixed != null) return;
        if (cells[i].Pal is not { } pal) { if (e.Button == MouseButtons.Left) CreateClicked?.Invoke(); return; }
        if (e.Button == MouseButtons.Right) { if (CustomMode) CustomRightClicked?.Invoke(pal, e.Location); return; }
        if (pal.Name != Theme.Current.Name) Picked?.Invoke(pal);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        cells.Clear();
        int m = this.S(4), gap = this.S(14), bar = this.S(10);
        float cw = (Width - m * 2 - bar - gap * (Cols - 1)) / (float)Cols;
        float ph = cw * 0.66f, ch = ph + this.S(30);
        int y = m - scroll;
        var groups = Fixed != null ? new List<(string, List<Palette?>)> { ("", Fixed.Cast<Palette?>().ToList()) }
            : CustomMode ? new List<(string, List<Palette?>)> { ("YOUR THEMES", new List<Palette?> { null }.Concat(Themes.Custom).ToList()) }
            : new List<(string, List<Palette?>)> { ("DARK", Themes.All.Where(t => t.Dark).Cast<Palette?>().ToList()), ("LIGHT", Themes.All.Where(t => !t.Dark).Cast<Palette?>().ToList()) };
        foreach (var (label, group) in groups)
        {
            if (label.Length > 0)
            {
                Theme.Text(g, label, Theme.Section, Theme.TextMuted, new Rectangle(m, y, Width, this.S(20)), TextFormatFlags.VerticalCenter);
                y += this.S(28);
            }
            for (int i = 0; i < group.Count; i++)
            {
                var r = new RectangleF(m + i % Cols * (cw + gap), y + i / Cols * (ch + gap), cw, ph);
                bool hov = cells.Count == hover && Fixed == null;
                cells.Add((new RectangleF(r.X, r.Y, r.Width, ch), group[i]));
                if (group[i] is { } pal) DrawCard(g, r, pal, pal.Name == Theme.Current.Name && Fixed == null, hov);
                else DrawCreate(g, r, hov);
            }
            y += (group.Count + Cols - 1) / Cols * (int)(ch + gap) + this.S(10);
        }
        contentH = y + scroll;

        if (MaxScroll > 0 && Fixed == null)
        {
            float th = Math.Max(this.S(30), Height * (float)Height / contentH);
            float ty = (Height - th) * scroll / MaxScroll;
            Theme.FillRound(g, Theme.Thumb, new RectangleF(Width - this.S(6), ty, this.S(4), th), this.S(2));
        }
    }

    /// <summary>The "+ Create Theme" card.</summary>
    void DrawCreate(Graphics g, RectangleF r, bool hov)
    {
        using (var path = Theme.Round(r, this.S(10)))
        {
            using (var b = new SolidBrush(hov ? Theme.CardHover : Theme.Card)) g.FillPath(b, path);
            using var pen = new Pen(hov ? Theme.Accent : Theme.CheckBorder, this.S(2)) { DashStyle = DashStyle.Dash };
            g.DrawPath(pen, path);
        }
        float d = Math.Min(r.Width, r.Height) * 0.34f;
        var c = new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
        using (var b = new SolidBrush(Theme.AccentButton)) g.FillEllipse(b, c);
        using (var pen = new Pen(Color.White, this.S(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(pen, c.X + d * 0.3f, c.Y + d / 2, c.Right - d * 0.3f, c.Y + d / 2);
            g.DrawLine(pen, c.X + d / 2, c.Y + d * 0.3f, c.X + d / 2, c.Bottom - d * 0.3f);
        }
        Theme.Text(g, "Create Theme", Theme.Name, Theme.TextPrimary,
            new Rectangle((int)r.X, (int)r.Bottom + this.S(6), (int)r.Width, this.S(22)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PcTuneUp;

/// <summary>One look for the whole app. Every color the UI paints comes from here.</summary>
public sealed record Palette(
    string Name, bool Dark,
    string Window, string Card, string CardHover, string Divider, string Track, string Panel, string Field,
    string ButtonBg, string ButtonHover, string ButtonDown, string PillActive, string BarIdle, string Thumb,
    string SwitchOff, string CheckBorder, string CheckBorderLocked, string KnobMuted,
    string TextPrimary, string TextSecondary, string TextMuted,
    string Accent, string AccentButton, string AccentButtonHover, string AccentButtonDown, string AccentMuted, string AccentDisabled,
    string Good, string Warning, string Critical);

public static class Themes
{
    public static readonly Palette Dark = new("Dark", true,
        "#141414", "#1E1E1E", "#262626", "#2A2A2A", "#2E2E2E", "#1A1A1A", "#242424",
        "#2A2A2A", "#343434", "#242424", "#333333", "#5A5A5A", "#3C3C3C",
        "#4A4A4A", "#5A5A5A", "#3A3A3A", "#9A9A9A",
        "#EFEFEF", "#9C9C9C", "#6E6E6E",
        "#338CED", "#2370CD", "#338CED", "#1B64BE", "#2B4566", "#1F3550",
        "#0AAC23", "#FBB315", "#E5484D");

    public static readonly Palette Midnight = new("Midnight", true,
        "#0E1220", "#161B2E", "#1D2338", "#232A42", "#262E48", "#121729", "#1B2136",
        "#20273F", "#29314D", "#1A2035", "#2C3552", "#4A5578", "#343E5C",
        "#3F4866", "#56607F", "#323A55", "#8F98B5",
        "#E8ECF8", "#98A2C0", "#66708F",
        "#6E8BFF", "#4A63E0", "#5C76F0", "#3C52C4", "#2C3870", "#222B57",
        "#22B573", "#FBB315", "#F0545B");

    public static readonly Palette Forest = new("Forest", true,
        "#111613", "#19201B", "#202922", "#26302A", "#2A352E", "#151B17", "#1F2621",
        "#253028", "#2E3B32", "#1F2822", "#324036", "#4F5F54", "#3A473E",
        "#46544A", "#5A6A5F", "#36433A", "#93A096",
        "#ECF1EC", "#98A69B", "#6A776D",
        "#3DBB7D", "#1E7F4A", "#24935A", "#186B3E", "#2C4A39", "#1C3A2A",
        "#3DBB7D", "#FBB315", "#E5484D");

    public static readonly Palette Sunset = new("Sunset", true,
        "#17120F", "#211915", "#2A201B", "#30251F", "#352921", "#1C1612", "#261D18",
        "#2E231D", "#3A2C24", "#261D18", "#40312A", "#6A5446", "#4A3A30",
        "#55443A", "#6A5649", "#3E3129", "#A8978B",
        "#F4ECE6", "#AD9C90", "#7C6D63",
        "#F07A3A", "#C2531F", "#D4622A", "#A54619", "#5A3A2A", "#4A2A1C",
        "#2DB55D", "#FBC02D", "#F0545B");

    public static readonly Palette Light = new("Light", false,
        "#F3F3F3", "#FFFFFF", "#F1F4F8", "#E8E8E8", "#E3E3E3", "#FAFAFA", "#EFEFEF",
        "#E6E6E6", "#DADADA", "#CFCFCF", "#D8D8D8", "#BDBDBD", "#C6C6C6",
        "#BBBBBB", "#8A8A8A", "#CACACA", "#F4F4F4",
        "#1B1B1B", "#5C5C5C", "#8D8D8D",
        "#0F6CBD", "#0F6CBD", "#115EA3", "#0C4A80", "#A9C8E8", "#9FBCD9",
        "#0E7A0D", "#C77700", "#C42B1C");

    public static readonly Palette Ocean = new("Ocean", true,
        "#0B1518", "#111F23", "#17292E", "#1B2E33", "#1F3439", "#0E1A1D", "#15252A",
        "#1A2D32", "#22383E", "#15262A", "#233B41", "#3F5A61", "#2B4248",
        "#355057", "#4A666D", "#2F454A", "#8FA6AB",
        "#E6F2F4", "#93AAB0", "#63797F",
        "#22B8CF", "#0E7C8E", "#128EA2", "#0A6676", "#1D4A52", "#173B42",
        "#2DBE7E", "#FBB315", "#F0545B");

    public static readonly Palette Violet = new("Violet", true,
        "#13111A", "#1C1925", "#24202F", "#2A2535", "#2E2939", "#17141F", "#211D2B",
        "#282333", "#322C40", "#221E2C", "#352F44", "#585070", "#3D3650",
        "#4A4260", "#5E5578", "#3C354D", "#A097B8",
        "#EEEAF6", "#A39BB8", "#716A85",
        "#9D7BFF", "#6D4AE0", "#7C5AF0", "#5A3BC4", "#3D3170", "#2F2757",
        "#22B573", "#FBB315", "#F0545B");

    public static readonly Palette Rose = new("Rose", true,
        "#171013", "#22171C", "#2B1E24", "#31232A", "#35262D", "#1C1317", "#271B21",
        "#2F2128", "#3B2A32", "#281C22", "#402E37", "#6A4F5B", "#4A3640",
        "#573F4A", "#6E5460", "#45333B", "#B096A2",
        "#F6ECF0", "#B39BA6", "#806A74",
        "#F0508C", "#C4306A", "#D63B78", "#A3245A", "#5A2A3E", "#4A2233",
        "#2DB55D", "#FBC02D", "#FF6B57");

    public static readonly Palette Neon = new("Neon", true,
        "#000000", "#0E0E0E", "#171717", "#1C1C1C", "#1F1F1F", "#080808", "#141414",
        "#1A1A1A", "#242424", "#141414", "#262626", "#474747", "#2E2E2E",
        "#3A3A3A", "#505050", "#2E2E2E", "#8A8A8A",
        "#F5F5F5", "#9A9A9A", "#666666",
        "#8BDB3A", "#4C8A16", "#5A9E1C", "#3D7211", "#2F4A1A", "#233614",
        "#2DD4BF", "#FBB315", "#F0545B");

    public static readonly Palette Mint = new("Mint", false,
        "#EEF5F1", "#FFFFFF", "#EEF6F2", "#E0EAE4", "#DCE7E1", "#F7FBF9", "#E8F0EC",
        "#E0EBE5", "#D2E0D8", "#C6D6CD", "#D0DFD7", "#B3C7BC", "#BFD0C6",
        "#B3C4BA", "#849A8E", "#C4D3CA", "#F2F6F4",
        "#15241C", "#52655A", "#869A8E",
        "#0E9F6E", "#047857", "#036A4C", "#02523B", "#A7D9C4", "#9CCBB7",
        "#0E7A0D", "#C77700", "#C42B1C");

    public static readonly Palette Lavender = new("Lavender", false,
        "#F3F1F8", "#FFFFFF", "#F3F0FA", "#E6E2F0", "#E2DEEE", "#FAF9FD", "#EDEAF5",
        "#E6E2F1", "#D9D3EA", "#CDC6E2", "#D6D0E8", "#BDB4D6", "#C8C0DD",
        "#BDB5D3", "#8D84A8", "#CBC5DC", "#F5F3FA",
        "#1D1928", "#5B5470", "#8E87A3",
        "#7C4DFF", "#6A3DE8", "#5B30D0", "#4A24AE", "#C9B8F5", "#BEB0E6",
        "#0E7A0D", "#C77700", "#C42B1C");

    public static readonly Palette Sand = new("Sand", false,
        "#F6F2EC", "#FFFFFF", "#F8F3EC", "#ECE5DB", "#E7DFD4", "#FBF9F6", "#F0EAE2",
        "#EBE4DA", "#DFD6CA", "#D3C9BB", "#DCD2C5", "#C7BAA9", "#D0C5B6",
        "#C6BAAA", "#9A8C7A", "#D3C9BC", "#F8F5F1",
        "#241D16", "#625748", "#998C7C",
        "#E8651C", "#C2410C", "#A9380A", "#8C2E08", "#F2C3A6", "#E6B99D",
        "#0E7A0D", "#B86E00", "#C42B1C");

    /// <summary>8 dark, then 4 light (the theme window shows them in two groups).</summary>
    public static readonly Palette[] All = [Dark, Midnight, Forest, Sunset, Ocean, Violet, Rose, Neon, Light, Mint, Lavender, Sand];

    /// <summary>The themes you made, built from their two colors.</summary>
    public static List<Palette> Custom => AppSettings.Current.CustomThemes.Select(c => ThemeMaker.Build(c.Name, c.Main, c.Secondary)).ToList();

    public static Palette ByName(string? name) => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? Custom.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Dark;
}

/// <summary>Theme tokens (swappable at runtime) and fonts.</summary>
public static class Theme
{
    public static Palette Current { get; private set; } = Themes.Dark;
    public static Color Window { get; private set; }
    public static Color Card { get; private set; }
    public static Color CardHover { get; private set; }
    public static Color Divider { get; private set; }
    public static Color Track { get; private set; }
    public static Color Panel { get; private set; }          // settings drawer, tab hover
    public static Color Field { get; private set; }          // segmented controls, folder rows
    public static Color ButtonBg { get; private set; }
    public static Color ButtonHover { get; private set; }
    public static Color ButtonDown { get; private set; }
    public static Color PillActive { get; private set; }
    public static Color BarIdle { get; private set; }
    public static Color Thumb { get; private set; }
    public static Color SwitchOff { get; private set; }
    public static Color CheckBorder { get; private set; }
    public static Color CheckBorderLocked { get; private set; }
    public static Color KnobMuted { get; private set; }
    public static Color TextPrimary { get; private set; }
    public static Color TextSecondary { get; private set; }
    public static Color TextMuted { get; private set; }
    public static Color Accent { get; private set; }             // bars, checkboxes
    public static Color AccentButton { get; private set; }       // primary button (white text stays readable)
    public static Color AccentButtonHover { get; private set; }
    public static Color AccentButtonDown { get; private set; }
    public static Color AccentMuted { get; private set; }        // locked checkbox/switch
    public static Color AccentDisabled { get; private set; }
    public static Color Good { get; private set; }
    public static Color Warning { get; private set; }
    public static Color Critical { get; private set; }

    static Theme() => Apply(Themes.Dark);

    public static void Apply(Palette p)
    {
        Current = p;
        Window = Hex(p.Window); Card = Hex(p.Card); CardHover = Hex(p.CardHover); Divider = Hex(p.Divider); Track = Hex(p.Track);
        Panel = Hex(p.Panel); Field = Hex(p.Field); ButtonBg = Hex(p.ButtonBg); ButtonHover = Hex(p.ButtonHover); ButtonDown = Hex(p.ButtonDown);
        PillActive = Hex(p.PillActive); BarIdle = Hex(p.BarIdle); Thumb = Hex(p.Thumb); SwitchOff = Hex(p.SwitchOff);
        CheckBorder = Hex(p.CheckBorder); CheckBorderLocked = Hex(p.CheckBorderLocked); KnobMuted = Hex(p.KnobMuted);
        TextPrimary = Hex(p.TextPrimary); TextSecondary = Hex(p.TextSecondary); TextMuted = Hex(p.TextMuted);
        Accent = Hex(p.Accent); AccentButton = Hex(p.AccentButton); AccentButtonHover = Hex(p.AccentButtonHover);
        AccentButtonDown = Hex(p.AccentButtonDown); AccentMuted = Hex(p.AccentMuted); AccentDisabled = Hex(p.AccentDisabled);
        Good = Hex(p.Good); Warning = Hex(p.Warning); Critical = Hex(p.Critical);
    }

    /// <summary>Re-colors a window and everything in it after a theme change.</summary>
    public static void Restyle(Control root)
    {
        void Walk(Control c)
        {
            switch (c)
            {
                case TextBox t: t.BackColor = Card; t.ForeColor = TextSecondary; Scrollbars(t); break;
                case Label l: l.BackColor = Window; l.ForeColor = TextSecondary; break;
                default: c.BackColor = Window; c.ForeColor = TextPrimary; break;
            }
            foreach (Control k in c.Controls) Walk(k);
        }
        Walk(root);
        if (root is Form f && f.IsHandleCreated) TitleBar(f.Handle);
        root.Invalidate(true);
    }

    static readonly string Family = Pick("Segoe UI Variable Display", "Segoe UI");
    static readonly string FamilyText = Pick("Segoe UI Variable Text", "Segoe UI");

    public static readonly Font Title = new(Family, 18f, FontStyle.Bold);
    public static readonly Font Hero = new(Family, 28f, FontStyle.Bold);
    public static readonly Font Name = new(FamilyText, 10.5f, FontStyle.Bold);
    public static readonly Font Body = new(FamilyText, 9.5f);
    public static readonly Font Small = new(FamilyText, 9f);
    public static readonly Font Button = new(FamilyText, 10f, FontStyle.Bold);
    public static readonly Font Mono = new("Consolas", 9.5f);
    public static readonly Font Icons = new(Pick("Segoe Fluent Icons", "Segoe MDL2 Assets"), 12f);
    public static readonly Font Section = new(FamilyText, 8.5f, FontStyle.Bold);

    // Icon glyphs (same code points in Segoe Fluent Icons and Segoe MDL2 Assets)
    public const string GlyphSettings = "";
    public const string GlyphShield = "";
    public const string GlyphSort = "";
    public const string GlyphClose = "";
    public const string GlyphBack = "\uE72B";

    static string Pick(params string[] names)
    {
        var installed = FontFamily.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.FirstOrDefault(installed.Contains) ?? "Segoe UI";
    }

    public static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

    public static int S(this Control c, float v) => (int)Math.Round(v * c.DeviceDpi / 96f);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = Round(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags = 0) =>
        TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

    public static void Glyph(Graphics g, string glyph, Color c, Rectangle r) =>
        TextRenderer.DrawText(g, glyph, Icons, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

    // Dark title bar + matching caption color (Windows 11)
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>The part of a window you actually see on screen (no invisible resize border).</summary>
    public static Rectangle VisibleBounds(Form f)
        => DwmGetWindowAttribute(f.Handle, 9, out var r, Marshal.SizeOf<RECT>()) == 0 ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : f.Bounds;   // 9 = extended frame bounds
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    public static void TitleBar(IntPtr hwnd)
    {
        int on = Current.Dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref on, 4);           // immersive dark mode
        int caption = ColorTranslator.ToWin32(Window);
        DwmSetWindowAttribute(hwnd, 35, ref caption, 4);      // caption color
        DwmSetWindowAttribute(hwnd, 34, ref caption, 4);      // border color
    }

    public static void Scrollbars(Control c) { if (c.IsHandleCreated) SetWindowTheme(c.Handle, Current.Dark ? "DarkMode_Explorer" : "Explorer", null); }
}

/// <summary>A theme you made: Main = background, Secondary = buttons, ticks and highlights.</summary>
public sealed record CustomTheme(string Name, string Main, string Secondary);

/// <summary>
/// Turns two colors into a full palette. The main color's hue and tint carry into every surface, each at its own
/// shade (darker window, lighter cards, lighter still on hover), the way the presets are built. A light main color
/// makes a light theme.
/// </summary>
public static class ThemeMaker
{
    public static Palette Build(string name, string main, string secondary)
    {
        var (h, s, l) = Hsl(Theme.Hex(main));
        var (ah, asat, al) = Hsl(Theme.Hex(secondary));
        bool dark = l < 0.55;
        double ss = Math.Min(s, dark ? 0.28 : 0.32);   // surfaces stay calm even from a loud color
        string Sf(double light, double satScale = 1) => Hex(h, ss * satScale, light);
        string Ac(double light) => Hex(ah, asat, light);
        // Button shade: as close to your color as it can be while white text on it stays readable
        double BtnL(double lo, double hi) { double x = Math.Clamp(al, lo, hi); while (x > 0.15 && WhiteContrast(Ac(x)) < 4.5) x -= 0.02; return x; }
        string Mix(string a, string b, double t) { var x = Theme.Hex(a); var y = Theme.Hex(b); return ToHex(Color.FromArgb(
            (int)(x.R + (y.R - x.R) * t), (int)(x.G + (y.G - x.G) * t), (int)(x.B + (y.B - x.B) * t))); }

        if (dark)
        {
            double b = Math.Clamp(l, 0.03, 0.12);   // window shade: near the color you picked, kept dark
            string win = Sf(b);
            double bl = BtnL(0.36, 0.48);
            string btn = Ac(bl);   // white text stays readable on it
            return new Palette(name, true,
                win, Sf(b + 0.038), Sf(b + 0.071), Sf(b + 0.094), Sf(b + 0.108), Sf(b + 0.016), Sf(b + 0.057),
                Sf(b + 0.085), Sf(b + 0.128), Sf(b + 0.061), Sf(b + 0.141), Sf(b + 0.29), Sf(b + 0.18),
                Sf(b + 0.234), Sf(b + 0.318), Sf(b + 0.17), Sf(0.66, 0.9),
                Sf(0.94, 0.9), Sf(0.66, 0.8), Sf(0.47, 0.7),
                Ac(Math.Max(al, 0.6)), btn, Ac(bl + 0.06), Ac(bl - 0.06),
                Mix(btn, win, 0.55), Mix(btn, win, 0.7),
                "#22B573", "#FBB315", "#F0545B");
        }
        double lbl = BtnL(0.32, 0.45);
        string lbtn = Ac(lbl);
        string lwin = Sf(Math.Clamp(l, 0.93, 0.97));
        return new Palette(name, false,
            lwin, "#FFFFFF", Sf(0.965), Sf(0.9), Sf(0.88), Sf(0.98), Sf(0.93),
            Sf(0.9), Sf(0.85), Sf(0.81), Sf(0.84), Sf(0.74), Sf(0.78),
            Sf(0.74), Sf(0.53), Sf(0.8), Sf(0.96),
            Sf(0.1, 0.8), Sf(0.36, 0.7), Sf(0.56, 0.6),
            Ac(Math.Clamp(al, 0.38, 0.5)), lbtn, Ac(lbl - 0.05), Ac(lbl - 0.1),
            Mix(lbtn, "#FFFFFF", 0.6), Mix(lbtn, "#FFFFFF", 0.65),
            "#0E7A0D", "#C77700", "#C42B1C");
    }

    public static (double H, double S, double L) Hsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    static string Hex(double h, double s, double l)
    {
        l = Math.Clamp(l, 0, 1); s = Math.Clamp(s, 0, 1);
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double T(double t) { t = (t % 1 + 1) % 1; return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p; }
        double hh = h / 360;
        return ToHex(Color.FromArgb((int)Math.Round(T(hh + 1.0 / 3) * 255), (int)Math.Round(T(hh) * 255), (int)Math.Round(T(hh - 1.0 / 3) * 255)));
    }

    static double WhiteContrast(string hex)
    {
        var c = Theme.Hex(hex);
        double L(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        double lum = 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        return 1.05 / (lum + 0.05);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

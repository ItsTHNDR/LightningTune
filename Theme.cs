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

    public static readonly Palette[] All = [Dark, Midnight, Forest, Sunset, Light];

    public static Palette ByName(string? name) => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Dark;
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

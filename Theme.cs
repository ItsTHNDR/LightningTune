using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PcTuneUp;

/// <summary>Dark theme tokens. Accent + status colors come from a validated dark palette.</summary>
public static class Theme
{
    public static readonly Color Window = Hex("#141414");
    public static readonly Color Card = Hex("#1E1E1E");
    public static readonly Color CardHover = Hex("#262626");
    public static readonly Color Divider = Hex("#2A2A2A");
    public static readonly Color Track = Hex("#2E2E2E");
    public static readonly Color TextPrimary = Hex("#EFEFEF");
    public static readonly Color TextSecondary = Hex("#9C9C9C");
    public static readonly Color TextMuted = Hex("#6E6E6E");
    public static readonly Color Accent = Hex("#338CED");        // bars, checkboxes
    public static readonly Color AccentButton = Hex("#2370CD");  // primary button (white text stays readable)
    public static readonly Color AccentButtonHover = Hex("#338CED");
    public static readonly Color AccentButtonDown = Hex("#1B64BE");
    public static readonly Color Good = Hex("#0AAC23");
    public static readonly Color Warning = Hex("#FBB315");
    public static readonly Color Critical = Hex("#E5484D");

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

    public static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, 4);           // immersive dark mode
        int caption = ColorTranslator.ToWin32(Window);
        DwmSetWindowAttribute(hwnd, 35, ref caption, 4);      // caption color
        DwmSetWindowAttribute(hwnd, 34, ref caption, 4);      // border color
    }

    public static void DarkScrollbars(Control c) => SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
}

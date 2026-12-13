using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PcTuneUp;

/// <summary>The thunder gauge: a rounded tile with a gauge ring and a lightning bolt as the needle.</summary>
public static class Logo
{
    public static readonly Color BoltColor = Color.FromArgb(0xFF, 0xD2, 0x3F);
    static readonly Color TileTop = Color.FromArgb(0x3A, 0x93, 0xF0), TileBottom = Color.FromArgb(0x1A, 0x5C, 0xB8);

    /// <summary>Draws the logo into r. tile = null uses the blue gradient of the app icon.</summary>
    public static void Draw(Graphics g, RectangleF r, Color? tile = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = r.Width;
        bool tiny = s < 28;    // 16-24 px: fewer details so it stays readable

        using (var path = Theme.Round(r, s * 0.22f))
        {
            if (tile is { } flat) { using var b = new SolidBrush(flat); g.FillPath(b, path); }
            else { using var b = new LinearGradientBrush(r, TileTop, TileBottom, 90f); g.FillPath(b, path); }
        }

        // Gauge ring: 240° arc around a pivot a little below the middle
        var c = new PointF(r.X + s * 0.5f, r.Y + s * (tiny ? 0.60f : 0.58f));
        float R = s * (tiny ? 0.33f : 0.31f);
        using (var ring = new Pen(Color.FromArgb(235, 255, 255, 255), s * (tiny ? 0.09f : 0.075f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(ring, c.X - R, c.Y - R, R * 2, R * 2, 150, 240);

        if (!tiny)   // tick marks inside the ring
        {
            using var tick = new Pen(Color.FromArgb(150, 255, 255, 255), s * 0.035f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            foreach (var deg in new[] { 150f, 210f, 270f, 330f, 390f })
            {
                double a = deg * Math.PI / 180;
                float r1 = R * 0.70f, r2 = R * 0.82f;
                g.DrawLine(tick, c.X + (float)Math.Cos(a) * r1, c.Y + (float)Math.Sin(a) * r1, c.X + (float)Math.Cos(a) * r2, c.Y + (float)Math.Sin(a) * r2);
            }
        }

        // Lightning bolt needle, pointing up-right from the pivot
        float len = R * (tiny ? 1.18f : 1.12f), wid = len * (tiny ? 0.95f : 0.82f);
        PointF[] bolt =
        [
            new(0.22f, -1.00f), new(-0.46f, -0.30f), new(-0.04f, -0.30f), new(-0.18f, 0.12f),
            new(0.48f, -0.58f), new(0.06f, -0.58f),
        ];
        using (var bp = new GraphicsPath())
        {
            bp.AddPolygon(bolt.Select(p => new PointF(p.X * wid, p.Y * len)).ToArray());
            using var m = new Matrix();
            m.Translate(c.X, c.Y);
            m.Rotate(26);
            bp.Transform(m);
            if (!tiny)
            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 40)))
            {
                using var sm = new Matrix(); sm.Translate(s * 0.015f, s * 0.025f);
                using var sp = (GraphicsPath)bp.Clone(); sp.Transform(sm);
                g.FillPath(shadow, sp);
            }
            using var fill = new SolidBrush(BoltColor);
            g.FillPath(fill, bp);
        }

        // Pivot
        float d = s * (tiny ? 0.13f : 0.11f);
        using (var hub = new SolidBrush(Color.White)) g.FillEllipse(hub, c.X - d / 2, c.Y - d / 2, d, d);
    }

    public static Bitmap Render(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        float m = size >= 32 ? size * 0.03f : 0;   // a hair of margin at bigger sizes
        Draw(g, new RectangleF(m, m, size - 2 * m - 0.5f, size - 2 * m - 0.5f));
        return bmp;
    }

    /// <summary>Writes a Windows .ico with every size Explorer and the taskbar ask for (PNG frames).</summary>
    public static void WriteIco(string path)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
        var frames = sizes.Select(sz => { using var b = Render(sz); using var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); return ms.ToArray(); }).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(frames[i].Length); w.Write(offset);
            offset += frames[i].Length;
        }
        foreach (var f in frames) w.Write(f);
    }

    /// <summary>Preview sheet: every size at real pixels on dark and light, plus small sizes zoomed in.</summary>
    public static void WritePreview(string path)
    {
        int[] sizes = [256, 128, 64, 48, 32, 24, 16];
        int W = 760, H = 760;
        using var sheet = new Bitmap(W, H);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(0x14, 0x14, 0x14));
        using (var light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3))) g.FillRectangle(light, 0, 316, W, 168);
        int x = 30;
        foreach (var sz in sizes)
        {
            using var b = Render(sz);
            g.DrawImageUnscaled(b, x, 290 - sz);
            if (sz <= 128) g.DrawImageUnscaled(b, x - 256 - 30 + 30, 460 - sz);
            x += sz + 30;
        }
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        int zx = 30;
        foreach (var sz in new[] { 16, 24, 32 })
        {
            using var b = Render(sz);
            g.DrawImage(b, new Rectangle(zx, 510, sz * 5, sz * 5));
            zx += sz * 5 + 30;
        }
        using var txt = new SolidBrush(Color.FromArgb(0x9C, 0x9C, 0x9C));
        using var f = new Font("Segoe UI", 10f);
        g.DrawString("16 / 24 / 32 px zoomed 5x", f, txt, 30, 720);
        sheet.Save(path, ImageFormat.Png);
    }
}

public static class AppIcon
{
    static Icon? icon;

    /// <summary>The thunder gauge icon for window title bars and the taskbar.</summary>
    public static Icon? Get()
    {
        if (icon != null) return icon;
        try
        {
            using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
            if (s != null) icon = new Icon(s);
        }
        catch { }
        return icon;
    }
}

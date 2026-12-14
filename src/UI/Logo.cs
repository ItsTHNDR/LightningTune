using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PcTuneUp;

/// <summary>The LightningTune logo: a rounded tile with a white lightning bolt and two cleaning sparkles.</summary>
public static class Logo
{
    static readonly Color TileTop = ColorTranslator.FromHtml("#22D3B4"), TileBottom = ColorTranslator.FromHtml("#0E8F8A");

    /// <summary>Draws the logo into r. tile = null uses the teal gradient of the app icon.</summary>
    public static void Draw(Graphics g, RectangleF r, Color? tile = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = r.Width;

        using (var path = Theme.Round(r, s * 0.22f))
        {
            if (tile is { } flat) { using var b = new SolidBrush(flat); g.FillPath(b, path); }
            else { using var b = new LinearGradientBrush(r, TileTop, TileBottom, 90f); g.FillPath(b, path); }
        }

        using var bolt = Bolt(new RectangleF(r.X + s * 0.20f, r.Y + s * 0.17f, s * 0.50f, s * 0.68f));
        if (s >= 32)   // soft drop shadow, skipped at tiny sizes so the edges stay crisp
        {
            using var sp = (GraphicsPath)bolt.Clone();
            using var m = new Matrix(); m.Translate(s * 0.02f, s * 0.03f); sp.Transform(m);
            using var sb = new SolidBrush(Color.FromArgb(55, 0, 0, 0));
            g.FillPath(sb, sp);
        }
        using (var b = new SolidBrush(Color.White)) g.FillPath(b, bolt);
        Sparkle(g, new PointF(r.X + s * 0.76f, r.Y + s * 0.28f), s * (s < 28 ? 0.13f : 0.11f), Color.White);
        if (s >= 24) Sparkle(g, new PointF(r.X + s * 0.78f, r.Y + s * 0.62f), s * 0.065f, Color.FromArgb(220, 255, 255, 255));
    }

    static GraphicsPath Bolt(RectangleF box)
    {
        PointF[] pts = [new(0.62f, 0f), new(0.14f, 0.56f), new(0.46f, 0.56f), new(0.34f, 1f), new(0.88f, 0.40f), new(0.55f, 0.40f)];
        var p = new GraphicsPath();
        p.AddPolygon(pts.Select(q => new PointF(box.X + q.X * box.Width, box.Y + q.Y * box.Height)).ToArray());
        return p;
    }

    static void Sparkle(Graphics g, PointF c, float rad, Color col)
    {
        float k = rad * 0.28f;
        using var p = new GraphicsPath();
        p.AddPolygon(new PointF[] { new(c.X, c.Y - rad), new(c.X + k, c.Y - k), new(c.X + rad, c.Y), new(c.X + k, c.Y + k),
                                    new(c.X, c.Y + rad), new(c.X - k, c.Y + k), new(c.X - rad, c.Y), new(c.X - k, c.Y - k) });
        using var b = new SolidBrush(col);
        g.FillPath(b, p);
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
            if (sz <= 128) g.DrawImageUnscaled(b, x - 256, 460 - sz);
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

    /// <summary>The app icon for window title bars and the taskbar.</summary>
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

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PcTuneUp;

/// <summary>My other apps, shown at the bottom of the settings.</summary>
public sealed record MoreApp(string Name, string About, string Page, string Picture)
{
    public static readonly MoreApp[] All =
    [
        new("Encore", "Instant replay and screen recorder", "https://github.com/ItsTHNDR/Encore", "more.encore.png"),
        new("GSP", "Game server and region picker", "https://github.com/ItsTHNDR/GSP", "more.gsp.png"),
    ];

    Bitmap? icon;

    /// <summary>Its icon at this size. Kept, so it's only scaled once.</summary>
    public Bitmap Icon(int size)
    {
        if (icon?.Width == size) return icon;
        icon?.Dispose();
        using var s = typeof(MoreApp).Assembly.GetManifestResourceStream(Picture)!;
        using var full = new Bitmap(s);
        icon = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(icon);
        using var ia = new ImageAttributes();
        ia.SetWrapMode(WrapMode.TileFlipXY);   // no see-through line at the edges
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(full, new Rectangle(0, 0, size, size), 0, 0, full.Width, full.Height, GraphicsUnit.Pixel, ia);
        return icon;
    }

    /// <summary>Opens its GitHub page in the browser. False if Windows couldn't.</summary>
    public bool Open()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Page) { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}

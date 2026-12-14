using System.Text;

namespace PcTuneUp;

public static class Report
{
    public static string Fmt(long bytes) =>
        bytes > 0 && bytes < 1L << 20 ? "< 1 MB" :
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0} MB";

    public static Dictionary<string, long> FreeSpace()
    {
        var map = new Dictionary<string, long>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try { if (d.IsReady && d.DriveType == DriveType.Fixed) map[d.Name.TrimEnd('\\')] = d.AvailableFreeSpace; }
            catch { }
        }
        return map;
    }

    public static string Build(IEnumerable<JunkItem> items, string? log)
    {
        var sb = new StringBuilder($"LightningTune report {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)}\r\n");
        long total = 0;
        foreach (var it in items)
        {
            sb.AppendLine($"{it.Name}: {Fmt(it.LastSize)}" + (it.LastBlocker != null ? $" ({it.LastBlocker} open)" : ""));
            total += it.LastSize;
        }
        sb.AppendLine($"Total: {Fmt(total)}");
        foreach (var (drive, free) in FreeSpace()) sb.AppendLine($"{drive} {Fmt(free)} free");
        if (!string.IsNullOrWhiteSpace(log)) sb.AppendLine().Append(log);
        return sb.ToString();
    }
}

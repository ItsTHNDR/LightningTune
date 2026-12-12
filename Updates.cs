using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace PcTuneUp;

public sealed class AppUpdate
{
    public required string Name { get; init; }
    public required string Id { get; init; }
    public required string Current { get; init; }
    public required string Available { get; init; }
}

/// <summary>Uses Windows' own package manager (winget) to find and install app updates.</summary>
public static class Winget
{
    public static (List<AppUpdate> Updates, string? Error) ListUpdates()
    {
        try
        {
            var (_, output) = Run("upgrade --accept-source-agreements --disable-interactivity", null);
            return (Parse(output), null);
        }
        catch (Exception e) { return ([], "winget not available: " + e.Message); }
    }

    /// <summary>Parses winget's table by the header's column positions.</summary>
    public static List<AppUpdate> Parse(string output)
    {
        var lines = output.Replace("\r\n", "\n").Split('\n').Select(Clean).ToList();
        int h = lines.FindIndex(l => Regex.IsMatch(l, @"^\s*Name\s+Id\s+Version\s+Available"));
        var list = new List<AppUpdate>();
        if (h < 0) return list;
        var head = lines[h];
        int name = head.IndexOf("Name"), id = head.IndexOf(" Id ") + 1, ver = head.IndexOf(" Version ") + 1,
            avail = head.IndexOf(" Available") + 1, src = head.IndexOf(" Source") + 1;
        for (int i = h + 1; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.TrimStart().StartsWith("---")) continue;
            if (l.Length <= avail || string.IsNullOrWhiteSpace(l)) break;
            string Col(int a, int b) => (b > a && l.Length >= b ? l[a..b] : l.Length > a ? l[a..] : "").Trim();
            var item = new AppUpdate
            {
                Name = Col(name, id), Id = Col(id, ver), Current = Col(ver, avail),
                Available = src > 0 ? Col(avail, src) : Col(avail, l.Length),
            };
            if (item.Id.Length == 0 || item.Id.Contains(' ')) break;
            list.Add(item);
        }
        return list;
    }

    /// <summary>Installs one update silently. Installers that need admin show the normal Windows prompt.</summary>
    public static bool Upgrade(string id, Action<string> onLine)
    {
        var (code, _) = Run($"upgrade --id \"{id}\" --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", onLine);
        return code == 0;
    }

    static string Clean(string line)
    {
        int cr = line.LastIndexOf('\r');
        return cr >= 0 ? line[(cr + 1)..] : line;
    }

    static (int Code, string Output) Run(string args, Action<string>? onLine)
    {
        var psi = new ProcessStartInfo("winget", args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var sb = new StringBuilder();
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.BeginErrorReadLine();
        string? line;
        while ((line = p.StandardOutput.ReadLine()) != null)
        {
            lock (sb) sb.AppendLine(line);
            var text = Clean(line).Trim();
            // skip spinners and progress bars
            if (onLine != null && text.Length > 2 && !text.Contains('█') && !text.Contains('▒') && !Regex.IsMatch(text, @"^[-\\|/\s]+$"))
                onLine(text);
        }
        p.WaitForExit();
        return (p.ExitCode, sb.ToString());
    }
}

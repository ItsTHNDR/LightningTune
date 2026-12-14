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
    public static bool Upgrade(string id, Action<string> onLine) => Run(UpgradeArgs(id) + " --silent --disable-interactivity", onLine).Code == 0;

    static string UpgradeArgs(string id) => $"upgrade --id \"{id}\" --exact --accept-package-agreements --accept-source-agreements";

    /// <summary>
    /// Updates one app and, if winget fails, tries other ways that fit the error: refresh winget's app list,
    /// replace the old version, run as admin, then the app's own installer window. Never skips the installer's checksum.
    /// When the new version installs a different way, the only way is a reinstall (remove old, install new), which
    /// asks first. Apps installed just for you (userScope) never get the admin retry, their installers refuse admin.
    /// </summary>
    public static UpgradeOutcome UpgradeSmart(string id, Action<string> status, Action<string> log, bool isAdmin,
        bool userScope = false, Func<bool>? askReinstall = null)
    {
        var (code, output) = Run(UpgradeArgs(id) + " --silent --disable-interactivity", null);
        var first = Classify(code, output);
        if (first is UpgradeProblem.None or UpgradeProblem.RebootNeeded) return new(true, null, first == UpgradeProblem.RebootNeeded, null);
        log($"  first try: {Explain(first)} ({CodeText(code)})");
        var last = first;
        foreach (var step in Plan(id, first, isAdmin, userScope))
        {
            if (step.Reinstall)
            {
                if (askReinstall?.Invoke() != true) { log("  reinstall skipped"); return new(false, null, false, "it needs a reinstall, you skipped it"); }
                status("Removing the old version...");
                log("  reinstalling: removing the old version");
                (code, output) = Run($"uninstall --id \"{id}\" --exact --silent --accept-source-agreements --disable-interactivity", null);
                if (Classify(code, output) is not (UpgradeProblem.None or UpgradeProblem.RebootNeeded))
                {
                    log($"  couldn't remove it ({CodeText(code)}), nothing changed");
                    return new(false, null, false, "couldn't remove the old version, nothing changed");
                }
                status("Installing the new version...");
                log("  installing the new version");
                (code, output) = Run($"install --id \"{id}\" --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", null);
                last = Classify(code, output);
                if (last is UpgradeProblem.None or UpgradeProblem.RebootNeeded) return new(true, step.Label, last == UpgradeProblem.RebootNeeded, null);
                log($"  install didn't work: {Explain(last)} ({CodeText(code)})");
                return new(false, null, false, "the old version is removed but the new one didn't install, get it from the app's website");
            }
            status($"Trying again, {step.Label}...");
            log($"  trying again, {step.Label}");
            if (step.RefreshList) Run("source update --disable-interactivity", null);
            (code, output) = step.Elevated ? RunElevated(step.Args) : Run(step.Args, null);
            last = Classify(code, output);
            if (last is UpgradeProblem.None or UpgradeProblem.RebootNeeded) return new(true, step.Label, last == UpgradeProblem.RebootNeeded, null);
            log($"  didn't work: {Explain(last)} ({CodeText(code)})");
            if (last is UpgradeProblem.Cancelled or UpgradeProblem.InUse) break;   // you said no, or the app is open: stop asking
        }
        if (userScope && last is not (UpgradeProblem.InUse or UpgradeProblem.Cancelled or UpgradeProblem.NoNetwork or UpgradeProblem.DiskFull))
            return new(false, null, false, "open the app, it updates itself");
        return new(false, null, false, Explain(last));
    }

    /// <summary>What to try after the first failure. Empty = nothing else would help (app open, no internet, cancelled...).</summary>
    public static List<UpgradeStep> Plan(string id, UpgradeProblem first, bool isAdmin, bool userScope = false)
    {
        var steps = new List<UpgradeStep>();
        if (first is UpgradeProblem.None or UpgradeProblem.RebootNeeded or UpgradeProblem.InUse or UpgradeProblem.Cancelled
            or UpgradeProblem.DiskFull or UpgradeProblem.NoNetwork or UpgradeProblem.Blocked) return steps;
        string a = UpgradeArgs(id);
        if (first == UpgradeProblem.InstallTech)   // winget never upgrades across installer types, retries can't help
            return [new("by reinstalling", "", Reinstall: true)];
        if (first is UpgradeProblem.HashMismatch or UpgradeProblem.NotApplicable or UpgradeProblem.Other)
            steps.Add(new("with a fresh app list", a + " --silent --force --disable-interactivity", RefreshList: true));
        if (first == UpgradeProblem.HashMismatch) return steps;   // the download didn't match: never install it anyway
        if (first is UpgradeProblem.NotApplicable or UpgradeProblem.Other)
            steps.Add(new("replacing the old version", a + " --silent --force --uninstall-previous --disable-interactivity"));
        if (!isAdmin && !userScope) steps.Add(new("as admin", a + " --silent --force --disable-interactivity", Elevated: true));
        steps.Add(new("with the app's own installer window", a + " --interactive --force"));
        return steps;
    }

    /// <summary>Sorts winget's exit code and output into the problems we know how to work around.</summary>
    public static UpgradeProblem Classify(int code, string output)
    {
        if (code == 0) return UpgradeProblem.None;
        uint u = unchecked((uint)code);
        var o = output.ToLowerInvariant();
        if (u is 0x8A150109 or 0x8A15010A or 0x8A15010B || o.Contains("requires a restart")) return UpgradeProblem.RebootNeeded;
        if (u is 0x8A15010C || code == 1223 || o.Contains("cancelled by the user") || o.Contains("canceled by the user")) return UpgradeProblem.Cancelled;
        if (u is 0x8A150101 or 0x8A150103 or 0x8A150111 || o.Contains("currently running") || o.Contains("is in use")) return UpgradeProblem.InUse;
        if (u == 0x8A150011 || o.Contains("hash does not match")) return UpgradeProblem.HashMismatch;
        if (o.Contains("install technology is different")) return UpgradeProblem.InstallTech;
        if (u == 0x8A15002B || o.Contains("no applicable upgrade") || o.Contains("no newer package")) return UpgradeProblem.NotApplicable;
        if (u == 0x8A150105 || o.Contains("not enough disk space") || o.Contains("disk is full")) return UpgradeProblem.DiskFull;
        if (u == 0x8A150107 || o.Contains("no network") || o.Contains("internet connection")) return UpgradeProblem.NoNetwork;
        if (u == 0x8A15010F || o.Contains("blocked by policy")) return UpgradeProblem.Blocked;
        if (u == 0x80070005 || o.Contains("administrator") || o.Contains("access is denied") || o.Contains("elevation")) return UpgradeProblem.NeedsAdmin;
        return UpgradeProblem.Other;
    }

    public static string Explain(UpgradeProblem p) => p switch
    {
        UpgradeProblem.InUse => "the app is open, close it and try again",
        UpgradeProblem.Cancelled => "cancelled",
        UpgradeProblem.HashMismatch => "the download didn't match what winget expected, try again later",
        UpgradeProblem.InstallTech => "the new version installs a different way than the old one",
        UpgradeProblem.NotApplicable => "winget couldn't find an update that fits this install",
        UpgradeProblem.DiskFull => "not enough disk space",
        UpgradeProblem.NoNetwork => "no internet connection",
        UpgradeProblem.Blocked => "blocked by a policy on this PC",
        UpgradeProblem.NeedsAdmin => "it needs admin",
        UpgradeProblem.RebootNeeded => "restart your PC to finish",
        _ => "the installer failed",
    };

    static string CodeText(int code) => code < 0 || code > 0xFFFF ? $"0x{unchecked((uint)code):X8}" : $"code {code}";

    /// <summary>Runs winget as admin (Windows asks first). No output comes back, only the exit code.</summary>
    static (int Code, string Output) RunElevated(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget", args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })!;
            p.WaitForExit();
            return (p.ExitCode, "");
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return (1223, "cancelled by the user"); }
        catch (Exception e) { return (-1, e.Message); }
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

public enum UpgradeProblem { None, InUse, Cancelled, HashMismatch, InstallTech, NotApplicable, DiskFull, NoNetwork, Blocked, NeedsAdmin, RebootNeeded, Other }

public sealed record UpgradeStep(string Label, string Args, bool Elevated = false, bool RefreshList = false, bool Reinstall = false);

/// <summary>How an update went. How = the retry that worked (null if the first try did).</summary>
public sealed record UpgradeOutcome(bool Ok, string? How, bool Reboot, string? Why);

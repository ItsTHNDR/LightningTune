using System.Diagnostics;

namespace PcTuneUp;

/// <summary>Windows restore points: one before big changes (drivers, disk fixes, removing apps, services, network reset).</summary>
public static class RestorePoint
{
    /// <summary>Makes one now. Returns (made, line for the log).</summary>
    public static (bool Made, string Line) Make(string what)
    {
        if (!Util.IsAdmin) return (false, "No restore point, that needs admin");
        var desc = ("LightningTune: " + what).Replace("'", "''");
        if (desc.Length > 60) desc = desc[..60];
        string outp;
        try
        {
            outp = PowerShell.Run(
                $"try {{ Checkpoint-Computer -Description '{desc}' -RestorePointType MODIFY_SETTINGS -WarningVariable wv -WarningAction SilentlyContinue -ErrorAction Stop; if ($wv) {{ 'WARN: ' + $wv[0] }} else {{ 'OK' }} }} catch {{ 'Error: ' + $_.Exception.Message }}",
                600_000);
        }
        catch (Exception e) { return (false, "Couldn't make a restore point: " + e.Message); }
        var r = Read(outp);
        if (r.Made) { AppSettings.Current.LastRestorePoint = DateTime.Now; AppSettings.Current.Save(); }
        return r;
    }

    /// <summary>Turns Checkpoint-Computer's answer into plain words.</summary>
    public static (bool Made, string Line) Read(string outp)
    {
        var last = outp.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
        if (last == "OK") return (true, "Made a restore point first");
        if (last.StartsWith("WARN:") && last.Contains("1440")) return (true, "Windows made a restore point in the last day, that one covers this");
        if (last.Contains("disabled", StringComparison.OrdinalIgnoreCase) || last.Contains("service cannot be started", StringComparison.OrdinalIgnoreCase))
            return (false, "No restore point, System Protection is off in Windows");
        return (false, "Couldn't make a restore point: " + (last.StartsWith("Error: ") ? last[7..] : last.StartsWith("WARN: ") ? last[6..] : last));
    }

    /// <summary>Before a big change, if Settings says so. Runs off the UI thread.</summary>
    public static async Task<string?> BeforeAsync(string what)
    {
        if (!AppSettings.Current.RestorePointFirst) return null;
        if (AppSettings.Current.LastRestorePoint is { } t && DateTime.Now - t < TimeSpan.FromHours(1)) return null;   // one from this session covers it
        return (await Task.Run(() => Make(what))).Line;
    }

    public static void OpenSystemRestore()
    {
        try { Process.Start(new ProcessStartInfo("rstrui.exe") { UseShellExecute = true }); } catch { }
    }
}

/// <summary>Copies drivers out of Windows' driver store (pnputil /export-driver) so you can roll back. Needs admin.</summary>
public static class DriverBackup
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LightningTune", "Driver backups");

    static string NewFolder(string label)
    {
        var dir = Path.Combine(Root, $"{DateTime.Now:yyyy-MM-dd HHmm} {label}".Trim());
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Every driver that didn't come with Windows. Returns the folder and how many were saved.</summary>
    public static (string Folder, int Count, string? Error) All()
    {
        if (!Util.IsAdmin) return ("", 0, "needs admin");
        var dir = NewFolder("all");
        var err = Export("*", dir);
        int n = Directory.GetDirectories(dir).Length;
        return (dir, n, n == 0 ? err ?? "nothing to save" : null);
    }

    /// <summary>Just the drivers the given devices use now (before updating them).</summary>
    public static (string Folder, int Count, string? Error) For(IReadOnlyCollection<string> hardwareIds)
    {
        if (!Util.IsAdmin) return ("", 0, "needs admin");
        var ids = hardwareIds.Where(h => h.Length > 0).Select(h => "'" + h.Replace("'", "''") + "'").ToList();
        if (ids.Count == 0) return ("", 0, null);
        var infs = PowerShell.Run($"Get-CimInstance Win32_PnPSignedDriver | Where-Object {{ $_.HardWareID -in @({string.Join(",", ids)}) -and $_.InfName -like 'oem*.inf' }} | Select-Object -ExpandProperty InfName -Unique", 120_000)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(IsOemInf).ToList();
        if (infs.Count == 0) return ("", 0, null);   // they use Windows' own drivers: nothing to save
        var dir = NewFolder("before update");
        foreach (var inf in infs) Export(inf, dir);
        return (dir, Directory.GetDirectories(dir).Length, null);
    }

    public static bool IsOemInf(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^oem\d+\.inf$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    static string? Export(string what, string dir)
    {
        try
        {
            var psi = new ProcessStartInfo("pnputil.exe", $"/export-driver {what} \"{dir}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(900_000)) { try { p.Kill(true); } catch { } return "took too long"; }
            return p.ExitCode == 0 ? null : o.Result.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);
        }
        catch (Exception e) { return e.Message; }
    }
}

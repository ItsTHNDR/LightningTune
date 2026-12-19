using System.Text.Json;

namespace PcTuneUp;

public sealed class DiskInfo
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string Media { get; init; } = "";      // SSD / HDD / Unspecified
    public string Bus { get; init; } = "";        // NVMe / SATA / USB ...
    public string Health { get; init; } = "";     // Healthy / Warning / Unhealthy / Unknown
    public string Status { get; init; } = "";     // OK, Degraded, Predictive Failure ...
    public long Size { get; init; }
    public List<string> Letters { get; init; } = [];
    // Need admin; null when Windows won't say
    public int? Temp { get; init; }
    public int? Wear { get; init; }
    public long? Hours { get; init; }
    public long? Errors { get; init; }             // uncorrected read + write errors

    public bool IsHealthy => Health.Equals("Healthy", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Physical disks and their health, from Windows' storage info (same as Get-PhysicalDisk). Read only.</summary>
public static class Disks
{
    const string Script = """
        $parts = @(Get-Partition | Where-Object DriveLetter | Select-Object DiskNumber, DriveLetter)
        $disks = foreach ($d in Get-PhysicalDisk) {
          $r = $null
          try { $r = $d | Get-StorageReliabilityCounter -ErrorAction Stop } catch {}
          [pscustomobject]@{
            Number = [int]$d.DeviceId; Name = [string]$d.FriendlyName; Media = [string]$d.MediaType; Bus = [string]$d.BusType
            Health = [string]$d.HealthStatus; Status = [string]($d.OperationalStatus -join ', '); Size = [int64]$d.Size
            Letters = @($parts | Where-Object { $_.DiskNumber -eq [int]$d.DeviceId } | ForEach-Object { [string]$_.DriveLetter })
            Temp = $r.Temperature; Wear = $r.Wear; Hours = $r.PowerOnHours
            Errors = if ($r) { [int64]$r.ReadErrorsUncorrected + [int64]$r.WriteErrorsUncorrected } else { $null }
          }
        }
        ConvertTo-Json -InputObject @($disks) -Depth 3 -Compress
        """;

    public static List<DiskInfo> List() => Parse(PowerShell.Run(Script));

    public static List<DiskInfo> Parse(string json)
    {
        var list = new List<DiskInfo>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            static string S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            static long? L(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
            var letters = e.TryGetProperty("Letters", out var lv) && lv.ValueKind == JsonValueKind.Array
                ? lv.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Select(x => x + ":").OrderBy(x => x).ToList() : [];
            long? temp = L(e, "Temp"), hours = L(e, "Hours");
            list.Add(new DiskInfo
            {
                Number = (int)(L(e, "Number") ?? 0), Name = S(e, "Name").Trim(), Media = S(e, "Media"), Bus = S(e, "Bus"),
                Health = S(e, "Health"), Status = S(e, "Status"), Size = L(e, "Size") ?? 0, Letters = letters,
                Temp = temp > 0 ? (int)temp : null, Wear = temp > 0 ? (int?)L(e, "Wear") : null,
                Hours = hours > 0 ? hours : null, Errors = L(e, "Errors"),
            });
        }
        return list;
    }
}

/// <summary>Fixes for a drive letter, all from Windows' own tools (Repair-Volume = chkdsk, Optimize-Volume = TRIM or defrag). Need admin.</summary>
public static class DiskFix
{
    static string Letter(string l) => l.TrimEnd(':', '\\').ToUpperInvariant();

    /// <summary>Online scan, changes nothing. Returns NoErrorsFound, ScanErrorsFound, ... or an error line.</summary>
    public static string Scan(string letter) =>
        Last(PowerShell.Run($"try {{ [string](Repair-Volume -DriveLetter {Letter(letter)} -Scan -ErrorAction Stop) }} catch {{ 'Error: ' + $_.Exception.Message }}", 3_600_000));

    /// <summary>
    /// Fixes what the scan found. Spot fix takes the drive offline for a few seconds; Windows' own drive can't go
    /// offline, so its fix is set up for the next restart instead.
    /// </summary>
    public static string Fix(string letter)
    {
        string l = Letter(letter);
        bool system = string.Equals(Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd(':', '\\'), l, StringComparison.OrdinalIgnoreCase);
        if (system)
        {
            // Same as chkdsk C: /f answering "yes" to "check at next restart?"
            var outp = PowerShell.Run($"'Y' | chkdsk {l}: /f 2>&1 | Out-String", 300_000);
            return outp.Contains("next time the system restarts", StringComparison.OrdinalIgnoreCase) || outp.Contains("restart", StringComparison.OrdinalIgnoreCase)
                ? "ScheduledForRestart" : "Error: " + Last(outp);
        }
        return Last(PowerShell.Run($"try {{ [string](Repair-Volume -DriveLetter {l} -SpotFix -ErrorAction Stop) }} catch {{ 'Error: ' + $_.Exception.Message }}", 3_600_000));
    }

    /// <summary>TRIM on SSDs, defrag on hard drives (Windows picks). Returns "" when it went fine.</summary>
    public static string Optimize(string letter)
    {
        var outp = PowerShell.Run($"try {{ Optimize-Volume -DriveLetter {Letter(letter)} -ErrorAction Stop; 'OK' }} catch {{ 'Error: ' + $_.Exception.Message }}", 3_600_000);
        return Last(outp) == "OK" ? "" : Last(outp);
    }

    /// <summary>Plain words for Repair-Volume's answers.</summary>
    public static string Say(string result) => result switch
    {
        "NoErrorsFound" => "no errors",
        "ScanErrorsFound" or "SpotFixNeeded" => "found errors, hit Fix errors",
        "Repaired" or "NoErrorsFoundAfterRepair" => "fixed",
        "ScheduledForRestart" => "fix runs at your next restart",
        "OfflineScanAndFixNeeded" => "needs a deeper fix, try Fix errors",
        "" => "done",
        _ => result.StartsWith("Error: ") ? result[7..] : result,
    };

    static string Last(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
}

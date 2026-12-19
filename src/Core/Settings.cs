using System.Diagnostics;
using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace PcTuneUp;

/// <summary>Saved to %APPDATA%\PcTuneUp\settings.json.</summary>
public sealed class AppSettings
{
    public bool AlwaysAdmin { get; set; }
    public bool RunOnStartup { get; set; }
    public bool AutoSort { get; set; } = true;
    public bool AutoClean { get; set; }
    public string AutoCleanFrequency { get; set; } = "Weekly";   // Daily, Weekly, Monthly
    public string AutoCleanTime { get; set; } = "12:00";
    public string Theme { get; set; } = "Dark";
    public bool AutoCleanRecycleBin { get; set; }
    /// <summary>Cleaner tick per item id; missing = the item's default.</summary>
    public Dictionary<string, bool> CleanerChoices { get; set; } = [];
    public List<string> CustomFolders { get; set; } = [];
    public Dictionary<string, string> Sorts { get; set; } = [];
    public DateTime? LastAutoClean { get; set; }
    public long LastAutoCleanFreed { get; set; }
    public DateTime? LastSeenAutoClean { get; set; }
    public string? LastVersionSeen { get; set; }          // for the What's new popup
    public string? BigFilesDrive { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; } = true;           // the X hides it to the tray, Exit in the tray menu quits
    public bool StartInTray { get; set; }                 // only used when Run on startup is on
    public bool TrayTipShown { get; set; }
    public List<IgnoredItem> Ignored { get; set; } = [];   // updates you said to skip (App/Driver Updates)
    public List<CustomTheme> CustomThemes { get; set; } = [];   // themes you made (Create Theme)
    public bool RestorePointFirst { get; set; } = true;     // before drivers, disk fixes, removing apps, services, network reset
    public DateTime? LastRestorePoint { get; set; }
    public bool DriverBackupFirst { get; set; } = true;     // saves the old driver before Driver Updates installs a new one
    public Dictionary<string, string> ServiceModes { get; set; } = [];   // how a service started before we turned it off
    public bool TrayStats { get; set; } = true;               // hover the tray icon for CPU, RAM, GPU
    public string BackgroundChecks { get; set; } = "Daily";  // Off, Daily, Weekly: updates, drivers and disks while it sits in the tray
    public DateTime? LastBackgroundCheck { get; set; }

    /// <summary>Old (v0.1.0) saved ticks: a list of names from the fixed list. Read for carry-over only.</summary>
    public List<string>? CleanerTicks { get; set; }

    static readonly HashSet<string> OldFixedList =
    [
        "Temp files", "NVIDIA shader cache", "DirectX shader cache", "Unity package cache", "After Effects disk cache",
        "Crash dumps & error reports", "Edge cache", "Chrome cache", "Discord cache", "Thumbnail cache", "Recycle Bin",
    ];

    /// <summary>Auto-clean's own picks (set through Customize). Null = not customized yet: follow the Cleaner's ticks.</summary>
    public Dictionary<string, bool>? AutoCleanChoices { get; set; }

    public bool AutoCleans(JunkItem i) =>
        AutoCleanChoices == null ? (i is RecycleBinItem ? AutoCleanRecycleBin : Ticked(i))
        : AutoCleanChoices.TryGetValue(i.Id, out var on) ? on
        : i.DefaultOn;

    public bool Ticked(JunkItem i) =>
        CleanerChoices.TryGetValue(i.Id, out var on) ? on
        : CleanerTicks != null && OldFixedList.Contains(i.Id) ? CleanerTicks.Contains(i.Id)
        : i.DefaultOn;

    public static readonly string Folder =Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcTuneUp");
    public static string DefaultPath => Path.Combine(Folder, "settings.json");
    public static AppSettings Current { get; private set; } = Load();

    public static AppSettings Load(string? path = null)
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path ?? DefaultPath)) ?? new(); }
        catch { return new(); }
    }

    public void Save(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // A scheduled auto-clean may have written while the app was open: keep its result
            var disk = Load(path);
            if (disk.LastAutoClean > LastAutoClean) { LastAutoClean = disk.LastAutoClean; LastAutoCleanFreed = disk.LastAutoCleanFreed; }
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

/// <summary>"Run on startup": a value in the user's Run key that opens the app minimized.</summary>
public static class AutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";   // Task Manager's on/off flags
    const string ValueName = "LightningTune";
    const string OldName = "PcTuneUp";   // pre-0.1.56 name; an old "off" flag on it kept LightningTune from starting

    static string Approved(string? keyPath) => keyPath == null ? ApprovedKey : keyPath + @"\Approved";

    public static bool Set(bool on, string? keyPath = null)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(keyPath ?? RunKey, writable: true);
            using var a = Registry.CurrentUser.OpenSubKey(Approved(keyPath), writable: true);
            k.DeleteValue(OldName, false);
            a?.DeleteValue(OldName, false);
            if (on) { k.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --startup"); a?.DeleteValue(ValueName, false); }   // no flag = on
            else k.DeleteValue(ValueName, false);
            return true;
        }
        catch { return false; }
    }

    public static bool IsSet(string? keyPath = null)
    {
        using var k = Registry.CurrentUser.OpenSubKey(keyPath ?? RunKey);
        return k?.GetValue(ValueName) != null || k?.GetValue(OldName) != null;
    }

    /// <summary>Moves an old "PcTuneUp" entry to "LightningTune", pointing at this exe. Returns true if it moved one.</summary>
    public static bool Migrate(string? keyPath = null)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(keyPath ?? RunKey))
            if (k?.GetValue(OldName) == null) return false;
        return Set(true, keyPath);
    }
}

/// <summary>Auto-clean = a Task Scheduler task (current user, no admin) that runs "PcTuneUp.exe --autoclean".</summary>
public static class AutoCleanTask
{
    public const string TaskName = "PcTuneUp Auto-clean";   // kept from the old name so existing setups keep working

    public static string BuildXml(string frequency, string time, string command, string arguments)
    {
        var parts = time.Split(':');
        var start = DateTime.Today.AddHours(int.Parse(parts[0])).AddMinutes(int.Parse(parts[1]));
        string schedule = frequency switch
        {
            "Daily" => "<ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>",
            "Monthly" => "<ScheduleByMonth><DaysOfMonth><Day>1</Day></DaysOfMonth><Months><January/><February/><March/><April/><May/><June/><July/><August/><September/><October/><November/><December/></Months></ScheduleByMonth>",
            _ => "<ScheduleByWeek><DaysOfWeek><Sunday/></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek>",
        };
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>LightningTune auto-clean</Description></RegistrationInfo>
              <Triggers>
                <CalendarTrigger>
                  <StartBoundary>{start:yyyy-MM-ddTHH:mm:ss}</StartBoundary>
                  <Enabled>true</Enabled>
                  {schedule}
                </CalendarTrigger>
              </Triggers>
              <Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(command)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    public static bool Register(string frequency, string time, string? taskName = null, string? command = null, string arguments = "--autoclean")
    {
        var xmlPath = Path.Combine(Path.GetTempPath(), $"pctuneup-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xmlPath, BuildXml(frequency, time, command ?? Environment.ProcessPath!, arguments), Encoding.Unicode);
            return Schtasks($"/Create /TN \"{taskName ?? TaskName}\" /XML \"{xmlPath}\" /F") == 0;
        }
        finally { try { File.Delete(xmlPath); } catch { } }
    }

    public static bool Remove(string? taskName = null) => Schtasks($"/Delete /TN \"{taskName ?? TaskName}\" /F") == 0 || !Exists(taskName);

    public static bool Exists(string? taskName = null) => Schtasks($"/Query /TN \"{taskName ?? TaskName}\"") == 0;

    static int Schtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
        catch { return -1; }
    }
}

/// <summary>What the scheduled run cleans, with the usual safety rules.</summary>
public static class AutoClean
{
    /// <summary>Spots auto-clean can use: everything found except admin-only ones (the scheduled run isn't elevated).</summary>
    public static List<JunkItem> Candidates(AppSettings s) => Catalog.Discover(s).Where(i => !i.RequiresAdmin && i.Category != JunkCategory.Privacy).ToList();   // privacy never runs on its own

    public static List<JunkItem> Plan(AppSettings s) => Candidates(s).Where(s.AutoCleans).ToList();

    public static int Run()
    {
        var s = AppSettings.Load();
        long freed = 0;
        var log = new StringBuilder($"--- Auto-clean {DateTime.Now:yyyy-MM-dd} {Util.Clock(DateTime.Now)} ---\r\n");
        foreach (var it in Plan(s))
        {
            var r = it.Clean();
            freed += r.FreedBytes;
            log.AppendLine(r.SkippedReason != null ? $"{it.Name}: skipped, {r.SkippedReason}" : $"{it.Name}: freed {Report.Fmt(r.FreedBytes)}");
        }
        log.AppendLine($"Total freed: {Report.Fmt(freed)}");
        try
        {
            Directory.CreateDirectory(AppSettings.Folder);
            File.AppendAllText(Path.Combine(AppSettings.Folder, "autoclean.log"), log.ToString());
        }
        catch { }
        s.LastAutoClean = DateTime.Now;
        s.LastAutoCleanFreed = freed;
        s.Save();
        return 0;
    }
}

/// <summary>An update you chose to ignore. Where = the tab it was in, Key = what it's matched by (winget id, driver name).</summary>
public sealed record IgnoredItem(string Where, string Key, string Name, string Detail, DateTime When);

/// <summary>Ignore list shared by App Updates, Driver Updates and the Ignored window in Settings.</summary>
public static class Ignore
{
    public const string Apps = "App Updates", Drivers = "Driver Updates";

    /// <summary>Fires when the list changes, so the tabs can show or hide items again.</summary>
    public static event Action? Changed;

    public static bool Has(string where, string key) =>
        AppSettings.Current.Ignored.Any(i => i.Where == where && i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static void Add(string where, string key, string name, string detail)
    {
        var s = AppSettings.Current;
        if (Has(where, key)) return;
        s.Ignored.Add(new IgnoredItem(where, key, name, detail, DateTime.Now));
        s.Save();
    }

    public static void Remove(IEnumerable<IgnoredItem> items)
    {
        var s = AppSettings.Current;
        var gone = items.ToHashSet();
        if (s.Ignored.RemoveAll(gone.Contains) == 0) return;
        s.Save();
        Changed?.Invoke();
    }
}

using Microsoft.Win32;

namespace PcTuneUp;

public sealed class StartupEntry
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required bool ForAllUsers { get; init; }
    /// <summary>Hive holding the on/off flag (same place Task Manager and Settings use).</summary>
    public required RegistryKey ApprovedRoot { get; init; }
    public required string ApprovedSub { get; init; }   // Run, Run32 or StartupFolder
    public required string ApprovedName { get; init; }
    public bool Enabled { get; set; }
}

/// <summary>
/// Turns startup apps on/off the same way Task Manager does: a flag under StartupApproved.
/// The app's own Run entry or shortcut is never deleted, so flipping back always works.
/// </summary>
public static class StartupManager
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedBase = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public static List<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        AddRun(list, Registry.CurrentUser, RunKey, "Run", false);
        AddRun(list, Registry.LocalMachine, RunKey, "Run", true);
        AddRun(list, Registry.LocalMachine, Run32Key, "Run32", true);
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, false);
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, true);
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static void AddRun(List<StartupEntry> list, RegistryKey root, string key, string sub, bool allUsers)
    {
        try
        {
            using var k = root.OpenSubKey(key);
            if (k == null) return;
            foreach (var name in k.GetValueNames())
            {
                if (string.IsNullOrEmpty(name)) continue;
                list.Add(new StartupEntry
                {
                    Name = name, Command = k.GetValue(name)?.ToString() ?? "", ForAllUsers = allUsers,
                    ApprovedRoot = root, ApprovedSub = sub, ApprovedName = name,
                    Enabled = IsEnabled(root, ApprovedBase, sub, name),
                });
            }
        }
        catch { }
    }

    static void AddFolder(List<StartupEntry> list, string folder, RegistryKey root, bool allUsers)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        foreach (var f in Directory.GetFiles(folder))
        {
            var file = Path.GetFileName(f);
            if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new StartupEntry
            {
                Name = Path.GetFileNameWithoutExtension(f), Command = f, ForAllUsers = allUsers,
                ApprovedRoot = root, ApprovedSub = "StartupFolder", ApprovedName = file,
                Enabled = IsEnabled(root, ApprovedBase, "StartupFolder", file),
            });
        }
    }

    /// <summary>No flag = on. First byte even (02/06) = on, odd (03/07) = off.</summary>
    public static bool IsEnabled(RegistryKey root, string baseKey, string sub, string name)
    {
        try
        {
            using var k = root.OpenSubKey(baseKey + "\\" + sub);
            return k?.GetValue(name) is not byte[] b || b.Length == 0 || (b[0] & 1) == 0;
        }
        catch { return true; }
    }

    /// <summary>Returns false if Windows refuses (all-users entries need admin).</summary>
    public static bool SetEnabled(RegistryKey root, string baseKey, string sub, string name, bool on)
    {
        try
        {
            using var k = root.CreateSubKey(baseKey + "\\" + sub, writable: true);
            var b = new byte[12];
            b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4);
            k.SetValue(name, b, RegistryValueKind.Binary);
            return true;
        }
        catch { return false; }
    }

    public static bool SetEnabled(StartupEntry e, bool on)
    {
        bool ok = SetEnabled(e.ApprovedRoot, ApprovedBase, e.ApprovedSub, e.ApprovedName, on);
        if (ok) e.Enabled = on;
        return ok;
    }

    /// <summary>Pulls the program path out of a command line for display.</summary>
    public static string ProgramPath(string command)
    {
        var c = command.Trim();
        if (c.StartsWith('"')) { int end = c.IndexOf('"', 1); return end > 0 ? c[1..end] : c.Trim('"'); }
        int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? c[..(exe + 4)] : c.Split(' ')[0];
    }
}

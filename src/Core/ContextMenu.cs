using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PcTuneUp;

/// <summary>
/// One extra entry in Explorer's right-click menu (the "Show more options" one). Verb = a command line under shell\,
/// Handler = a shell extension DLL under shellex\ContextMenuHandlers. Windows' own entries aren't listed.
/// </summary>
public sealed record MenuEntry(string Id, string Name, string Where, string Target, bool IsVerb, List<string> Keys, string? Clsid, bool Machine, bool Enabled, bool Dead);

public static class RightClickMenu
{
    static readonly (string Key, string Where)[] Bases =
    [
        ("*", "files"), ("AllFilesystemObjects", "files and folders"), ("Directory", "folders"), ("Folder", "folders"),
        ("Directory\\Background", "folder background"), ("DesktopBackground", "desktop"), ("Drive", "drives"),
    ];
    const string BlockedKey = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

    static RegistryKey Base(RegistryHive h) => RegistryKey.OpenBaseKey(h, RegistryView.Registry64);
    static RegistryKey? Classes(bool machine) => Base(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser).OpenSubKey(@"Software\Classes");
    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>True for files inside Windows' folder: those entries are Windows' own and stay hidden here.</summary>
    public static bool IsWindowsFile(string path) =>
        path.Length == 0 || Environment.ExpandEnvironmentVariables(path).StartsWith(WinDir + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>"cmd.exe" to C:\Windows\System32\cmd.exe: bare names are looked up like Windows does (System32, Windows, PATH).</summary>
    public static string Resolve(string exe)
    {
        exe = Environment.ExpandEnvironmentVariables(exe);
        if (exe.Length == 0 || Path.IsPathRooted(exe)) return exe;
        var dirs = new[] { Environment.SystemDirectory, WinDir }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
        foreach (var d in dirs)
        {
            try
            {
                var p = Path.Combine(d.Trim(), exe);
                if (File.Exists(p)) return p;
                if (!Path.HasExtension(exe) && File.Exists(p + ".exe")) return p + ".exe";
            }
            catch { }
        }
        return exe;
    }

    public static List<MenuEntry> List()

    {
        var found = new Dictionary<string, MenuEntry>(StringComparer.OrdinalIgnoreCase);
        var blocked = BlockedSet();
        foreach (bool machine in new[] { false, true })   // just-you entries win over all-users ones with the same name
        {
            using var classes = Classes(machine);
            if (classes == null) continue;
            foreach (var (b, where) in Bases)
            {
                // Verbs: shell\<name>\command
                using (var shell = classes.OpenSubKey(b + "\\shell"))
                    foreach (var verb in shell?.GetSubKeyNames() ?? [])
                    {
                        using var vk = shell!.OpenSubKey(verb);
                        if (vk == null) continue;
                        string cmd;
                        using (var ck = vk.OpenSubKey("command")) cmd = ck?.GetValue("") as string ?? "";
                        if (cmd.Length == 0) continue;   // Windows' built-ins use DelegateExecute, no command line
                        var exe = Resolve(StartupManager.ProgramPath(cmd));
                        if (IsWindowsFile(exe)) continue;
                        string id = "verb:" + verb;
                        string key = $"{(machine ? "HKLM" : "HKCU")}\\{b}\\shell\\{verb}";
                        if (found.TryGetValue(id, out var have))
                        {
                            if (have.Machine == machine && !have.Keys.Contains(key)) { have.Keys.Add(key); found[id] = have with { Where = Join(have.Where, where) }; }
                            continue;
                        }
                        string name = Clean(vk.GetValue("MUIVerb") as string ?? vk.GetValue("") as string ?? verb);
                        bool on = vk.GetValue("LegacyDisable") == null;
                        found[id] = new MenuEntry(id, name, where, exe, true, [key], null, machine, on, !File.Exists(Environment.ExpandEnvironmentVariables(exe)));
                    }

                // Handlers: shellex\ContextMenuHandlers\<name> = {CLSID}
                using (var hx = classes.OpenSubKey(b + "\\shellex\\ContextMenuHandlers"))
                    foreach (var h in hx?.GetSubKeyNames() ?? [])
                    {
                        using var hk = hx!.OpenSubKey(h);
                        string clsid = hk?.GetValue("") as string ?? "";
                        if (!IsGuid(clsid)) clsid = IsGuid(h) ? h : "";
                        if (clsid.Length == 0) continue;
                        string id = "clsid:" + clsid.ToUpperInvariant();
                        if (found.TryGetValue(id, out var have)) { found[id] = have with { Where = Join(have.Where, where) }; continue; }
                        var dll = DllOf(clsid) is { } dp ? Resolve(dp) : null;
                        if (dll == null || IsWindowsFile(dll)) continue;
                        string name = IsGuid(h) ? Clean(ClassName(clsid) ?? Path.GetFileNameWithoutExtension(dll)) : h;
                        found[id] = new MenuEntry(id, name, where, dll, false, [], clsid, blocked.Machine.Contains(clsid), !blocked.All.Contains(clsid),
                            !File.Exists(Environment.ExpandEnvironmentVariables(dll)));
                    }
            }
        }
        return found.Values.OrderByDescending(e => e.Dead).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string Join(string a, string b) => a.Split(", ").Contains(b) ? a : a + ", " + b;
    static bool IsGuid(string s) => s.Length == 38 && s[0] == '{' && Guid.TryParse(s, out _);

    static (HashSet<string> All, HashSet<string> Machine) BlockedSet()
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var machine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            using var k = Base(hive).OpenSubKey(BlockedKey);
            foreach (var n in k?.GetValueNames() ?? []) { all.Add(n); if (hive == RegistryHive.LocalMachine) machine.Add(n); }
        }
        return (all, machine);
    }

    static string? DllOf(string clsid)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            using var k = Base(hive).OpenSubKey($@"Software\Classes\CLSID\{clsid}\InprocServer32");
            if (k?.GetValue("") is string p && p.Length > 0) return p.Trim('"');
        }
        return null;
    }

    static string? ClassName(string clsid)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            using var k = Base(hive).OpenSubKey($@"Software\Classes\CLSID\{clsid}");
            if (k?.GetValue("") is string n && n.Length > 0) return n;
        }
        return null;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int SHLoadIndirectString(string source, StringBuilder outBuf, int size, IntPtr reserved);

    /// <summary>"@shell32.dll,-123" to text, and no "&" accelerators.</summary>
    public static string Clean(string s)
    {
        if (s.StartsWith('@'))
        {
            var sb = new StringBuilder(512);
            if (SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0) s = sb.ToString();
        }
        return s.Replace("&&", "\u0001").Replace("&", "").Replace("\u0001", "&").Trim();
    }

    /// <summary>Whether turning it on/off needs admin (all-users verbs, handlers blocked for all users).</summary>
    public static bool NeedsAdmin(MenuEntry e) => e.Machine;

    /// <summary>Shows or hides it. Verbs get LegacyDisable (Windows' own off switch), handlers go on your blocked list. Nothing gets deleted.</summary>
    public static bool Set(MenuEntry e, bool on)
    {
        try
        {
            if (e.IsVerb)
            {
                foreach (var key in e.Keys)
                {
                    bool machine = key.StartsWith("HKLM");
                    using var k = Base(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser).OpenSubKey(@"Software\Classes\" + key[5..], writable: true);
                    if (k == null) continue;
                    if (on) k.DeleteValue("LegacyDisable", false); else k.SetValue("LegacyDisable", "");
                }
                return true;
            }
            foreach (var hive in on && e.Machine ? new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine } : new[] { RegistryHive.CurrentUser })
            {
                using var k = Base(hive).CreateSubKey(BlockedKey, writable: true);
                if (on) k.DeleteValue(e.Clsid!, false); else k.SetValue(e.Clsid!, "");
            }
            return true;
        }
        catch { return false; }
    }
}

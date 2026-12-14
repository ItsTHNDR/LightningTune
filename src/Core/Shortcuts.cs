using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;

namespace PcTuneUp;

public sealed class BrokenShortcut
{
    public required string Path { get; init; }
    public required string Target { get; init; }
    public required string Where { get; init; }
    public required bool ForAllUsers { get; init; }
}

/// <summary>Finds .lnk shortcuts whose target file or folder is gone. Removal goes to the Recycle Bin.</summary>
public static class Shortcuts
{
    public static List<(string Folder, string Where, bool Recurse, bool AllUsers)> DefaultPlaces() =>
    [
        (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop", false, false),
        (Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Public desktop", false, true),
        (Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Start menu", true, false),
        (Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Start menu, all users", true, true),
    ];

    public static List<BrokenShortcut> Find(List<(string Folder, string Where, bool Recurse, bool AllUsers)>? places = null)
    {
        var list = new List<BrokenShortcut>();
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return list;
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            foreach (var (folder, where, recurse, allUsers) in places ?? DefaultPlaces())
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                var opts = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = recurse };
                foreach (var file in Directory.EnumerateFiles(folder, "*.lnk", opts))
                {
                    string target;
                    try { dynamic sc = shell.CreateShortcut(file); target = (string)sc.TargetPath; }
                    catch { continue; }
                    // Empty target = Store app / installer shortcut, network targets can't be judged: leave alone
                    if (string.IsNullOrWhiteSpace(target) || target.StartsWith(@"\\")) continue;
                    if (File.Exists(target) || Directory.Exists(target)) continue;
                    list.Add(new BrokenShortcut { Path = file, Target = target, Where = where, ForAllUsers = allUsers });
                }
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return list.OrderBy(s => s.Where).ThenBy(s => System.IO.Path.GetFileName(s.Path)).ToList();
    }

    public static bool Remove(BrokenShortcut s)
    {
        try
        {
            FileSystem.DeleteFile(s.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            return !File.Exists(s.Path);
        }
        catch { return false; }
    }
}

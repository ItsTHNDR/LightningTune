namespace PcTuneUp;

/// <summary>The fixed list of junk spots. The app never deletes anywhere else. Edit here to add or remove spots.</summary>
public static class Targets
{
    public static List<JunkItem> All() =>
    [
        new TempItem
        {
            Name = "Temp files",
            Note = "Skips stuff in use, Blender autosaves and Claude's folder",
        },
        new FolderItem
        {
            Name = "NVIDIA shader cache",
            Note = "Rebuilds itself, first game launch may stutter",
            Folders = [@"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache"],
        },
        new FolderItem
        {
            Name = "DirectX shader cache",
            Note = "Rebuilds itself",
            Folders = [@"%LOCALAPPDATA%\D3DSCache"],
        },
        new FolderItem
        {
            Name = "Unity package cache",
            Note = "Re-downloads when you open a project",
            Folders = [@"%LOCALAPPDATA%\Unity\cache", @"%LOCALAPPDATA%\Unity\Caches"],
            BlockedBy = ["Unity", "Unity Hub"],
        },
        new FolderItem
        {
            Name = "After Effects disk cache",
            Note = "E:\\AETemp, rebuilds while you work",
            Folders = [@"E:\AETemp\Adobe\After Effects\*"],
            BlockedBy = ["AfterFX"],
        },
        new FolderItem
        {
            Name = "Crash dumps & error reports",
            Note = "Old crash logs, system ones need admin",
            Folders =
            [
                @"%LOCALAPPDATA%\CrashDumps",
                @"%LOCALAPPDATA%\Microsoft\Windows\WER",
                @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
                @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
                @"C:\ProgramData\Microsoft\Windows\WER\Temp",
            ],
        },
        new FolderItem
        {
            Name = "Edge cache",
            Note = "Keeps logins and history",
            Folders =
            [
                @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Cache",
                @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Code Cache",
                @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\GPUCache",
            ],
            BlockedBy = ["msedge"],
        },
        new FolderItem
        {
            Name = "Chrome cache",
            Note = "Keeps logins and history",
            Folders =
            [
                @"%LOCALAPPDATA%\Google\Chrome\User Data\*\Cache",
                @"%LOCALAPPDATA%\Google\Chrome\User Data\*\Code Cache",
                @"%LOCALAPPDATA%\Google\Chrome\User Data\*\GPUCache",
            ],
            BlockedBy = ["chrome"],
        },
        new FolderItem
        {
            Name = "Discord cache",
            Note = "Keeps your login",
            Folders = [@"%APPDATA%\discord\Cache", @"%APPDATA%\discord\Code Cache", @"%APPDATA%\discord\GPUCache"],
            BlockedBy = ["Discord"],
        },
        new FolderItem
        {
            Name = "Thumbnail cache",
            Note = "Explorer locks some, those get skipped",
            Folders = [@"%LOCALAPPDATA%\Microsoft\Windows\Explorer"],
            Filter = "thumbcache_*.db",
        },
        new RecycleBinItem
        {
            Name = "Recycle Bin",
            Note = "Permanent, no undo. Off by default",
            DefaultOn = false,
        },
    ];
}

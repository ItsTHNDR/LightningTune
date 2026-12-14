using System.Security.Principal;

namespace PcTuneUp;

public static class Util
{
    /// <summary>Opens Explorer on a file (selected) or a folder. A path that's gone opens the nearest folder that still exists.</summary>
    public static void ShowInExplorer(string path)
    {
        try
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (File.Exists(path)) { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose(); return; }
            var dir = path;
            while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
            if (!string.IsNullOrEmpty(dir)) System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"")?.Dispose();
        }
        catch { }
    }

    /// <summary>12-hour time like 9:00AM.</summary>
    public static string Clock(DateTime t) => t.ToString("h:mmtt", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"21:00" (how times are saved) shown as 9:00PM.</summary>
    public static string Clock(string hhmm) => TimeSpan.TryParse(hhmm, out var ts) ? Clock(DateTime.Today + ts) : hhmm;

    public static readonly bool IsAdmin =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Starts a new copy of the app with admin rights (Windows shows its prompt). False if the user said no.</summary>
    public static bool RelaunchAsAdmin(string args = "")
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, args)
            {
                UseShellExecute = true, Verb = "runas",
            });
            return true;
        }
        catch { return false; }
    }

    /// <summary>Runs work on its own STA thread so the window stays responsive (shell/COM calls want STA).</summary>
    public static Task<T> OnSta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception e) { tcs.SetException(e); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }
}

public static class PowerShell
{
    /// <summary>Runs a script in a hidden Windows PowerShell and returns what it printed (stdout).</summary>
    public static string Run(string script, int timeoutMs = 120_000)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue'\n" + script));
        var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } throw new TimeoutException("PowerShell took too long"); }
        return outTask.Result;
    }
}

using System.Security.Principal;

namespace PcTuneUp;

public static class Util
{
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

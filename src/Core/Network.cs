using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace PcTuneUp;

public sealed record NetAdapter(string Id, string Name, int Index, string Ip, string Gateway, string[] Dns, bool AutoDns, long Speed);

/// <summary>Network fixes: DNS flush, new IP, full reset, and picking a DNS server. Reading never needs admin, changing mostly does.</summary>
public static class NetFix
{
    public static readonly (string Name, string[] Servers, string Note)[] Providers =
    [
        ("Automatic", [], "Whatever your router or internet provider gives"),
        ("Cloudflare", ["1.1.1.1", "1.0.0.1"], "Fast, doesn't keep logs"),
        ("Google", ["8.8.8.8", "8.8.4.4"], "Fast and reliable"),
        ("Quad9", ["9.9.9.9", "149.112.112.112"], "Blocks known bad websites"),
    ];

    /// <summary>Connected adapters with a router (the ones the internet goes through).</summary>
    public static List<NetAdapter> Adapters()
    {
        var list = new List<NetAdapter>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var p = n.GetIPProperties();
                var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any));
                if (gw == null) continue;
                var ip = p.UnicastAddresses.Select(u => u.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                var dns = p.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToArray();
                int index = p.GetIPv4Properties()?.Index ?? -1;
                list.Add(new NetAdapter(n.Id, n.Name, index, ip?.ToString() ?? "", gw.ToString(), dns, IsAutoDns(n.Id), n.Speed));
            }
            catch { }
        }
        return list;
    }

    /// <summary>No NameServer set by hand = DNS comes from the router.</summary>
    static bool IsAutoDns(string id)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{id}");
        return string.IsNullOrWhiteSpace(k?.GetValue("NameServer") as string);
    }

    public static string ProviderOf(NetAdapter a)
    {
        if (a.AutoDns) return "Automatic";
        foreach (var p in Providers.Skip(1))
            if (a.Dns.Length > 0 && a.Dns.All(d => p.Servers.Contains(d))) return p.Name;
        return "Custom";
    }

    /// <summary>Round trip to Cloudflare in ms (best of 3), null when offline.</summary>
    public static long? Ping(string host = "1.1.1.1")
    {
        long? best = null;
        using var ping = new Ping();
        for (int i = 0; i < 3; i++)
        {
            try
            {
                var r = ping.Send(host, 1500);
                if (r.Status == IPStatus.Success) best = best == null ? r.RoundtripTime : Math.Min(best.Value, r.RoundtripTime);
            }
            catch { }
        }
        return best;
    }

    public static string FlushDns() => Run("ipconfig.exe", "/flushdns").Ok ? "DNS cache cleared" : "Couldn't clear the DNS cache";

    /// <summary>Gives the address back and asks the router for a new one. The internet drops for a few seconds.</summary>
    public static string RenewIp()
    {
        if (!Util.IsAdmin) return "Needs admin";
        Run("ipconfig.exe", "/release");
        var r = Run("ipconfig.exe", "/renew");
        return r.Ok ? "Got a fresh IP address" : "Renew didn't finish, your connection may need a minute";
    }

    /// <summary>Winsock and TCP/IP back to Windows' defaults. Takes a restart to finish.</summary>
    public static string Reset()
    {
        if (!Util.IsAdmin) return "Needs admin";
        var a = Run("netsh.exe", "winsock reset");
        var b = Run("netsh.exe", "int ip reset");
        return a.Ok || b.Ok ? "Network settings reset, restart your PC to finish" : "Couldn't reset the network settings";
    }

    /// <summary>Sets DNS on these adapters; empty servers = back to automatic. Needs admin.</summary>
    public static string? SetDns(IEnumerable<NetAdapter> adapters, string[] servers)
    {
        if (!Util.IsAdmin) return "needs admin";
        foreach (var a in adapters.Where(a => a.Index >= 0))
        {
            string cmd = servers.Length == 0
                ? $"Set-DnsClientServerAddress -InterfaceIndex {a.Index} -ResetServerAddresses -ErrorAction Stop"
                : $"Set-DnsClientServerAddress -InterfaceIndex {a.Index} -ServerAddresses ({string.Join(",", servers.Select(s => $"'{s}'"))}) -ErrorAction Stop";
            var outp = PowerShell.Run($"try {{ {cmd}; 'OK' }} catch {{ 'Error: ' + $_.Exception.Message }}", 60_000);
            var last = outp.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
            if (last != "OK") return last.StartsWith("Error: ") ? last[7..] : "Windows didn't say why";
        }
        Run("ipconfig.exe", "/flushdns");
        return null;
    }

    static (bool Ok, string Out) Run(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(120_000)) { try { p.Kill(); } catch { } return (false, ""); }
            return (p.ExitCode == 0, o.Result);
        }
        catch (Exception e) { return (false, e.Message); }
    }
}

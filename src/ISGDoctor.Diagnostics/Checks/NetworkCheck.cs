using System.Net.NetworkInformation;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>
/// Connectivity probe: adapters up, raw internet reachable (ping a literal IP so
/// DNS is not involved), and DNS resolution. By separating the two it can tell
/// "no internet" from "DNS broken" and recommend the matching repair.
/// </summary>
public sealed class NetworkCheck : IDiagnosticCheck
{
    public string Category => "Network";
    public int Order => 55;

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        var items = new List<CheckItem>();
        var worst = CheckStatus.Ok;
        var recommend = new List<string>();

        // active adapters (real connections only — not WFP/QoS filter pseudo-adapters)
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces()
                .Where(IsRealAdapter)
                .ToList();
            items.Add(new("Active adapters",
                up.Count == 0 ? "None" : string.Join(", ", up.Select(n => n.Name).Take(3)),
                up.Count == 0 ? CheckStatus.Problem : CheckStatus.Ok));
            if (up.Count == 0) worst = CheckStatus.Problem;
        }
        catch (Exception ex) { log.Report($"    adapter enum failed: {ex.Message}"); }

        // internet reachability (literal IP — no DNS)
        bool inet = false;
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync("1.1.1.1", 2000).ConfigureAwait(false);
            inet = reply.Status == IPStatus.Success;
            items.Add(new("Internet (1.1.1.1)",
                inet ? $"Reachable ({reply.RoundtripTime} ms)" : "Unreachable",
                inet ? CheckStatus.Ok : CheckStatus.Problem));
            if (!inet)
            {
                worst = CheckStatus.Problem;
                recommend.Add(RepairIds.ResetWinsock);
                recommend.Add(RepairIds.FlushDns);
            }
        }
        catch (Exception ex) { log.Report($"    ping failed: {ex.Message}"); }

        // DNS resolution
        try
        {
            ct.ThrowIfCancellationRequested();
            var dnsOk = false;
            var resolve = System.Net.Dns.GetHostAddressesAsync("www.microsoft.com");
            if (await Task.WhenAny(resolve, Task.Delay(3000, ct)).ConfigureAwait(false) == resolve)
            {
                try { dnsOk = (await resolve.ConfigureAwait(false)).Length > 0; }
                catch { dnsOk = false; } // resolution failed — observed, not just inferred
            }
            else
            {
                // Timed out: if the lookup later faults, observe it so it never
                // surfaces as an UnobservedTaskException.
                _ = resolve.ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            items.Add(new("DNS resolution", dnsOk ? "OK" : "Failed",
                dnsOk ? CheckStatus.Ok : CheckStatus.Warning));
            if (!dnsOk)
            {
                if (worst < CheckStatus.Warning) worst = CheckStatus.Warning;
                if (!recommend.Contains(RepairIds.FlushDns)) recommend.Add(RepairIds.FlushDns);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.Report($"    DNS test failed: {ex.Message}"); }

        return new CheckResult
        {
            Category = Category,
            Status = worst,
            Summary = worst switch
            {
                CheckStatus.Problem => "No internet connectivity.",
                CheckStatus.Warning => "Connected, but DNS is flaky.",
                _ => "Network is healthy."
            },
            Items = items,
            RecommendedRepairs = recommend
        };
    }

    /// <summary>A real, usable connection — has a default gateway or a routable IP,
    /// and isn't one of Windows' WFP/QoS filter pseudo-adapters that report "Up".</summary>
    private static bool IsRealAdapter(NetworkInterface n)
    {
        if (n.OperationalStatus != OperationalStatus.Up) return false;
        if (n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) return false;

        var label = $"{n.Name} {n.Description}";
        if (label.Contains("Filter", StringComparison.OrdinalIgnoreCase)
         || label.Contains("QoS", StringComparison.OrdinalIgnoreCase)
         || label.Contains("WFP", StringComparison.OrdinalIgnoreCase)
         || label.Contains("Miniport", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var p = n.GetIPProperties();
            bool gateway = p.GatewayAddresses.Any(g => g.Address is { } a && !a.ToString().StartsWith("0."));
            bool routableIp = p.UnicastAddresses.Any(u =>
                u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                && !u.Address.ToString().StartsWith("169.254."));
            return gateway || routableIp;
        }
        catch { return false; }
    }
}

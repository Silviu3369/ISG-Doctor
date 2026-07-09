using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Diagnostics;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>
/// Connectivity probe: usable adapters, a direct external TCP connection, and DNS
/// resolution. A failed connection to one public endpoint is reported as
/// inconclusive, not as proof that the local network stack needs resetting.
/// </summary>
public sealed class NetworkCheck : IDiagnosticCheck
{
    public string Category => "Network";
    public int Order => 55;

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        var items = new List<CheckItem>();
        var worst = CheckStatus.Ok;
        var hasUsableAdapter = false;

        // Active adapters: real connections only, not WFP/QoS filter pseudo-adapters.
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces()
                .Where(IsRealAdapter)
                .ToList();
            hasUsableAdapter = up.Count > 0;
            items.Add(new CheckItem(
                "Active adapters",
                hasUsableAdapter ? string.Join(", ", up.Select(n => n.Name).Take(3)) : "None",
                hasUsableAdapter ? CheckStatus.Ok : CheckStatus.Problem));
            if (!hasUsableAdapter) worst = CheckStatus.Problem;
        }
        catch (Exception ex)
        {
            log.Report($"    adapter enum failed: {ex.Message}");
        }

        // TCP avoids ICMP-specific false positives. Its failure remains
        // inconclusive because corporate networks and VPNs can block one endpoint.
        var externalConnectivityConfirmed = false;
        if (hasUsableAdapter)
        {
            try
            {
                externalConnectivityConfirmed = await CanReachExternalTcpAsync(ct).ConfigureAwait(false);
                items.Add(new CheckItem(
                    "External TCP probe",
                    externalConnectivityConfirmed ? "Reachable" : "Could not confirm (endpoint may be blocked)",
                    externalConnectivityConfirmed ? CheckStatus.Ok : CheckStatus.Info));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                log.Report($"    external TCP probe failed: {ex.Message}");
                items.Add(new CheckItem("External TCP probe", "Unavailable", CheckStatus.Info));
            }
        }

        var dnsOk = false;
        try
        {
            ct.ThrowIfCancellationRequested();
            var resolve = Dns.GetHostAddressesAsync("www.microsoft.com");
            if (await Task.WhenAny(resolve, Task.Delay(3000, ct)).ConfigureAwait(false) == resolve)
            {
                try { dnsOk = (await resolve.ConfigureAwait(false)).Length > 0; }
                catch { dnsOk = false; }
            }
            else
            {
                // Observe a later DNS fault so it cannot become unobserved.
                _ = resolve.ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            ct.ThrowIfCancellationRequested();
            var dnsStatus = dnsOk
                ? CheckStatus.Ok
                : externalConnectivityConfirmed ? CheckStatus.Warning : CheckStatus.Info;
            items.Add(new CheckItem("DNS resolution", dnsOk ? "OK" : "Failed", dnsStatus));
            if (dnsStatus == CheckStatus.Warning && worst < CheckStatus.Warning)
                worst = CheckStatus.Warning;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log.Report($"    DNS test failed: {ex.Message}");
            items.Add(new CheckItem("DNS resolution", "Unavailable", CheckStatus.Info));
        }

        var recommendedRepairs = NetworkRepairPolicy.GetRecommendedRepairs(
            externalConnectivityConfirmed, dnsOk);

        return new CheckResult
        {
            Category = Category,
            Status = worst,
            Summary = worst switch
            {
                CheckStatus.Problem => "No usable network adapter detected.",
                CheckStatus.Warning => "External connectivity works, but DNS needs attention.",
                _ when externalConnectivityConfirmed && dnsOk => "Network is healthy.",
                _ => "Network detected; external reachability could not be confirmed."
            },
            Items = items,
            RecommendedRepairs = recommendedRepairs
        };
    }

    private static async Task<bool> CanReachExternalTcpAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(IPAddress.Parse("1.1.1.1"), 443, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>A real, usable connection: it has a default gateway or a routable
    /// IP and is not one of Windows' WFP/QoS filter pseudo-adapters.</summary>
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
            var gateway = p.GatewayAddresses.Any(g => g.Address is { } a && !a.ToString().StartsWith("0."));
            var routableIp = p.UnicastAddresses.Any(u =>
                u.Address.AddressFamily == AddressFamily.InterNetwork
                && !u.Address.ToString().StartsWith("169.254."));
            return gateway || routableIp;
        }
        catch { return false; }
    }
}

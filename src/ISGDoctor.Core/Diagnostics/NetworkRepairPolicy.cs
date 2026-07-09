using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Diagnostics;

/// <summary>
/// Keeps automatic network repairs deliberately conservative. A failed probe to
/// one public endpoint is not evidence that the local Winsock catalog is broken.
/// DNS is the only automatic repair candidate, and only when a direct external
/// TCP connection has already succeeded.
/// </summary>
public static class NetworkRepairPolicy
{
    public static IReadOnlyList<string> GetRecommendedRepairs(
        bool externalConnectivityConfirmed,
        bool dnsResolved)
    {
        if (externalConnectivityConfirmed && !dnsResolved)
            return new[] { RepairIds.FlushDns };

        return Array.Empty<string>();
    }
}

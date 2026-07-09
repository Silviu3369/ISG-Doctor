using ISGDoctor.Core.Diagnostics;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Tests;

public class NetworkRepairPolicyTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Inconclusive_or_healthy_networks_never_get_automatic_repairs(
        bool externalConnectivityConfirmed,
        bool dnsResolved)
    {
        var repairs = NetworkRepairPolicy.GetRecommendedRepairs(externalConnectivityConfirmed, dnsResolved);

        Assert.Empty(repairs);
        Assert.DoesNotContain(RepairIds.ResetWinsock, repairs);
    }

    [Fact]
    public void Confirmed_connectivity_with_failed_dns_recommends_only_dns_flush()
    {
        var repairs = NetworkRepairPolicy.GetRecommendedRepairs(
            externalConnectivityConfirmed: true,
            dnsResolved: false);

        Assert.Equal(new[] { RepairIds.FlushDns }, repairs);
        Assert.DoesNotContain(RepairIds.ResetWinsock, repairs);
    }
}

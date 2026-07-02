using System.Text;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Checks;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Core.Tests;

/// <summary>
/// Regression tests for the DISM verdict parsing. The dangerous case: DISM's
/// "not repairable" output CONTAINS the substring "repairable", so branch order
/// decides whether a hopeless store gets misreported as one-click fixable.
/// </summary>
public class WindowsHealthCheckTests
{
    private sealed class FakeRunner(string output, int exitCode = 0) : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(string fileName, string arguments, CancellationToken ct)
            => Task.FromResult(new ProcessResult(exitCode, output));

        public Task<ProcessResult> RunAsync(string fileName, string arguments,
            IProgress<string>? onLine, CancellationToken ct, Encoding? encoding = null, int timeoutMs = 0)
            => Task.FromResult(new ProcessResult(exitCode, output));
    }

    private static readonly IProgress<string> NullLog = new Progress<string>(_ => { });

    private static async Task<CheckResult> RunWith(string dismOutput)
    {
        var check = new WindowsHealthCheck(new FakeRunner(dismOutput));
        return await check.RunAsync(NullLog, CancellationToken.None);
    }

    private static CheckItem StoreItem(CheckResult r)
        => r.Items.First(i => i.Label == "Component store");

    [Fact]
    public async Task Healthy_store_is_reported_clean()
    {
        var r = await RunWith("No component store corruption detected.\nThe operation completed successfully.");
        Assert.Equal("No corruption detected", StoreItem(r).Value);
        Assert.DoesNotContain(RepairIds.DismRestoreHealth, r.RecommendedRepairs);
    }

    [Fact]
    public async Task Repairable_corruption_recommends_RestoreHealth()
    {
        var r = await RunWith("The component store is repairable.\nThe operation completed successfully.");
        Assert.Equal("Corruption detected — repairable", StoreItem(r).Value);
        Assert.Contains(RepairIds.DismRestoreHealth, r.RecommendedRepairs);
    }

    [Fact]
    public async Task Not_repairable_is_never_reported_as_repairable()
    {
        // "not repairable" contains "repairable" — the branch-order bug this guards.
        var r = await RunWith("The component store is not repairable.\nThe operation completed successfully.");
        Assert.Equal("Corruption — not repairable online", StoreItem(r).Value);
        Assert.DoesNotContain(RepairIds.DismRestoreHealth, r.RecommendedRepairs);
    }

    [Fact]
    public async Task Timeout_degrades_to_warning_instead_of_lying()
    {
        var check = new WindowsHealthCheck(new FakeRunner("[partial]", exitCode: -2));
        var r = await check.RunAsync(NullLog, CancellationToken.None);
        Assert.Equal(CheckStatus.Warning, StoreItem(r).Status);
        Assert.Contains("timed out", StoreItem(r).Value, StringComparison.OrdinalIgnoreCase);
    }
}

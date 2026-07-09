using System.Text;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Checks;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Core.Tests;

/// <summary>
/// Regression tests for the WinSxS recommendation loop: DISM's "Component Store
/// Cleanup Recommended" flag stays "Yes" right after a successful cleanup (the
/// remaining packages sit in the 30-day update-uninstall grace window), so
/// parroting the flag produced a recommendation the user could never clear.
/// NOTE: these run the real temp-folder sizing on the host, but the assertions
/// only target the WinSxS item, which is driven entirely by the fake DISM output.
/// </summary>
public class CleanupCheckTests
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

    private static string DismOutput(string recommended, int packages, DateTime? lastCleanup) =>
        "Component Store (WinSxS) information:\n" +
        "Actual Size of Component Store : 10.71 GB\n" +
        (lastCleanup is null ? "" : $"Date of Last Cleanup : {lastCleanup:yyyy-MM-dd HH:mm:ss}\n") +
        $"Number of Reclaimable Packages : {packages}\n" +
        $"Component Store Cleanup Recommended : {recommended}\n" +
        "The operation completed successfully.\n";

    private static async Task<CheckResult> RunWith(string dismOutput)
    {
        var check = new CleanupCheck(new FakeRunner(dismOutput));
        return await check.RunAsync(NullLog, CancellationToken.None);
    }

    private static CheckItem WinSxSItem(CheckResult r)
        => r.Items.First(i => i.Label.Trim() == "WinSxS cleanup");

    [Fact]
    public async Task Sticky_flag_right_after_cleanup_is_not_re_recommended()
    {
        // The exact loop the user hit: cleanup ran an hour ago, 2 grace-period
        // packages left, DISM still says Yes.
        var r = await RunWith(DismOutput("Yes", packages: 2, lastCleanup: DateTime.Now.AddHours(-1)));
        Assert.Equal(CheckStatus.Ok, WinSxSItem(r).Status);
        Assert.Contains("Done recently", WinSxSItem(r).Value);
    }

    [Fact]
    public async Task Old_cleanup_with_flag_is_recommended()
    {
        var r = await RunWith(DismOutput("Yes", packages: 3, lastCleanup: DateTime.Now.AddDays(-45)));
        Assert.Equal(CheckStatus.Warning, WinSxSItem(r).Status);
        Assert.Contains(RepairIds.ComponentCleanup, r.RecommendedRepairs);
    }

    [Fact]
    public async Task Big_backlog_is_recommended_even_if_cleaned_recently()
    {
        var r = await RunWith(DismOutput("Yes", packages: 25, lastCleanup: DateTime.Now.AddDays(-2)));
        Assert.Equal(CheckStatus.Warning, WinSxSItem(r).Status);
        Assert.Contains(RepairIds.ComponentCleanup, r.RecommendedRepairs);
    }

    [Fact]
    public async Task No_cleanup_date_with_flag_is_recommended()
    {
        var r = await RunWith(DismOutput("Yes", packages: 4, lastCleanup: null));
        Assert.Equal(CheckStatus.Warning, WinSxSItem(r).Status);
    }

    [Fact]
    public async Task Dism_saying_no_is_not_recommended()
    {
        var r = await RunWith(DismOutput("No", packages: 0, lastCleanup: DateTime.Now.AddDays(-100)));
        Assert.Equal(CheckStatus.Ok, WinSxSItem(r).Status);
        Assert.Equal("Not needed", WinSxSItem(r).Value);
    }
}

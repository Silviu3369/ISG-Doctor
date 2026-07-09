using System.Text;
using ISGDoctor.Diagnostics.Infrastructure;
using ISGDoctor.Diagnostics.Repairs;

namespace ISGDoctor.Core.Tests;

public class ResetUpdateCacheRepairTests
{
    private sealed class FakeRunner(Func<string, string, CancellationToken, ProcessResult> run) : IProcessRunner
    {
        public List<string> Calls { get; } = new();

        public Task<ProcessResult> RunAsync(string fileName, string arguments, CancellationToken ct)
            => RunAsync(fileName, arguments, null, ct);

        public Task<ProcessResult> RunAsync(
            string fileName,
            string arguments,
            IProgress<string>? onLine,
            CancellationToken ct,
            Encoding? encoding = null,
            int timeoutMs = 0)
        {
            Calls.Add($"{fileName} {arguments}");
            return Task.FromResult(run(fileName, arguments, ct));
        }
    }

    private static readonly IProgress<string> NullLog = new Progress<string>(_ => { });

    [Fact]
    public async Task Cancellation_after_stopping_services_still_restarts_both_services()
    {
        using var cts = new CancellationTokenSource();
        var runner = new FakeRunner((_, arguments, ct) =>
        {
            if (arguments.StartsWith("stop bits", StringComparison.OrdinalIgnoreCase))
            {
                cts.Cancel();
                throw new OperationCanceledException(ct);
            }

            return new ProcessResult(0, string.Empty);
        });
        var repair = new ResetUpdateCacheRepair(runner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repair.RunAsync(NullLog, cts.Token));

        Assert.Contains("net.exe start bits /y", runner.Calls);
        Assert.Contains("net.exe start wuauserv /y", runner.Calls);
    }

    [Fact]
    public async Task Failed_stop_does_not_clear_cache_and_reports_failure()
    {
        var runner = new FakeRunner((_, arguments, _) => arguments.StartsWith("stop wuauserv", StringComparison.OrdinalIgnoreCase)
            ? new ProcessResult(5, "Access denied")
            : new ProcessResult(0, string.Empty));
        var repair = new ResetUpdateCacheRepair(runner);

        var result = await repair.RunAsync(NullLog, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("could not be stopped", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("net.exe start wuauserv /y", runner.Calls);
        Assert.DoesNotContain(runner.Calls, call => call.StartsWith("net.exe stop bits", StringComparison.OrdinalIgnoreCase));
    }
}

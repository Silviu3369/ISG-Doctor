using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Diagnostics;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Tests;

public class DiagnosticRunnerTests
{
    // Invokes the handler synchronously so tests don't race the Progress<T> sync context.
    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }

    private sealed class FakeCheck(string category, int order, Func<CancellationToken, Task<CheckResult>> run)
        : IDiagnosticCheck
    {
        public string Category { get; } = category;
        public int Order { get; } = order;
        public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct) => run(ct);
    }

    private static CheckResult Ok(string cat) => new() { Category = cat, Status = CheckStatus.Ok };

    [Fact]
    public void Checks_are_ordered_by_Order()
    {
        var runner = new DiagnosticRunner(new IDiagnosticCheck[]
        {
            new FakeCheck("B", 20, _ => Task.FromResult(Ok("B"))),
            new FakeCheck("A", 10, _ => Task.FromResult(Ok("A"))),
        });

        Assert.Equal(new[] { "A", "B" }, runner.Checks.Select(c => c.Category));
    }

    [Fact]
    public async Task Runs_every_check_and_streams_results_in_order()
    {
        var runner = new DiagnosticRunner(new IDiagnosticCheck[]
        {
            new FakeCheck("B", 20, _ => Task.FromResult(Ok("B"))),
            new FakeCheck("A", 10, _ => Task.FromResult(Ok("A"))),
        });

        var results = new List<CheckResult>();
        await runner.RunAllAsync(
            new SyncProgress<CheckResult>(results.Add),
            new SyncProgress<string>(_ => { }),
            progress: null,
            CancellationToken.None);

        Assert.Equal(new[] { "A", "B" }, results.Select(r => r.Category));
    }

    [Fact]
    public async Task A_throwing_check_is_degraded_not_fatal()
    {
        var runner = new DiagnosticRunner(new IDiagnosticCheck[]
        {
            new FakeCheck("Bad", 10, _ => throw new InvalidOperationException("boom")),
            new FakeCheck("Good", 20, _ => Task.FromResult(Ok("Good"))),
        });

        var results = new List<CheckResult>();
        await runner.RunAllAsync(
            new SyncProgress<CheckResult>(results.Add),
            new SyncProgress<string>(_ => { }),
            progress: null,
            CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal(CheckStatus.Skipped, results[0].Status);   // surfaced, not thrown
        Assert.Equal("Good", results[1].Category);              // later checks still run
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var runner = new DiagnosticRunner(new IDiagnosticCheck[]
        {
            new FakeCheck("A", 10, _ => Task.FromResult(Ok("A"))),
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAllAsync(
            new SyncProgress<CheckResult>(_ => { }),
            new SyncProgress<string>(_ => { }),
            progress: null,
            cts.Token));
    }
}

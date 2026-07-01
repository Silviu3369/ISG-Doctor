using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Diagnostics;

/// <summary>
/// Runs all registered diagnostic checks in order, reporting each result and
/// each log line as it goes so the UI can stream them live. Pure orchestration:
/// no I/O of its own, fully cancellable, and resilient — a check that throws
/// despite the contract is caught and surfaced as a failed result rather than
/// aborting the run.
/// </summary>
public sealed class DiagnosticRunner
{
    private readonly IReadOnlyList<IDiagnosticCheck> _checks;

    public DiagnosticRunner(IEnumerable<IDiagnosticCheck> checks)
    {
        _checks = checks.OrderBy(c => c.Order).ToList();
    }

    public IReadOnlyList<IDiagnosticCheck> Checks => _checks;

    /// <summary>
    /// Executes every check. <paramref name="onResult"/> fires once per check as
    /// soon as it finishes; <paramref name="log"/> streams progress lines.
    /// </summary>
    public async Task RunAllAsync(
        IProgress<CheckResult> onResult,
        IProgress<string> log,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        log.Report($"=== ISG-Doctor scan started ({DateTime.Now:HH:mm:ss}) ===");
        for (int i = 0; i < _checks.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var check = _checks[i];
            log.Report($"[*] {check.Category} ...");

            CheckResult result;
            try
            {
                // Run on a background thread so a check's synchronous prelude (file
                // enumeration, WMI connect) can never touch the UI thread and freeze it.
                result = await Task.Run(() => check.RunAsync(log, ct), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                log.Report("[!] Scan cancelled.");
                throw;
            }
            catch (Exception ex)
            {
                // Contract says checks shouldn't throw; defend anyway.
                result = CheckResult.Failed(check.Category, ex.Message);
            }

            onResult.Report(result);
            log.Report($"[{Glyph(result.Status)}] {check.Category}: {result.Summary}");
            progress?.Report((double)(i + 1) / _checks.Count);
        }
        log.Report($"=== Scan complete ({DateTime.Now:HH:mm:ss}) ===");
    }

    private static string Glyph(CheckStatus s) => s switch
    {
        CheckStatus.Ok => "OK",
        CheckStatus.Problem => "!!",
        CheckStatus.Warning => "!",
        CheckStatus.Skipped => "-",
        _ => "i"
    };
}

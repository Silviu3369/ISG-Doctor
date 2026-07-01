using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Abstractions;

/// <summary>
/// A single read-only diagnostic category. Implementations live in the
/// Diagnostics layer; Core only knows this contract.
/// Contract: NEVER throw — return a degraded CheckResult on failure.
/// Always honor the CancellationToken and report progress lines via 'log'.
/// </summary>
public interface IDiagnosticCheck
{
    /// <summary>Display name, e.g. "System", "Disk", "Security".</summary>
    string Category { get; }

    /// <summary>Order in the sidebar / scan sequence (lower = earlier).</summary>
    int Order { get; }

    Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct);
}

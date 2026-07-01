using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Abstractions;

/// <summary>
/// An action that MODIFIES the system (e.g. DISM RestoreHealth, sfc /scannow,
/// clear temp). Deliberately separate from IDiagnosticCheck so the read path
/// and the write path can never be confused. Every repair must be explicitly
/// invoked by the user and requires confirmation in the UI.
/// </summary>
public interface IRepairAction
{
    string Id { get; }
    string Title { get; }
    string Description { get; }

    /// <summary>True if running this needs the process to be elevated.</summary>
    bool RequiresElevation { get; }

    Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct);
}

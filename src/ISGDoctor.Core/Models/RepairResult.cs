namespace ISGDoctor.Core.Models;

/// <summary>Outcome of a repair action. Repair actions MODIFY the system,
/// so they are kept in a separate type and flow from diagnostics.</summary>
public sealed class RepairResult
{
    public required string Action { get; init; }
    public bool Succeeded { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string? Output { get; init; }
}

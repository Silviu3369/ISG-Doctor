namespace ISGDoctor.Core.Models;

/// <summary>
/// The result of one diagnostic category. Always returned, never thrown:
/// a failure degrades to Status=Skipped/Problem with an explanatory message,
/// so one broken check never aborts the whole scan.
/// </summary>
public sealed class CheckResult
{
    public required string Category { get; init; }
    public CheckStatus Status { get; set; } = CheckStatus.Info;

    /// <summary>One-line human verdict for this category.</summary>
    public string Summary { get; set; } = string.Empty;

    public IReadOnlyList<CheckItem> Items { get; set; } = Array.Empty<CheckItem>();

    /// <summary>
    /// Repair action ids (see <see cref="RepairIds"/>) this check wants to suggest
    /// because it found something fixable. The UI surfaces these as "recommended"
    /// and the Auto-Fix flow runs them. Empty when nothing is wrong.
    /// </summary>
    public IReadOnlyList<string> RecommendedRepairs { get; set; } = Array.Empty<string>();

    /// <summary>Set when the check could not run as intended.</summary>
    public string? Error { get; set; }

    public static CheckResult Failed(string category, string error) => new()
    {
        Category = category,
        Status = CheckStatus.Skipped,
        Summary = "Could not run this check.",
        Error = error
    };
}

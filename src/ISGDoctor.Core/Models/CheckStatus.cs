namespace ISGDoctor.Core.Models;

/// <summary>
/// Outcome severity for a single check or one of its line items.
/// Ordered so the worst status of a set can be taken with Math.Max.
/// </summary>
public enum CheckStatus
{
    /// <summary>Could not be determined (e.g. needs elevation, hardware absent).</summary>
    Skipped = 0,
    Ok = 1,
    Info = 2,
    Warning = 3,
    Problem = 4
}

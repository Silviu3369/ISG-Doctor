using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Diagnostics;

/// <summary>
/// Turns a set of finished checks into a single 0–100 health figure for the
/// dashboard gauge. Pure and deterministic so it can be unit-tested without a UI.
/// Each problem hurts the score hard; each warning a little; skipped checks are
/// ignored (we couldn't measure them, so we don't punish for them).
/// </summary>
public static class HealthScore
{
    public static int Compute(IEnumerable<CheckResult> results)
    {
        int score = 100;
        foreach (var r in results)
        {
            score -= r.Status switch
            {
                CheckStatus.Problem => 22,
                CheckStatus.Warning => 8,
                _ => 0
            };
        }
        return Math.Clamp(score, 0, 100);
    }

    /// <summary>Short verdict word that matches the numeric band.</summary>
    public static string Verdict(int score) => score switch
    {
        >= 90 => "OPTIMAL",
        >= 75 => "HEALTHY",
        >= 50 => "DEGRADED",
        >= 25 => "AT RISK",
        _     => "CRITICAL"
    };
}

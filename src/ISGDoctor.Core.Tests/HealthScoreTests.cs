using ISGDoctor.Core.Diagnostics;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Core.Tests;

public class HealthScoreTests
{
    private static CheckResult Result(CheckStatus status) =>
        new() { Category = "X", Status = status };

    [Fact]
    public void Empty_set_is_perfect()
        => Assert.Equal(100, HealthScore.Compute(Array.Empty<CheckResult>()));

    [Fact]
    public void All_ok_stays_at_100()
        => Assert.Equal(100, HealthScore.Compute(new[] { Result(CheckStatus.Ok), Result(CheckStatus.Info) }));

    [Fact]
    public void One_warning_costs_8()
        => Assert.Equal(92, HealthScore.Compute(new[] { Result(CheckStatus.Warning) }));

    [Fact]
    public void One_problem_costs_22()
        => Assert.Equal(78, HealthScore.Compute(new[] { Result(CheckStatus.Problem) }));

    [Fact]
    public void Score_never_goes_below_zero()
    {
        var manyProblems = Enumerable.Range(0, 10).Select(_ => Result(CheckStatus.Problem)).ToArray();
        Assert.Equal(0, HealthScore.Compute(manyProblems));
    }

    [Theory]
    [InlineData(100, "OPTIMAL")]
    [InlineData(90, "OPTIMAL")]
    [InlineData(80, "HEALTHY")]
    [InlineData(60, "DEGRADED")]
    [InlineData(30, "AT RISK")]
    [InlineData(10, "CRITICAL")]
    public void Verdict_matches_band(int score, string expected)
        => Assert.Equal(expected, HealthScore.Verdict(score));
}

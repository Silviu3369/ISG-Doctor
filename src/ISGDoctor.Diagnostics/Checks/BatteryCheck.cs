using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Battery wear — design capacity vs. current full-charge capacity.
/// Skips cleanly on desktops (no battery classes present).</summary>
public sealed class BatteryCheck : IDiagnosticCheck
{
    public string Category => "Battery";
    public int Order => 70;

    public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            try
            {
                using var full = Wmi.First("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", @"root\wmi");
                using var stat = Wmi.First("SELECT DesignedCapacity FROM BatteryStaticData", @"root\wmi");

                if (full is null || stat is null)
                    return new CheckResult
                    {
                        Category = Category,
                        Status = CheckStatus.Info,
                        Summary = "No battery detected (desktop system).",
                        Items = new[] { new CheckItem("Battery", "Not present", CheckStatus.Info) }
                    };

                double designed = Wmi.U32(stat, "DesignedCapacity");
                double fullCap = Wmi.U32(full, "FullChargedCapacity");
                var items = new List<CheckItem>();
                var worst = CheckStatus.Ok;

                if (designed > 0 && fullCap > 0)
                {
                    var wear = (1 - fullCap / designed) * 100;
                    var st = wear >= 40 ? CheckStatus.Problem : wear >= 20 ? CheckStatus.Warning : CheckStatus.Ok;
                    worst = st;
                    items.Add(new("Design capacity", $"{designed / 1000:0.0} Wh", CheckStatus.Info));
                    items.Add(new("Full charge now", $"{fullCap / 1000:0.0} Wh", CheckStatus.Info));
                    items.Add(new("Wear level", $"{wear:0}%", st));
                }
                else items.Add(new("Battery", "Capacity not reported", CheckStatus.Skipped));

                return new CheckResult
                {
                    Category = Category,
                    Status = worst,
                    Summary = worst switch
                    {
                        CheckStatus.Problem => "Battery heavily worn — consider replacement.",
                        CheckStatus.Warning => "Some battery wear noted.",
                        _ => "Battery health is good."
                    },
                    Items = items
                };
            }
            catch (Exception ex) { return CheckResult.Failed(Category, ex.Message); }
        }, ct);
}

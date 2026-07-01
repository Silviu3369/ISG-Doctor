using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Devices reporting a Device-Manager error (the "yellow bang").</summary>
public sealed class DriversCheck : IDiagnosticCheck
{
    public string Category => "Devices";
    public int Order => 60;

    public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            try
            {
                var bad = Wmi.Select(
                    "SELECT Name,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0",
                    d => (Name: Wmi.Str(d, "Name"), Code: Wmi.U32(d, "ConfigManagerErrorCode")));
                var items = new List<CheckItem>();
                var worst = CheckStatus.Ok;
                int problems = 0;

                foreach (var d in bad)
                {
                    ct.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(d.Name)) continue;
                    items.Add(new(d.Name, $"Error {d.Code} — {CmCode(d.Code)}", CheckStatus.Warning));
                    worst = CheckStatus.Warning;
                    problems++;
                }

                if (items.Count == 0)
                    items.Add(new("All devices", "Reporting healthy", CheckStatus.Ok));

                return new CheckResult
                {
                    Category = Category,
                    Status = worst,
                    Summary = worst == CheckStatus.Warning
                        ? $"{problems} device(s) need attention."
                        : "No device problems.",
                    Items = items
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return CheckResult.Failed(Category, ex.Message); }
        }, ct);

    private static string CmCode(uint c) => c switch
    {
        1 => "not configured",
        10 => "cannot start",
        18 => "reinstall drivers",
        22 => "disabled",
        28 => "drivers not installed",
        31 => "driver failed to load",
        43 => "Windows stopped it (fault)",
        45 => "not connected",
        _ => "see Device Manager"
    };
}

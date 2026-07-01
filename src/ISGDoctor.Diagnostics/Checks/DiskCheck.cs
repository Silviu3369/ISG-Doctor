using System.IO;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>
/// Disk free space (per fixed volume) + physical drive health with real
/// <b>S.M.A.R.T.</b> data: temperature, power-on hours, SSD wear, uncorrected
/// read/write errors. The reliability counters are read through the PowerShell
/// Storage module (<c>Get-StorageReliabilityCounter</c>) — the same call the
/// reference Health-Check script uses. It is the reliable way to reach them;
/// System.Management's association traversal is fragile across process/threads.
/// </summary>
public sealed class DiskCheck : IDiagnosticCheck
{
    private readonly IProcessRunner _proc;
    public DiskCheck(IProcessRunner proc) => _proc = proc;

    public string Category => "Disk";
    public int Order => 30;

    // One line per physical disk: name;;media;;health;;temp;;tempMax;;poh;;wear;;uncorrectedErrors
    private const string Script =
        "Get-PhysicalDisk | ForEach-Object { $r = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; " +
        "('{0};;{1};;{2};;{3};;{4};;{5};;{6};;{7}' -f $_.FriendlyName,$_.MediaType,$_.HealthStatus," +
        "$r.Temperature,$r.TemperatureMax,$r.PowerOnHours,$r.Wear," +
        "([int64]$r.ReadErrorsUncorrected + [int64]$r.WriteErrorsUncorrected)) }";

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        var items = new List<CheckItem>();
        var worst = CheckStatus.Ok;
        bool lowSpace = false;
        void Bump(CheckStatus s) { if (s > worst) worst = s; }

        // --- free space (System.IO, no elevation needed) ---
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                ct.ThrowIfCancellationRequested();
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                var freePct = d.TotalSize > 0 ? d.TotalFreeSpace * 100d / d.TotalSize : 0;
                var st = freePct < 10 ? CheckStatus.Problem
                       : freePct < 20 ? CheckStatus.Warning
                       : CheckStatus.Ok;
                Bump(st);
                if (st >= CheckStatus.Warning) lowSpace = true;
                items.Add(new(d.Name.TrimEnd('\\'),
                    $"{d.TotalFreeSpace / 1073741824d:0.0} GB free of {d.TotalSize / 1073741824d:0.0} GB ({freePct:0}%)",
                    st));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.Report($"    free-space read failed: {ex.Message}"); }

        // --- physical health + S.M.A.R.T. via the PowerShell Storage module ---
        try
        {
            log.Report("    reading drive health + S.M.A.R.T. ...");
            var r = await _proc.RunAsync("powershell.exe",
                $"-NoProfile -NonInteractive -Command \"{Script}\"", null, ct, null, 25000).ConfigureAwait(false);

            foreach (var line in r.Output.Split('\n'))
            {
                var raw = line.Trim();
                if (raw.Length == 0 || !raw.Contains(";;")) continue;
                var f = raw.Split(new[] { ";;" }, StringSplitOptions.None);
                if (f.Length < 8) continue;

                var name = f[0].Trim();
                var media = string.IsNullOrWhiteSpace(f[1]) ? "disk" : f[1].Trim();
                var health = f[2].Trim();
                var hSt = health.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ? CheckStatus.Ok
                        : health.Equals("Warning", StringComparison.OrdinalIgnoreCase) ? CheckStatus.Warning
                        : string.IsNullOrWhiteSpace(health) ? CheckStatus.Info
                        : CheckStatus.Problem;
                Bump(hSt);
                items.Add(new($"Drive: {name} ({media})", string.IsNullOrWhiteSpace(health) ? "—" : health, hSt));

                int.TryParse(f[3], out var temp);
                int.TryParse(f[4], out var tempMax);
                long.TryParse(f[5], out var poh);
                int.TryParse(f[6], out var wear);
                long.TryParse(f[7], out var errs);
                bool any = false;

                if (temp > 0)
                {
                    var tSt = temp >= 70 ? CheckStatus.Problem : temp >= 60 ? CheckStatus.Warning : CheckStatus.Ok;
                    Bump(tSt);
                    items.Add(new("  temperature", tempMax > 0 ? $"{temp}°C (max {tempMax}°C)" : $"{temp}°C", tSt));
                    any = true;
                }
                if (poh > 0)
                {
                    items.Add(new("  power-on hours", $"{poh:n0} h (~{poh / 8760d:0.0} yr)", CheckStatus.Info));
                    any = true;
                }
                if (media.Equals("SSD", StringComparison.OrdinalIgnoreCase) && (temp > 0 || wear > 0))
                {
                    var wSt = wear >= 80 ? CheckStatus.Problem : wear >= 50 ? CheckStatus.Warning : CheckStatus.Ok;
                    Bump(wSt);
                    items.Add(new("  SSD wear", $"{wear}% used", wSt));
                    any = true;
                }
                if (errs > 0)
                {
                    Bump(CheckStatus.Problem);
                    items.Add(new("  uncorrected errors", $"{errs} total — back up now", CheckStatus.Problem));
                    log.Report($"    [!!] {name}: uncorrected S.M.A.R.T. errors — drive may be failing");
                    any = true;
                }
                if (!any)
                    items.Add(new("  S.M.A.R.T.", "drive reports only basic health", CheckStatus.Info));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.Report($"    drive health unavailable: {ex.Message}"); }

        if (items.Count == 0)
            return CheckResult.Failed(Category, "No fixed drives or storage data found.");

        var recommend = lowSpace
            ? new[] { RepairIds.ClearTemp, RepairIds.ComponentCleanup }
            : Array.Empty<string>();

        return new CheckResult
        {
            Category = Category,
            Status = worst,
            Summary = worst switch
            {
                CheckStatus.Problem => "A disk needs attention — see SMART details.",
                CheckStatus.Warning => "Low free space, heat, or a drive warning.",
                _ => "Disks healthy with adequate space."
            },
            Items = items,
            RecommendedRepairs = recommend
        };
    }
}

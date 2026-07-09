using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>
/// Windows servicing health: component-store integrity via DISM <c>/CheckHealth</c>
/// (read-only — it only reads the corruption flag, it never writes) plus a
/// pending-reboot probe. When the store is dirty it flags the SFC/DISM repairs so
/// the Auto-Fix flow can offer the real fix.
/// </summary>
public sealed class WindowsHealthCheck : IDiagnosticCheck
{
    private readonly IProcessRunner _proc;
    public WindowsHealthCheck(IProcessRunner proc) => _proc = proc;

    public string Category => "Windows";
    public int Order => 20;

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        var items = new List<CheckItem>();
        var worst = CheckStatus.Ok;
        var recommend = new List<string>();

        // --- component store integrity (fast, read-only) ---
        try
        {
            log.Report("    querying component store (DISM /CheckHealth)...");
            var r = await _proc.RunAsync("dism.exe", "/Online /Cleanup-Image /CheckHealth", null, ct, null, 30000)
                               .ConfigureAwait(false);
            var o = r.Output.ToLowerInvariant();

            if (r.ExitCode == -2)
            {
                items.Add(new("Component store", "Check timed out (reboot pending?)", CheckStatus.Warning));
                if (worst < CheckStatus.Warning) worst = CheckStatus.Warning;
                log.Report("    DISM CheckHealth timed out — skipped");
            }
            else if (o.Contains("no component store corruption"))
            {
                items.Add(new("Component store", "No corruption detected", CheckStatus.Ok));
            }
            // "not repairable" contains the substring "repairable", so the negative
            // verdict MUST be tested first or it would be misreported as fixable.
            else if (o.Contains("not repairable") || o.Contains("cannot be repaired"))
            {
                items.Add(new("Component store", "Corruption — not repairable online", CheckStatus.Problem));
                worst = CheckStatus.Problem;
                recommend.Add(RepairIds.SfcScanNow);
            }
            else if (o.Contains("repairable"))
            {
                items.Add(new("Component store", "Corruption detected — repairable", CheckStatus.Problem));
                worst = CheckStatus.Problem;
                recommend.Add(RepairIds.DismRestoreHealth);
                recommend.Add(RepairIds.SfcScanNow);
                log.Report("    [!] component store is repairable — RestoreHealth recommended");
            }
            else
            {
                items.Add(new("Component store",
                    r.ExitCode == 0 ? "Healthy" : $"DISM exit {r.ExitCode}",
                    r.ExitCode == 0 ? CheckStatus.Ok : CheckStatus.Warning));
                if (r.ExitCode != 0 && worst < CheckStatus.Warning) worst = CheckStatus.Warning;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            items.Add(new("Component store", "Could not query (needs admin)", CheckStatus.Skipped));
            log.Report($"    DISM unavailable: {ex.Message}");
        }

        // --- pending reboot (registry, via StdRegProv) ---
        try
        {
            bool updatePending = Wmi.IsUpdateRebootPending();

            items.Add(new("Pending reboot",
                updatePending ? "Yes — restart to finish updates" : "No",
                updatePending ? CheckStatus.Warning : CheckStatus.Ok));
            if (updatePending && worst < CheckStatus.Warning) worst = CheckStatus.Warning;

            // Info only: installers/Office queue file cleanups for the next boot
            // almost permanently — never a reason to warn or tell the user to reboot.
            if (!updatePending && Wmi.HasPendingFileRenames())
                items.Add(new("File cleanup queued", "Yes (installer housekeeping — harmless)", CheckStatus.Info));
        }
        catch { /* best effort */ }

        // --- last installed update (best effort: InstalledOn over WMI can be blank) ---
        try
        {
            DateTime? last = null;
            string lastId = "";
            foreach (var hf in Wmi.Select("SELECT HotFixID,InstalledOn FROM Win32_QuickFixEngineering",
                         o => (Id: Wmi.Str(o, "HotFixID"), On: Wmi.Str(o, "InstalledOn"))))
            {
                if (string.IsNullOrWhiteSpace(hf.On)) continue;
                if (DateTime.TryParse(hf.On, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var dt)
                    || DateTime.TryParse(hf.On, out dt))
                    if (last is null || dt > last) { last = dt; lastId = hf.Id; }
            }
            if (last is not null)
            {
                var days = (DateTime.Now - last.Value).Days;
                var uSt = days > 45 ? CheckStatus.Warning : CheckStatus.Ok;
                if (uSt > worst) worst = uSt;
                var label = string.IsNullOrWhiteSpace(lastId) ? "" : lastId + " — ";
                items.Add(new("Last update", $"{label}{last.Value:yyyy-MM-dd} ({days}d ago)", uSt));
            }
        }
        catch { /* best effort */ }

        return new CheckResult
        {
            Category = Category,
            Status = worst,
            Summary = worst switch
            {
                CheckStatus.Problem => "System file integrity needs repair.",
                CheckStatus.Warning => "Healthy, with a pending action.",
                _ => "Windows servicing is healthy."
            },
            Items = items,
            RecommendedRepairs = recommend
        };
    }
}

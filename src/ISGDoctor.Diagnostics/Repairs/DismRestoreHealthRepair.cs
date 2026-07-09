using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>The real fix for component-store corruption:
/// <c>dism /Online /Cleanup-Image /RestoreHealth</c> repairs Windows from Windows Update.</summary>
public sealed class DismRestoreHealthRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public DismRestoreHealthRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.DismRestoreHealth;
    public string Title => "DISM RestoreHealth";
    public string Description =>
        "Repairs the Windows component store using Windows Update as the source. " +
        "Fixes most \"corrupted system files\" problems. Can take several minutes.";
    public bool RequiresElevation => true;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        if (Wmi.IsUpdateRebootPending())
        {
            log.Report("    [!] reboot pending — DISM RestoreHealth deferred");
            return new RepairResult
            {
                Action = Title,
                Succeeded = false,
                Summary = "Restart Windows first. A reboot is pending, so online servicing cannot " +
                          "finalise — running RestoreHealth now would stall."
            };
        }

        log.Report("    dism /Online /Cleanup-Image /RestoreHealth");
        var r = await _proc.RunAsync("dism.exe", "/Online /Cleanup-Image /RestoreHealth", log, ct)
                           .ConfigureAwait(false);
        var ok = r.ExitCode == 0 && r.Output.ToLowerInvariant().Contains("completed successfully");
        return new RepairResult
        {
            Action = Title,
            Succeeded = ok,
            Summary = ok ? "Component store repaired successfully."
                         : $"DISM exited {r.ExitCode}. Review the log output.",
            Output = r.Output
        };
    }
}

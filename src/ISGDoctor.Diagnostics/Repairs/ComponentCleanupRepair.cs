using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Reclaims disk space by removing superseded WinSxS components:
/// <c>dism /Online /Cleanup-Image /StartComponentCleanup</c>. Safe, but can be slow.</summary>
public sealed class ComponentCleanupRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public ComponentCleanupRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.ComponentCleanup;
    public string Title => "WinSxS Cleanup";
    public string Description =>
        "Removes superseded component versions from the WinSxS store to reclaim disk space. " +
        "Safe; can take a few minutes.";
    public bool RequiresElevation => true;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        if (Wmi.IsUpdateRebootPending())
        {
            log.Report("    [!] reboot pending — DISM cleanup deferred");
            return new RepairResult
            {
                Action = Title,
                Succeeded = false,
                Summary = "Restart Windows first. A reboot is pending, so DISM cannot finalise the " +
                          "component cleanup — running it now would stall and the issue would persist."
            };
        }

        log.Report("    dism /Online /Cleanup-Image /StartComponentCleanup");
        var r = await _proc.RunAsync("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", log, ct)
                           .ConfigureAwait(false);
        var ok = r.ExitCode == 0 && r.Output.ToLowerInvariant().Contains("completed successfully");
        return new RepairResult
        {
            Action = Title,
            Succeeded = ok,
            Summary = ok ? "Component store cleaned up." : $"DISM exited {r.ExitCode}.",
            Output = r.Output
        };
    }
}

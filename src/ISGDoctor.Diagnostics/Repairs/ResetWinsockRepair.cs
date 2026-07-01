using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Resets the Windows socket catalog: <c>netsh winsock reset</c>.
/// Fixes many "connected but no internet" faults left by misbehaving LSPs/VPNs.
/// Requires a reboot to take full effect.</summary>
public sealed class ResetWinsockRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public ResetWinsockRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.ResetWinsock;
    public string Title => "Reset Winsock";
    public string Description =>
        "Resets the network socket catalog to defaults. Fixes many \"connected but no " +
        "internet\" problems. A reboot is required afterwards.";
    public bool RequiresElevation => true;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        log.Report("    netsh winsock reset");
        var r = await _proc.RunAsync("netsh.exe", "winsock reset", log, ct).ConfigureAwait(false);
        var ok = r.ExitCode == 0;
        return new RepairResult
        {
            Action = Title,
            Succeeded = ok,
            Summary = ok ? "Winsock catalog reset — reboot to finish." : $"netsh exited {r.ExitCode}.",
            Output = r.Output
        };
    }
}

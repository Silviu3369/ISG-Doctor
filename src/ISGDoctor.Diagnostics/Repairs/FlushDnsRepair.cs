using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Clears the DNS resolver cache: <c>ipconfig /flushdns</c>.
/// Fixes stale or bad name lookups (sites that "won't load" but ping by IP).</summary>
public sealed class FlushDnsRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public FlushDnsRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.FlushDns;
    public string Title => "Flush DNS Cache";
    public string Description =>
        "Clears the DNS resolver cache. Fixes stale name lookups — pages that won't " +
        "load even though the connection is fine.";
    public bool RequiresElevation => false;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        log.Report("    ipconfig /flushdns");
        var r = await _proc.RunAsync("ipconfig.exe", "/flushdns", log, ct).ConfigureAwait(false);
        var ok = r.ExitCode == 0;
        return new RepairResult
        {
            Action = Title,
            Succeeded = ok,
            Summary = ok ? "DNS resolver cache flushed." : $"ipconfig exited {r.ExitCode}.",
            Output = r.Output
        };
    }
}

using System.Text;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Scans protected system files and restores corrupted ones from cache:
/// <c>sfc /scannow</c>. Best run after RestoreHealth (which fixes the cache itself).</summary>
public sealed class SfcScanNowRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public SfcScanNowRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.SfcScanNow;
    public string Title => "SFC ScanNow";
    public string Description =>
        "Scans every protected system file and replaces corrupted ones from a cached copy. " +
        "For best results, run it after DISM RestoreHealth.";
    public bool RequiresElevation => true;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        log.Report("    sfc /scannow");
        // sfc emits UTF-16; decode it correctly so the verdict text is clean.
        var r = await _proc.RunAsync("sfc.exe", "/scannow", log, ct, Encoding.Unicode)
                           .ConfigureAwait(false);
        var o = r.Output.ToLowerInvariant();
        var ok = r.ExitCode == 0;
        var summary =
            o.Contains("did not find any integrity violations") ? "No integrity violations found." :
            o.Contains("successfully repaired")                 ? "Corrupt files were repaired." :
            o.Contains("unable to fix")                         ? "Found problems it could not fix — run DISM RestoreHealth first." :
            ok                                                  ? "Scan completed." :
                                                                  $"SFC exited {r.ExitCode}.";
        return new RepairResult { Action = Title, Succeeded = ok, Summary = summary, Output = r.Output };
    }
}

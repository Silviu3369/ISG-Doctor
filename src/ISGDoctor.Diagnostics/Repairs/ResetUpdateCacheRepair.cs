using System.IO;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Fixes stuck or failing Windows Update by clearing its download cache:
/// stop wuauserv + bits, empty SoftwareDistribution\Download, start them again.</summary>
public sealed class ResetUpdateCacheRepair : IRepairAction
{
    private readonly IProcessRunner _proc;
    public ResetUpdateCacheRepair(IProcessRunner proc) => _proc = proc;

    public string Id => RepairIds.ResetUpdateCache;
    public string Title => "Reset Update Cache";
    public string Description =>
        "Stops the Windows Update services, clears the cached downloads, and restarts " +
        "them. Fixes updates that are stuck downloading or repeatedly failing.";
    public bool RequiresElevation => true;

    public async Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        await Net("stop", "wuauserv", log, ct).ConfigureAwait(false);
        await Net("stop", "bits", log, ct).ConfigureAwait(false);

        long freed = 0;
        var download = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "SoftwareDistribution", "Download");
        try
        {
            if (Directory.Exists(download))
            {
                log.Report($"    clearing {download}");
                foreach (var f in Directory.EnumerateFiles(download, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    try { freed += new FileInfo(f).Length; File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                    catch { /* in use */ }
                }
                foreach (var d in Directory.EnumerateDirectories(download).Reverse())
                    try { Directory.Delete(d, recursive: true); } catch { }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.Report($"    cache clear partial: {ex.Message}"); }

        // bring services back regardless of how the clear went
        await Net("start", "bits", log, ct).ConfigureAwait(false);
        var last = await Net("start", "wuauserv", log, ct).ConfigureAwait(false);

        var ok = last.ExitCode == 0;
        return new RepairResult
        {
            Action = Title,
            Succeeded = ok,
            Summary = ok
                ? $"Update cache cleared ({freed / 1048576d:0} MB) and services restarted."
                : "Cache cleared, but a service did not restart cleanly — reboot and retry."
        };
    }

    private Task<ProcessResult> Net(string verb, string service, IProgress<string> log, CancellationToken ct)
    {
        log.Report($"    net {verb} {service}");
        return _proc.RunAsync("net.exe", $"{verb} {service} /y", log, ct);
    }
}

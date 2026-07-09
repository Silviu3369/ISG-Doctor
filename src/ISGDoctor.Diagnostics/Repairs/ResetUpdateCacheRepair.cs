using System.IO;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Fixes stuck or failing Windows Update by clearing its download cache:
/// stop wuauserv + bits, empty SoftwareDistribution\Download, then restore both
/// services even if the operation is cancelled or fails.</summary>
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
        var freed = 0L;
        var updateStopAttempted = false;
        var bitsStopAttempted = false;
        var cancelled = false;
        string? failure = null;
        var restartFailures = new List<string>();

        try
        {
            updateStopAttempted = true;
            var updateStop = await NetAsync("stop", "wuauserv", log, ct).ConfigureAwait(false);
            if (updateStop.ExitCode != 0)
            {
                failure = "Windows Update could not be stopped; cache was not changed.";
            }
            else
            {
                bitsStopAttempted = true;
                var bitsStop = await NetAsync("stop", "bits", log, ct).ConfigureAwait(false);
                if (bitsStop.ExitCode != 0)
                {
                    failure = "BITS could not be stopped; cache was not changed.";
                }
                else
                {
                    var download = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        "SoftwareDistribution", "Download");
                    if (Directory.Exists(download))
                    {
                        log.Report($"    clearing {download}");
                        foreach (var file in Directory.EnumerateFiles(download, "*", SearchOption.AllDirectories))
                        {
                            ct.ThrowIfCancellationRequested();
                            try
                            {
                                freed += new FileInfo(file).Length;
                                File.SetAttributes(file, FileAttributes.Normal);
                                File.Delete(file);
                            }
                            catch { /* file in use or access denied */ }
                        }

                        foreach (var directory in Directory.EnumerateDirectories(download).Reverse())
                            try { Directory.Delete(directory, recursive: true); } catch { /* best effort */ }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            failure = $"Cache reset failed: {ex.Message}";
            log.Report($"    cache reset failed: {ex.Message}");
        }
        finally
        {
            // Cancellation can arrive immediately after either stop command. Use a
            // fresh, bounded token so a user cancellation can never strand update
            // services in a stopped state.
            if (bitsStopAttempted && !await StartServiceSafelyAsync("bits", log).ConfigureAwait(false))
                restartFailures.Add("BITS");
            if (updateStopAttempted && !await StartServiceSafelyAsync("wuauserv", log).ConfigureAwait(false))
                restartFailures.Add("Windows Update");
        }

        if (cancelled)
            throw new OperationCanceledException(ct);

        if (failure is not null)
            return new RepairResult { Action = Title, Succeeded = false, Summary = failure };

        if (restartFailures.Count > 0)
        {
            return new RepairResult
            {
                Action = Title,
                Succeeded = false,
                Summary = $"Cache was cleared, but {string.Join(" and ", restartFailures)} did not restart cleanly. Reboot and retry."
            };
        }

        return new RepairResult
        {
            Action = Title,
            Succeeded = true,
            Summary = $"Update cache cleared ({freed / 1048576d:0} MB) and services restarted."
        };
    }

    private Task<ProcessResult> NetAsync(string verb, string service, IProgress<string> log, CancellationToken ct)
    {
        log.Report($"    net {verb} {service}");
        return _proc.RunAsync("net.exe", $"{verb} {service} /y", log, ct);
    }

    private async Task<bool> StartServiceSafelyAsync(string service, IProgress<string> log)
    {
        try
        {
            log.Report($"    net start {service}");
            var result = await _proc.RunAsync(
                "net.exe", $"start {service} /y", log, CancellationToken.None, null, timeoutMs: 30000)
                .ConfigureAwait(false);
            if (result.ExitCode == 0) return true;

            log.Report($"    {service} did not restart (net exit {result.ExitCode})");
            return false;
        }
        catch (Exception ex)
        {
            log.Report($"    {service} restart failed: {ex.Message}");
            return false;
        }
    }
}

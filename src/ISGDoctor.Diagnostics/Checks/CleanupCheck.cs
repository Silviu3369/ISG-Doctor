using System.IO;
using System.Runtime.InteropServices;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Reclaimable space: temp folders, Windows Update cache, Recycle Bin, and
/// a DISM WinSxS analysis that says whether a component cleanup is actually worth
/// running. Read-only — the matching repairs are what delete, and only on confirm.</summary>
public sealed class CleanupCheck : IDiagnosticCheck
{
    private readonly IProcessRunner _proc;
    public CleanupCheck(IProcessRunner proc) => _proc = proc;

    public string Category => "Cleanup";
    public int Order => 90;

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        var items = new List<CheckItem>();
        var recommend = new List<string>();

        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        long tempUser = DirSize(Path.GetTempPath(), ct);
        long tempWin = DirSize(Path.Combine(win, "Temp"), ct);
        long swDist = DirSize(Path.Combine(win, "SoftwareDistribution", "Download"), ct);
        long recycle = RecycleBinSize();

        long totalBytes = tempUser + tempWin + swDist + recycle;
        var gb = totalBytes / 1073741824d;
        var worst = gb >= 2 ? CheckStatus.Warning : CheckStatus.Ok;
        if (worst == CheckStatus.Warning)
        {
            recommend.Add(RepairIds.ClearTemp);
            if (gb >= 5) recommend.Add(RepairIds.ComponentCleanup);
        }

        items.Add(new("Reclaimable (total)", $"{totalBytes / 1048576d:0} MB", worst));
        items.Add(new("  User temp", $"{tempUser / 1048576d:0} MB", CheckStatus.Info));
        items.Add(new("  Windows temp", $"{tempWin / 1048576d:0} MB", CheckStatus.Info));
        items.Add(new("  Update cache", $"{swDist / 1048576d:0} MB", CheckStatus.Info));
        items.Add(new("  Recycle Bin", $"{recycle / 1048576d:0} MB", CheckStatus.Info));

        // WinSxS analysis — does the component store actually need cleaning?
        try
        {
            ct.ThrowIfCancellationRequested();

            // DISM servicing stalls indefinitely while a reboot is pending — don't even
            // try; tell the user to restart (this is also why a WinSxS repair wouldn't
            // take effect until they do).
            if (Wmi.IsUpdateRebootPending())
            {
                items.Add(new("  WinSxS analysis", "skipped — restart Windows first", CheckStatus.Info));
                log.Report("    WinSxS analysis skipped — reboot pending");
                return new CheckResult
                {
                    Category = Category,
                    Status = worst,
                    Summary = worst == CheckStatus.Warning ? "Reclaimable space worth cleaning." : "Little to clean up.",
                    Items = items,
                    RecommendedRepairs = recommend
                };
            }

            log.Report("    analyzing WinSxS component store (DISM)...");
            var r = await _proc.RunAsync("dism.exe", "/Online /Cleanup-Image /AnalyzeComponentStore",
                                         null, ct, null, 45000).ConfigureAwait(false);

            if (r.ExitCode == -2)
            {
                items.Add(new("  WinSxS analysis", "timed out (try after a reboot)", CheckStatus.Info));
                log.Report("    WinSxS analysis timed out — skipped");
            }
            else
            {
                var sizeLine = ExtractValue(r.Output, "Actual Size of Component Store");
                if (sizeLine is not null) items.Add(new("  WinSxS size", sizeLine, CheckStatus.Info));

                var rec = ExtractValue(r.Output, "Component Store Cleanup Recommended");
                bool dismSaysYes = rec is not null && rec.Contains("Yes", StringComparison.OrdinalIgnoreCase);

                // DISM's "Recommended" flag is sticky: right after a successful
                // StartComponentCleanup it can still say Yes, because the few
                // remaining superseded packages sit in the 30-day update-uninstall
                // grace window that cleanup deliberately cannot touch (measured on
                // this project's machine: cleanup at 21:07, 2 packages left, flag
                // still Yes). Parroting the flag makes the recommendation a loop
                // the user can never clear — so only recommend when a cleanup can
                // actually reclaim something: no recent cleanup, or a big backlog.
                _ = int.TryParse(ExtractValue(r.Output, "Number of Reclaimable Packages"), out var reclaimablePkgs);
                DateTime? lastCleanup = null;
                if (DateTime.TryParse(ExtractValue(r.Output, "Date of Last Cleanup"), out var lc)) lastCleanup = lc;
                bool cleanedRecently = lastCleanup is not null && (DateTime.Now - lastCleanup.Value).TotalDays < 30;

                if (dismSaysYes && (!cleanedRecently || reclaimablePkgs >= 10))
                {
                    items.Add(new("  WinSxS cleanup", "Recommended", CheckStatus.Warning));
                    if (worst < CheckStatus.Warning) worst = CheckStatus.Warning;
                    if (!recommend.Contains(RepairIds.ComponentCleanup)) recommend.Add(RepairIds.ComponentCleanup);
                }
                else if (dismSaysYes)
                {
                    items.Add(new("  WinSxS cleanup",
                        $"Done recently ({lastCleanup:yyyy-MM-dd}) — {reclaimablePkgs} package(s) held for update-uninstall safety",
                        CheckStatus.Ok));
                }
                else if (rec is not null)
                {
                    items.Add(new("  WinSxS cleanup", "Not needed", CheckStatus.Ok));
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.Report($"    WinSxS analyze unavailable: {ex.Message}"); }

        return new CheckResult
        {
            Category = Category,
            Status = worst,
            Summary = worst == CheckStatus.Warning ? "Reclaimable space worth cleaning." : "Little to clean up.",
            Items = items,
            RecommendedRepairs = recommend
        };
    }

    /// <summary>Returns the text after the ':' on the first line containing <paramref name="label"/>.</summary>
    private static string? ExtractValue(string text, string label)
    {
        foreach (var line in text.Split('\n'))
        {
            if (line.IndexOf(label, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var i = line.IndexOf(':');
            return i >= 0 ? line[(i + 1)..].Trim() : line.Trim();
        }
        return null;
    }

    private static long DirSize(string path, CancellationToken ct)
    {
        long total = 0;
        try
        {
            if (!Directory.Exists(path)) return 0;
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                try { total += new FileInfo(f).Length; } catch { /* locked / inaccessible */ }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* enumeration blew up partway; return what we have */ }
        return total;
    }

    // ----- Recycle Bin size across all drives (no Shell COM needed) -----
    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    private static long RecycleBinSize()
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            return SHQueryRecycleBin(null, ref info) == 0 ? info.i64Size : 0; // 0 == S_OK
        }
        catch { return 0; }
    }
}

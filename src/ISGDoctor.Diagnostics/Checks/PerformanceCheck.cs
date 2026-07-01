using System.Diagnostics;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Live load: memory pressure, the heaviest processes, and the startup
/// footprint (a bloated startup is the most common "my PC is slow" cause).</summary>
public sealed class PerformanceCheck : IDiagnosticCheck
{
    public string Category => "Performance";
    public int Order => 40;

    public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            var items = new List<CheckItem>();
            var worst = CheckStatus.Ok;

            // memory pressure
            try
            {
                using var os = Wmi.First("SELECT FreePhysicalMemory,TotalVisibleMemorySize FROM Win32_OperatingSystem");
                if (os is not null)
                {
                    double totalKb = Wmi.U64(os, "TotalVisibleMemorySize");
                    double freeKb = Wmi.U64(os, "FreePhysicalMemory");
                    if (totalKb > 0)
                    {
                        var usedPct = (totalKb - freeKb) / totalKb * 100;
                        var st = usedPct >= 90 ? CheckStatus.Warning : CheckStatus.Ok;
                        if (st > worst) worst = st;
                        items.Add(new("Memory in use",
                            $"{usedPct:0}% ({(totalKb - freeKb) / 1048576d:0.0} / {totalKb / 1048576d:0.0} GB)", st));
                    }
                }
            }
            catch (Exception ex) { log.Report($"    memory read failed: {ex.Message}"); }

            // heaviest processes by working set
            try
            {
                ct.ThrowIfCancellationRequested();
                var top = Process.GetProcesses()
                    .Select(p => { try { return (p.ProcessName, p.WorkingSet64); } catch { return (p.ProcessName, 0L); } })
                    .OrderByDescending(t => t.Item2).Take(3).ToList();
                foreach (var (name, ws) in top)
                    items.Add(new($"  {name}", $"{ws / 1048576d:0} MB", CheckStatus.Info));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { log.Report($"    process list failed: {ex.Message}"); }

            // startup footprint (count + the actual program names)
            try
            {
                var startup = Wmi.Select("SELECT Name,Location FROM Win32_StartupCommand",
                        s => (Name: Wmi.Str(s, "Name"), Loc: Wmi.Str(s, "Location")))
                    .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                    .ToList();
                var st = startup.Count > 15 ? CheckStatus.Warning : CheckStatus.Ok;
                if (st > worst) worst = st;
                items.Add(new("Startup programs", startup.Count.ToString(), st));
                foreach (var s in startup.Take(8))
                    items.Add(new("  " + s.Name, ShortLoc(s.Loc), CheckStatus.Info));
            }
            catch (Exception ex) { log.Report($"    startup read failed: {ex.Message}"); }

            // auto-start services that aren't running (some are benign: updaters, trigger-start)
            try
            {
                var stopped = Wmi.Select(
                        "SELECT Name,DisplayName FROM Win32_Service WHERE StartMode='Auto' AND State<>'Running'",
                        s => (Name: Wmi.Str(s, "Name"), Display: Wmi.Str(s, "DisplayName")))
                    .Where(s => !s.Name.Contains("gupdate", StringComparison.OrdinalIgnoreCase)
                             && !s.Name.Contains("edgeupdate", StringComparison.OrdinalIgnoreCase)
                             && !s.Name.Equals("MapsBroker", StringComparison.OrdinalIgnoreCase))
                    .Select(s => s.Display)
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .ToList();
                var sSt = stopped.Count > 4 ? CheckStatus.Warning : CheckStatus.Info;
                if (sSt > worst) worst = sSt;
                items.Add(new("Auto services stopped", stopped.Count.ToString(), sSt));
                foreach (var d in stopped.Take(6))
                    items.Add(new("  " + d, "stopped", CheckStatus.Info));
            }
            catch (Exception ex) { log.Report($"    service read failed: {ex.Message}"); }

            if (items.Count == 0) return CheckResult.Failed(Category, "No performance data available.");

            return new CheckResult
            {
                Category = Category,
                Status = worst,
                Summary = worst == CheckStatus.Warning ? "Under load — see details." : "Resource usage nominal.",
                Items = items
            };
        }, ct);

    /// <summary>Trims a startup Location to a readable hive/place (HKLM, HKCU, Startup).</summary>
    private static string ShortLoc(string loc)
    {
        if (string.IsNullOrWhiteSpace(loc)) return "";
        if (loc.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase)) return "HKLM\\Run";
        if (loc.StartsWith("HKU", StringComparison.OrdinalIgnoreCase) ||
            loc.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase)) return "HKCU\\Run";
        return loc.Length > 24 ? "Startup folder" : loc;
    }
}

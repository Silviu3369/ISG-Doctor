using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>
/// Critical/Error events in the System &amp; Application logs over the last 7 days.
/// Uses <c>Get-WinEvent</c> (the modern, server-side-filtered API the reference
/// script uses) — it is dramatically faster than the legacy <c>Win32_NTLogEvent</c>
/// WMI class, which could take 30s+ and made the scan feel frozen.
/// </summary>
public sealed class EventLogCheck : IDiagnosticCheck
{
    private readonly IProcessRunner _proc;
    public EventLogCheck(IProcessRunner proc) => _proc = proc;

    public string Category => "Event Log";
    public int Order => 80;

    private const string Script =
        "$s=(Get-Date).AddDays(-7);" +
        "$e=@(Get-WinEvent -FilterHashtable @{LogName='System','Application';Level=1,2;StartTime=$s} -ErrorAction SilentlyContinue);" +
        "$sys=@($e|Where-Object{$_.LogName -eq 'System'}).Count;" +
        "$app=@($e|Where-Object{$_.LogName -eq 'Application'}).Count;" +
        "('TOTAL;;{0};;{1};;{2}' -f $e.Count,$sys,$app);" +
        "$e|Group-Object ProviderName|Sort-Object Count -Descending|Select-Object -First 3|" +
        "ForEach-Object{('SRC;;{0};;{1}' -f $_.Name,$_.Count)}";

    public async Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
    {
        try
        {
            var r = await _proc.RunAsync("powershell.exe",
                $"-NoProfile -NonInteractive -Command \"{Script}\"", null, ct, null, 20000).ConfigureAwait(false);

            if (r.ExitCode == -2)
                return new CheckResult
                {
                    Category = Category,
                    Status = CheckStatus.Info,
                    Summary = "Event log read timed out.",
                    Items = new[] { new CheckItem("Errors (7 days)", "timed out", CheckStatus.Info) }
                };

            int total = 0, system = 0, app = 0;
            var items = new List<CheckItem>();
            var sources = new List<CheckItem>();

            foreach (var line in r.Output.Split('\n'))
            {
                var f = line.Trim().Split(new[] { ";;" }, StringSplitOptions.None);
                if (f.Length >= 4 && f[0] == "TOTAL")
                {
                    int.TryParse(f[1], out total);
                    int.TryParse(f[2], out system);
                    int.TryParse(f[3], out app);
                }
                else if (f.Length >= 3 && f[0] == "SRC" && !string.IsNullOrWhiteSpace(f[1]))
                {
                    sources.Add(new("  " + f[1], $"{f[2]}×", CheckStatus.Info));
                }
            }

            var st = total >= 50 ? CheckStatus.Warning : CheckStatus.Ok;
            items.Add(new("Errors (7 days)", total.ToString(), st));
            items.Add(new("  System log", system.ToString(), CheckStatus.Info));
            items.Add(new("  Application log", app.ToString(), CheckStatus.Info));
            items.AddRange(sources);

            return new CheckResult
            {
                Category = Category,
                Status = st,
                Summary = st == CheckStatus.Warning ? "Elevated error rate in the logs." : "Logs are quiet.",
                Items = items
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return CheckResult.Failed(Category, ex.Message); }
    }
}

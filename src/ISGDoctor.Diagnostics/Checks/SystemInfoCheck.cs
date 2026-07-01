using System.Management;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Read-only machine identity: model, OS, CPU, RAM, BIOS, uptime.</summary>
public sealed class SystemInfoCheck : IDiagnosticCheck
{
    public string Category => "System";
    public int Order => 10;

    public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            try
            {
                var items = new List<CheckItem>();
                using var os = Wmi.First("SELECT Caption,BuildNumber,LastBootUpTime,InstallDate FROM Win32_OperatingSystem");
                using var cs = Wmi.First("SELECT Manufacturer,Model,TotalPhysicalMemory FROM Win32_ComputerSystem");
                using var cpu = Wmi.First("SELECT Name FROM Win32_Processor");
                using var bios = Wmi.First("SELECT SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS");

                var status = CheckStatus.Ok;

                if (cs is not null)
                {
                    items.Add(new("Model", $"{Wmi.Str(cs, "Manufacturer")} {Wmi.Str(cs, "Model")}"));
                    var ramGb = Wmi.U64(cs, "TotalPhysicalMemory") / 1024d / 1024d / 1024d;
                    items.Add(new("RAM", $"{ramGb:0.0} GB"));
                }
                if (os is not null)
                {
                    items.Add(new("Windows", $"{Wmi.Str(os, "Caption")} (build {Wmi.Str(os, "BuildNumber")})"));
                    var bootStr = os["LastBootUpTime"]?.ToString();
                    if (!string.IsNullOrEmpty(bootStr))
                    {
                        var boot = ManagementDateTimeConverter.ToDateTime(bootStr);
                        var up = DateTime.Now - boot;
                        var upItem = new CheckItem("Uptime", $"{up.Days}d {up.Hours}h",
                            up.TotalDays >= 7 ? CheckStatus.Warning : CheckStatus.Ok);
                        items.Add(upItem);
                        if (upItem.Status == CheckStatus.Warning)
                        {
                            status = CheckStatus.Warning;
                            log.Report("    uptime over 7 days - a reboot clears many transient issues");
                        }
                    }
                }
                if (cpu is not null)
                    items.Add(new("CPU", Wmi.Str(cpu, "Name")));
                if (bios is not null)
                    items.Add(new("BIOS", Wmi.Str(bios, "SMBIOSBIOSVersion")));

                if (items.Count == 0)
                    return CheckResult.Failed(Category, "No system data returned by WMI.");

                return new CheckResult
                {
                    Category = Category,
                    Status = status,
                    Summary = status == CheckStatus.Warning
                        ? "System identified; long uptime noted."
                        : "System identified.",
                    Items = items
                };
            }
            catch (Exception ex)
            {
                return CheckResult.Failed(Category, ex.Message);
            }
        }, ct);
}

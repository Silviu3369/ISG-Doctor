using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.Diagnostics.Checks;

/// <summary>Security posture: Defender, firewall, BitLocker, UAC and TPM. Strictly
/// read-only — it reports and warns but never toggles a security control itself.</summary>
public sealed class SecurityCheck : IDiagnosticCheck
{
    public string Category => "Security";
    public int Order => 50;

    public Task<CheckResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            var items = new List<CheckItem>();
            var worst = CheckStatus.Ok;
            void Bump(CheckStatus s) { if (s > worst) worst = s; }

            // --- Defender ---
            try
            {
                using var d = Wmi.First(
                    "SELECT AntivirusEnabled,RealTimeProtectionEnabled,AntivirusSignatureAge FROM MSFT_MpComputerStatus",
                    @"root\Microsoft\Windows\Defender");
                if (d is not null)
                {
                    var av = Wmi.Bool(d, "AntivirusEnabled");
                    var rt = Wmi.Bool(d, "RealTimeProtectionEnabled");
                    var age = Wmi.U32(d, "AntivirusSignatureAge");
                    var st = (av && rt) ? CheckStatus.Ok : CheckStatus.Warning; Bump(st);
                    items.Add(new("Defender AV",
                        av ? (rt ? "On (real-time)" : "On (real-time OFF)") : "Off", st));
                    var ageSt = age > 7 ? CheckStatus.Warning : CheckStatus.Ok; Bump(ageSt);
                    items.Add(new("Signatures", $"{age} day(s) old", ageSt));
                }
                else items.Add(new("Defender AV", "Not reported (3rd-party AV?)", CheckStatus.Info));
            }
            catch (Exception ex)
            {
                log.Report($"    Defender query failed: {ex.Message}");
                items.Add(new("Defender AV", "Unavailable", CheckStatus.Skipped));
            }

            // --- Firewall (per profile, via registry) ---
            try
            {
                int on = 0, total = 0;
                foreach (var (_, key) in new[] { ("Domain", "DomainProfile"), ("Private", "StandardProfile"), ("Public", "PublicProfile") })
                {
                    var v = Wmi.RegDword(Wmi.HKLM,
                        $@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\{key}", "EnableFirewall");
                    if (v.HasValue) { total++; if (v == 1) on++; }
                }
                var st = (total > 0 && on == total) ? CheckStatus.Ok : CheckStatus.Warning; Bump(st);
                items.Add(new("Firewall", total == 0 ? "Unknown" : $"{on}/{total} profiles on", st));
            }
            catch (Exception ex) { log.Report($"    firewall read failed: {ex.Message}"); }

            // --- BitLocker (OS volume) ---
            try
            {
                var bv = Wmi.Select("SELECT DriveLetter,ProtectionStatus FROM Win32_EncryptableVolume",
                                    v => (Drive: Wmi.Str(v, "DriveLetter"), Status: Wmi.U32(v, "ProtectionStatus")),
                                    @"root\cimv2\Security\MicrosoftVolumeEncryption")
                            .FirstOrDefault(v => v.Drive.StartsWith("C", StringComparison.OrdinalIgnoreCase));
                if (bv.Drive is not null)
                {
                    items.Add(new("BitLocker (C:)", bv.Status == 1 ? "On" : "Off",
                        bv.Status == 1 ? CheckStatus.Ok : CheckStatus.Info)); // 0 off, 1 on
                }
                else items.Add(new("BitLocker (C:)", "Not available", CheckStatus.Info));
            }
            catch (Exception ex)
            {
                log.Report($"    BitLocker read failed: {ex.Message}");
                items.Add(new("BitLocker (C:)", "Unavailable", CheckStatus.Skipped));
            }

            // --- UAC ---
            try
            {
                var lua = Wmi.RegDword(Wmi.HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
                var st = lua == 1 ? CheckStatus.Ok : CheckStatus.Warning; Bump(st);
                items.Add(new("UAC", lua == 1 ? "Enabled" : "Disabled", st));
            }
            catch { /* best effort */ }

            // --- TPM ---
            try
            {
                using var t = Wmi.First("SELECT IsEnabled_InitialValue,SpecVersion FROM Win32_Tpm",
                                        @"root\cimv2\Security\MicrosoftTpm");
                if (t is not null)
                {
                    var en = Wmi.Bool(t, "IsEnabled_InitialValue");
                    var spec = Wmi.Str(t, "SpecVersion").Split(',').FirstOrDefault()?.Trim() ?? "";
                    items.Add(new("TPM", en ? $"Present & enabled (v{spec})" : "Present, not enabled",
                        en ? CheckStatus.Ok : CheckStatus.Info));
                }
                else items.Add(new("TPM", "Not present", CheckStatus.Info));
            }
            catch (Exception ex)
            {
                log.Report($"    TPM read failed: {ex.Message}");
                items.Add(new("TPM", "Unavailable", CheckStatus.Skipped));
            }

            if (items.Count == 0) return CheckResult.Failed(Category, "No security data available.");

            return new CheckResult
            {
                Category = Category,
                Status = worst,
                Summary = worst == CheckStatus.Warning ? "Security gaps found — review." : "Security posture looks solid.",
                Items = items
            };
        }, ct);
}

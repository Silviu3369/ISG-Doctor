namespace ISGDoctor.Core.Models;

/// <summary>
/// Stable identifiers shared between diagnostic checks (which *recommend* a repair
/// when they detect a problem) and the repair actions that *fulfil* them.
/// Keeping them in Core means a read-only check can flag a fix by id without ever
/// referencing the write path — the two layers stay decoupled but can rendezvous.
/// </summary>
public static class RepairIds
{
    public const string DismRestoreHealth = "dism-restorehealth";
    public const string SfcScanNow        = "sfc-scannow";
    public const string ComponentCleanup  = "component-cleanup";
    public const string ClearTemp         = "clear-temp";
    public const string FlushDns          = "flush-dns";
    public const string ResetWinsock      = "reset-winsock";
    public const string ResetUpdateCache  = "reset-update-cache";
    public const string OptimizeDrives    = "optimize-drives";
}

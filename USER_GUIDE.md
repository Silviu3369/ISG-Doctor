# ISG Doctor — User Guide

ISG Doctor is a Windows support console for diagnosing common workstation problems and applying targeted, confirmed repairs.

## Interface overview

| Area | Purpose |
|---|---|
| **RUN SCAN** | Starts a new diagnostic pass and replaces the prior results. |
| **CANCEL** | Stops the current scan, repair, or report generation. |
| **EXPORT** | Saves the last completed scan as an HTML report. |
| **BATTERY** | Generates the detailed Windows battery report as HTML. |
| **DIAGNOSTICS** | Shows the scan results, grouped by area. |
| **REPAIR** | Shows the available repair actions and the ones recommended by the latest scan. |
| **ABOUT** | Shows the application version and product information. |
| **Health gauge** | Summarises the latest completed scan on a 0–100 scale. |

The console at the bottom of the window shows live scan and repair output. It is especially useful when DISM or SFC is running.

## Diagnostic coverage

| Check | Coverage |
|---|---|
| System | Model, CPU, installed memory, BIOS and uptime. |
| Windows | Component-store state, pending restart and recent update information. |
| Disk | Free capacity, drive health and supported S.M.A.R.T. signals. |
| Performance | Memory pressure, active processes, startup entries and automatic services. |
| Security | Defender, firewall, BitLocker, UAC and TPM state. |
| Network | Active adapters, TCP reachability and DNS resolution. |
| Devices | Device Manager error codes. |
| Battery | Capacity and wear information when a battery is present. |
| Event Log | Recent System and Application error activity. |
| Cleanup | Temporary-data size, Windows Update cache, Recycle Bin and component-store analysis. |

An unavailable Windows feature is reported as unavailable or skipped instead of making the whole scan fail.

## Repairs

Repairs never run as part of a scan. Select a repair in **REPAIR**, review its description, and approve the confirmation prompt.

| Repair | Use it when |
|---|---|
| DISM RestoreHealth | Windows component-store health needs repair. |
| SFC ScanNow | System-file integrity needs verification and repair. |
| Component cleanup | The WinSxS component store needs cleanup. |
| Clear temporary files | Temporary data is consuming unnecessary space. |
| Flush DNS | DNS resolution is the confirmed network issue. |
| Reset Winsock | A network stack reset is appropriate for the finding. |
| Reset Windows Update cache | Update components or their cache need to be rebuilt. |

**AUTO-FIX** runs the repairs recommended by the latest scan in sequence. It requests one confirmation before it begins. If an operation is cancelled, the remaining repairs do not continue.

After any repair, run a new scan. The new result is the verification record; do not rely only on a successful command exit message.

## Reports and logs

| Data | Location |
|---|---|
| Scan reports | `%LocalAppData%\ISG-Doctor\reports` |
| Battery reports | `%LocalAppData%\ISG-Doctor\reports` |
| Application error log | `%LocalAppData%\ISG-Doctor\logs\errors.log` |

The scan export is an HTML file designed for sharing with a technician or keeping with a support ticket. The battery report is produced by Windows `powercfg` and may not be available on desktop systems without a battery.

## Recommended operating pattern

1. Close unrelated maintenance tools so the result is easier to interpret.
2. Run **RUN SCAN** and review warnings and problems in **DIAGNOSTICS**.
3. Use an individual repair when you have a specific condition to address.
4. Use **AUTO-FIX** only after reviewing the proposed repair set.
5. Run another scan after the repair.
6. Use **EXPORT** to keep a record of the final state.

## Troubleshooting

| Situation | What to do |
|---|---|
| The app does not start | Confirm that you extracted the entire package and approved the administrator prompt. |
| A check is skipped | Some diagnostics depend on Windows edition, hardware, services, or available permissions. Review the card detail and continue with the other results. |
| A repair is taking time | Keep the app open and watch the console. DISM and SFC can take several minutes depending on system condition. |
| A repair asks for restart | Restart Windows, then run a fresh scan. |
| A battery report is unavailable | This is expected on a desktop PC or hardware that does not expose battery data. |

## Support boundaries

ISG Doctor helps diagnose and remediate common Windows workstation conditions. It does not replace backups, organisation-specific recovery procedures, driver packages, or hardware service.

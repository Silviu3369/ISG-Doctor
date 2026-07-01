# ISG-Doctor

A professional, open-source **Windows PC diagnostics & repair** tool with a
dark "hacking console" interface. Built in **WPF / .NET 10** (C#).

> Status: **v1.0.** Ten read-only diagnostic checks with auto-detection, a gated
> repair module of seven real fixes, a live console, a circular health gauge,
> Auto-Fix of recommended repairs, and HTML report export.

## What it does

ISG-Doctor is split into two clearly separated parts:

1. **Diagnostics (read-only).** Scans the machine and reports each category as
   `OK` / `WARN` / `PROBLEM` with details — system info, disk + SMART health,
   Windows integrity (SFC/DISM), Event Log, security (Defender/firewall/
   BitLocker/UAC/TPM), battery wear, drivers. Nothing is modified.
2. **Repair (write — gated).** Optional, explicit actions that *change* the
   system (DISM RestoreHealth, `sfc /scannow`, cleanup). Kept architecturally
   separate from diagnostics (`IRepairAction` vs `IDiagnosticCheck`) and always
   confirmed by the user before running.

The two paths never mix: the read engine can never accidentally write.

## Architecture

Layered solution, MVVM + dependency injection, fully async and cancellable.

```
src/
  ISGDoctor.Core/          Pure domain — models, abstractions, the scan runner.
                           Zero dependencies on UI or I/O. Unit-testable.
  ISGDoctor.Diagnostics/   Data-access — WMI/CIM queries + a process runner for
                           sfc/dism/powercfg. One small class per check.
  ISGDoctor.App/           WPF UI — DI composition, MVVM view models, the dark
                           console theme, MainWindow.
  ISGDoctor.Core.Tests/    xUnit tests for the pure domain (health score, runner).
```

Key principles (see the code comments): `Core` has no outward dependencies; every
check returns a degraded result instead of throwing; every long operation honors
a `CancellationToken`; the UI streams results and a live console log as the scan
runs.

## Requirements

- Windows 10 (2004+) or Windows 11
- .NET 10 SDK (+ the Windows Desktop runtime)
- Runs **elevated** — the manifest requests administrator (SFC/DISM/BitLocker/
  battery need it). One UAC prompt at launch.

## Build & run

```powershell
# from the repo root
dotnet build ISG-Doctor.sln -c Debug
dotnet run --project src/ISGDoctor.App/ISGDoctor.App.csproj
```

Or open `ISG-Doctor.sln` in Visual Studio 2022 (17.8+) and press F5.

### Test

```powershell
dotnet test
```

### Publish a single self-contained .exe

```powershell
dotnet publish src/ISGDoctor.App/ISGDoctor.App.csproj -c Release `
  -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

> **Smart App Control note.** On Windows 11 with Smart App Control enabled, ship the
> **unsigned** self-contained single-file build — SAC clears it via cloud reputation.
> Signing it with a self-signed / non-reputable certificate makes SAC *block* it, and
> a framework-dependent build is blocked on the managed DLL load. No per-app allow
> list exists for SAC; a reputable (paid) certificate or turning SAC off are the only
> "signed" paths.

## Roadmap

- [x] Diagnostic checks: System, Windows health (DISM CheckHealth + pending
      reboot), Disk + SMART, Performance, Security, Network, Devices, Battery,
      Event Log, Cleanup.
- [x] Repair module (`IRepairAction`): DISM RestoreHealth, `sfc /scannow`,
      WinSxS component cleanup, Clear Temp, Flush DNS, Reset Winsock, Reset
      Update Cache — each gated + confirmed, streamed live to the console.
- [x] Auto-detection: each finding flags the matching repair; **Auto-Fix** runs
      all recommended repairs in order.
- [x] Circular health gauge (0–100 score + verdict).
- [x] Export report to HTML + a `powercfg` battery report.
- [x] Reboot-aware repairs (DISM servicing defers while a restart is pending).
- [x] xUnit tests for the Core domain.
- [ ] Export report to PDF.
- [ ] Scan history (per-user, under `%LocalAppData%`).
- [ ] Reputable code signing.

## Author

**Ionel Silviu Ghimpău** — ISG.

## License

MIT — see [LICENSE](LICENSE).

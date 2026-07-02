# ISG-Doctor

A Windows PC **diagnostics and repair** desktop application for Windows 10/11,
built with **WPF on .NET 10** (C#). It runs a suite of read-only system checks,
computes an overall health score, and provides a separate, explicitly confirmed
repair module for the most common problems it detects.

> Status: **v1.0.1** — ten diagnostic checks with automatic problem detection,
> seven gated repairs with one-click Auto-Fix, a live operation console, a
> health gauge, HTML report export, and a `powercfg` battery report.

## Download

[![Latest release](https://img.shields.io/github/v/release/Silviu3369/ISG-Doctor?label=latest%20release)](https://github.com/Silviu3369/ISG-Doctor/releases/latest)

### ⬇ [Download ISG-Doctor.exe](https://github.com/Silviu3369/ISG-Doctor/releases/latest/download/ISG-Doctor.exe)

Single portable executable (~135 MB) — fully self-contained, **no .NET
installation required**. Just download and run.

- Windows 10/11 x64
- Requires administrator — one UAC prompt at launch
- The file is unsigned; if SmartScreen appears on first run, choose
  **More info → Run anyway**

All versions: [Releases page](https://github.com/Silviu3369/ISG-Doctor/releases).

## Features

**Diagnostics (strictly read-only)** — each category is reported as
`OK` / `WARN` / `PROBLEM` with details:

| Category | What is checked |
|---|---|
| System | model, CPU, RAM, BIOS, uptime |
| Windows | component-store integrity (DISM CheckHealth), pending reboot, last installed update |
| Disk | free space per volume, drive health, S.M.A.R.T. (temperature, wear, uncorrected errors) |
| Performance | memory pressure, top processes, startup programs, stopped automatic services |
| Security | Defender, firewall profiles, BitLocker, UAC, TPM |
| Network | active adapters, internet reachability, DNS resolution |
| Devices | devices reporting Device Manager error codes |
| Battery | wear level (design vs. full-charge capacity) |
| Event Log | error rate in the System and Application logs (7 days) |
| Cleanup | temp folders, update cache, Recycle Bin, WinSxS analysis |

**Repairs (write path — always confirmed)** — DISM RestoreHealth, SFC ScanNow,
WinSxS component cleanup, temp-file cleanup, DNS cache flush, Winsock reset, and
Windows Update cache reset. Each repair requires explicit confirmation, streams
its output live to the console, and defers safely when a pending reboot would
prevent DISM servicing from completing. Findings from a scan automatically flag
the matching repairs, and **Auto-Fix** runs every recommended repair in order.

The diagnostic (read) and repair (write) paths are architecturally separated —
a scan can never modify the system.

## Requirements

- Windows 10 (version 2004 or later) or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (to build);
  the published self-contained executable has no runtime prerequisite
- Administrator rights at run time — the application manifest requests
  elevation because SFC, DISM, BitLocker, and battery data require it
  (one UAC prompt at launch)

## Build from source

```powershell
# 1. Clone
git clone https://github.com/Silviu3369/ISG-Doctor.git
cd ISG-Doctor

# 2. Build (Release)
dotnet build ISG-Doctor.sln -c Release

# 3. Run the tests
dotnet test

# 4. Run the app (triggers a UAC elevation prompt)
dotnet run --project src/ISGDoctor.App/ISGDoctor.App.csproj -c Release
```

Alternatively, open `ISG-Doctor.sln` in Visual Studio 2022 (17.12 or later,
with the ".NET desktop development" workload) and press **F5**.

### Publish a distributable executable

Self-contained single file (no .NET installation required on the target
machine):

```powershell
dotnet publish src/ISGDoctor.App/ISGDoctor.App.csproj -c Release `
  -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Output: `src/ISGDoctor.App/bin/Release/net10.0-windows/win-x64/publish/ISG-Doctor.exe`

> **Note — Windows 11 Smart App Control.** On systems with Smart App Control
> enabled, approval of an unsigned executable is decided per file hash by the
> Microsoft cloud and may initially be denied for a freshly built binary.
> Do not sign the executable with a self-signed certificate — an untrusted
> signature is rejected more aggressively than no signature. A certificate with
> established reputation, or disabling Smart App Control, are the only
> guaranteed paths; an unsigned build is typically accepted once the hash has
> gained reputation.

## Architecture

Layered solution — MVVM with dependency injection, fully asynchronous and
cancellable:

```
src/
  ISGDoctor.Core/          Pure domain: models, abstractions, scan runner,
                           health score. No UI or I/O dependencies.
  ISGDoctor.Diagnostics/   Data access: WMI/CIM queries, registry reads, and a
                           process runner for dism/sfc/netsh/powercfg.
                           One class per check and per repair.
  ISGDoctor.App/           WPF UI: DI composition, view models, theming.
  ISGDoctor.Core.Tests/    xUnit tests (domain logic + DISM verdict parsing).
```

Design principles:

- The read path (`IDiagnosticCheck`) and the write path (`IRepairAction`) are
  separate contracts; they meet only through shared repair identifiers.
- Every check returns a degraded result instead of throwing, so one failing
  check never aborts a scan.
- Every long operation honors a `CancellationToken`, and external tools run
  under a timeout so a hung process cannot stall a scan.
- Results and log lines stream to the UI as they are produced.

See [progress.md](progress.md) for the change log and verification records.

## Roadmap

- [ ] PDF report export
- [ ] Scan history (per user, under `%LocalAppData%`)
- [ ] Code signing with an established certificate

## Author

**Ionel Silviu Ghimpău** — ISG

## License

MIT — see [LICENSE](LICENSE).

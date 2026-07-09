# ISG Doctor

**Windows diagnostics and repair for fast, informed PC support.**

ISG Doctor gives technicians a clear view of a Windows machine before any repair is applied. Run one scan, review the health score and findings, then choose the recommended repair only when it makes sense.

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?style=flat-square&logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Tests](https://img.shields.io/badge/tests-30%20passing-2ea44f?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-0b7285?style=flat-square)

---

## One console, ten checks, seven targeted repairs

| Area | What ISG Doctor checks |
|---|---|
| **System** | Model, processor, memory, BIOS and uptime |
| **Windows** | Component-store health, pending restart and recent updates |
| **Disk** | Free space, drive health and available S.M.A.R.T. data |
| **Performance** | Memory pressure, active processes, startup apps and services |
| **Security** | Microsoft Defender, firewall profiles, BitLocker, UAC and TPM |
| **Network** | Active adapters, basic internet reachability and DNS resolution |
| **Devices** | Device Manager error states |
| **Battery** | Design capacity, full-charge capacity and wear level |
| **Event Log** | System and Application error activity from the last seven days |
| **Cleanup** | Temporary files, Windows Update cache, Recycle Bin and component-store analysis |

When a finding has an appropriate action, ISG Doctor can recommend one of these repairs: DISM RestoreHealth, SFC ScanNow, component cleanup, temporary-file cleanup, DNS flush, Winsock reset, or Windows Update cache reset.

## Designed for controlled recovery

- Diagnostics are read-only. A scan never changes the machine.
- Repairs are shown separately, describe their effect, and require confirmation.
- The operation console streams progress while a scan or repair runs.
- A single health score makes the outcome easy to triage and hand off.
- HTML scan reports and detailed battery reports are available directly from the app.

## Get started

The current packaged build is available on this repository's **Releases** page.

1. Download and extract the **self-contained** package.
2. Open the extracted folder and run `ISG-Doctor.exe`.
3. Approve the Windows administrator prompt.
4. Select **RUN SCAN**, review the findings, then open **REPAIR** only if an action is recommended.

The self-contained package includes the application, [Quick Start](QUICKSTART.md), [User Guide](USER_GUIDE.md), and license. It does not require a separate .NET installation.

## Typical support workflow

1. Run a scan and use the health score to assess the workstation.
2. Review each diagnostic card for the exact condition behind a warning or problem.
3. In **REPAIR**, run an individual action or use **AUTO-FIX** for the recommended set.
4. Run the scan again to verify the outcome.
5. Select **EXPORT** to create an HTML handoff report.

See [QUICKSTART.md](QUICKSTART.md) for the short operational guide and [USER_GUIDE.md](USER_GUIDE.md) for the full reference.

## Requirements

- Windows 10 version 2004 or later, or Windows 11
- Administrator approval at launch; some Windows diagnostics and repair actions need it
- .NET 10 SDK only when building from source

## Build from source

```powershell
git clone https://github.com/Silviu3369/ISG-Doctor.git
cd ISG-Doctor
dotnet build ISG-Doctor.sln -c Release
dotnet test ISG-Doctor.sln -c Debug
dotnet run --project src/ISGDoctor.App/ISGDoctor.App.csproj -c Release
```

To create the versioned self-contained release package:

```powershell
.\build-release.ps1
```

The script places `ISG-Doctor-<version>-selfcontained.zip` in `publish`. Use `-Portable` only when the target machine already has the matching .NET runtime installed.

## Technology

WPF on .NET 10, C#, MVVM, dependency injection, WMI/CIM, and native Windows tools including DISM, SFC, `netsh`, and `powercfg`.

## Local data and network checks

ISG Doctor saves generated reports and error logs under `%LocalAppData%\ISG-Doctor`. The network diagnostic performs basic reachability and DNS checks so it can report the machine's current connection state. It does not make repairs during a scan.

## License

MIT. See [LICENSE](LICENSE).

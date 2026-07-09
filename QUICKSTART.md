# ISG Doctor — Quick Start

Get from first launch to a verified repair in a few minutes.

## 1. Start the application

1. Extract the self-contained release package to a normal local folder.
2. Run `ISG-Doctor.exe`.
3. Approve the Windows administrator prompt.

Administrator access is requested once at launch because several checks and repairs use Windows system services and tools.

## 2. Scan the computer

Select **RUN SCAN**. ISG Doctor inspects ten areas, displays each result as it arrives, and calculates a health score when the scan finishes.

- **OK** — the checked area looks healthy.
- **WARN** — review the finding; it may not need a repair.
- **PROBLEM** — the check found a condition that needs attention.

The lower console shows live activity. Use **CANCEL** only when you need to stop the current scan, repair, or report generation.

## 3. Review before changing anything

Open **DIAGNOSTICS** and read the affected cards. A scan is read-only: it collects and reports information but does not change Windows.

If a repair is relevant, a recommendation appears on the result and the **REPAIR** section is marked.

## 4. Apply a repair

In **REPAIR**, choose either:

- **RUN** on one repair when you want to control the exact action; or
- **AUTO-FIX** to run the repairs recommended by the latest scan, in order.

ISG Doctor shows a confirmation before it changes the system. Wait for the operation to finish, read the result in the console, then run another scan to confirm the outcome.

## 5. Create a handoff report

- **EXPORT** saves the latest scan as an HTML report and opens it.
- **BATTERY** creates the detailed Windows battery report when the device exposes battery data.

Reports are saved in `%LocalAppData%\ISG-Doctor\reports`.

## Need more detail?

Read [USER_GUIDE.md](USER_GUIDE.md) for diagnostic coverage, repair descriptions, and common support flows.

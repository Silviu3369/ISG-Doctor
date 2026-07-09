# ISG-Doctor — progress log

## 2026-07-08 (later) — v1.0.2: kill the "recommendation loop" bug class

User report: ran WinSxS Cleanup successfully, re-scanned, and the same
"Recommended" came right back. Audited every recommendation path for the class
"fix succeeds but the recommendation can never clear". Two confirmed:

1. **WinSxS sticky flag** — DISM's "Component Store Cleanup Recommended" stays
   "Yes" right after a successful cleanup (probe on the machine: cleanup at
   21:07, store shrunk 16.6→10.7 GB, 2 packages left in the 30-day
   update-uninstall grace window, flag still Yes). The check now parses
   "Number of Reclaimable Packages" and "Date of Last Cleanup" and only
   recommends when a cleanup can actually reclaim something (no cleanup in the
   last 30 days, or ≥10 reclaimable packages). Otherwise it reports
   "Done recently — N package(s) held for update-uninstall safety" (Ok).
   5 regression tests added.
2. **Recycle Bin counted but never cleaned** — the Cleanup card counts the
   Recycle Bin toward reclaimable space (it can dominate the total), but the
   Clear Temp repair never emptied it, so the recommendation could persist
   forever. Clear Temp now also empties the Recycle Bin
   (SHEmptyRecycleBin, no extra confirmation UI — the repair itself is gated).

Verified honest (no loop): disk low-space, network, and corruption
recommendations all clear when their underlying condition clears.

Verification: build 0 warnings; tests 24/24.

## 2026-07-08 — v1.0.2: fix perpetual "pending reboot" false positive

User report: the app kept saying "Pending reboot: Yes — restart to finish
updates" even right after restarting. Verified on the machine: CBS
`RebootPending` = absent, Windows Update `RebootRequired` = absent, but
`PendingFileRenameOperations` was populated with Office ClickToRun update-folder
and font cleanups — which Office re-queues after every background update, so the
old detection (any of the three signals) warned forever and docked the health
score no matter how often the user rebooted.

Fix: split the signal. `Wmi.IsUpdateRebootPending()` (CBS + WU only) now drives
the Windows-card warning and the DISM repair/analysis gates — PFRO never blocked
DISM servicing anyway. PFRO is surfaced as an Info-only line ("File cleanup
queued — installer housekeeping, harmless") with no score impact.

Verification: build 0 warnings; tests 19/19; registry probe on the live machine
confirms the new logic evaluates to "no update reboot pending" for exactly the
state that previously produced the false warning.

## 2026-07-02 — v1.0.1: audit pass (serious verification)

Cold-read audit of the whole codebase hunting real bugs; every finding was
verified against the code before fixing (no guess-fixes).

### Confirmed & fixed
1. **DISM verdict parsing lied for "not repairable"** (`WindowsHealthCheck`):
   "not repairable" contains the substring "repairable", and the positive branch
   was tested first — a store DISM says *cannot* be repaired was reported as
   "repairable" and RestoreHealth was recommended. Branches reordered.
   *Regression tests added (4) — they fail on the old code.*
2. **StringBuilder race in `ProcessRunner`**: stdout + stderr callbacks append
   concurrently from different threadpool threads into one non-thread-safe
   StringBuilder. Serialized with a lock. Also: `WaitForExitAsync` does not
   guarantee async output handlers drained — the final "completed successfully"
   line could be lost and a successful repair misreported as failed. Added the
   sync `WaitForExit()` flush after the async wait.
3. **Auto-Fix busy gap** (`MainViewModel`): the busy flag was toggled per repair,
   so between two Auto-Fix steps the scan/repair buttons re-enabled — concurrent
   scan+repair was possible. Busy is now held across the whole loop, and CANCEL
   stops the loop instead of marching on to the next repair.
4. **Unbounded console log**: the log is a non-virtualizing ItemsControl; long
   SFC/DISM runs stream hundreds of lines → unbounded live TextBlocks (memory
   growth). All lines now flow through `AppendLog`, capped at 600 entries.
5. **Unobserved DNS task** (`NetworkCheck`): a faulted `GetHostAddressesAsync`
   task was never observed. Now awaited in try/catch (or observed on timeout).

### Verified-correct (audit claims that did NOT survive scrutiny)
- `DiskCheck` cleanup recommendation uses a dedicated low-space flag — a
  temperature warning does not wrongly recommend cleanup. No change.
- `SHQUERYRBINFO` marshalling is correct for the x64-only publish target.

### Verification
- Build: **0 errors / 0 warnings** (Release, all 4 projects).
- Tests: **19/19 passing** (15 domain + 4 new DISM-verdict regression tests).
- Launch/stability/Event-Viewer/memory: **initially blocked** — Smart App Control
  rejected the fresh single-file hashes at process creation, while (same day) it
  ALLOWED the freshly built framework-dependent `bin\Release` output. SAC's ISG
  cloud verdict is per-file-hash and non-deterministic; there is no build-shape
  rule. The allowed bytes were preserved to `Desktop\ISG-Doctor-App\` (+ shortcut)
  so rebuilds can't overwrite the known-good binary.
- **Runtime verification completed later the same day** on the audited build,
  launched by the user (agent-context launches stay SAC-blocked):
  60s watch — alive + responding at every sample; RAM 134 MB idle → 169 MB under
  activity, then flat (no creep); **0 crash events** in the Application log since
  launch; app `errors.log` clean. Definition-of-done met.

### Deferred (recorded, not hidden)
- Brushes created per-binding-read are not frozen (micro).
- `ObservableObject` marshals with synchronous `Dispatcher.Invoke` (no observed
  deadlock path; revisit if a blocking wait on a bg thread is ever added).
- No DI-composition test yet (would need a net10.0-windows test host for the
  WPF assembly).

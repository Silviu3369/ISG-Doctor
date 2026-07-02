# ISG-Doctor — progress log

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

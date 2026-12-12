# 0800. Crash handler: unsaved buffers survive a crash, the next start says so

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Beads:** folio-8gx.3 (M8 Hardening)

## Context

SPEC 5.1 and 5.10 ask that a crash loses no unsaved work and leaves enough detail to find the cause. Before this ADR:

- **Hot exit** (ADR 0080, 0103). `SessionStore` writes content-addressed `.fhx` buffers, then `session.json` atomically, then
  deletes unreferenced buffers. `SessionCoordinator` pushes one snapshot per dispatcher turn. The debounce is 1 s quiet and
  at most 5 s. A process that dies loses only what was typed since the last write.
- **WebView2 `ProcessFailed`.** `EditorWebView` reloads the page on a renderer exit and rebuilds the controller on a browser
  exit. Both re-seed the editor from Core's copy (`doc.open`). This was tested in process (`RecoveryTests`), but it was only
  logged: the user was not told.
- **UI-thread exceptions.** `Dispatcher.UnhandledException` kept Folio running and showed a message box.
- **Missing pieces.** Nothing handled `AppDomain.UnhandledException` or `TaskScheduler.UnobservedTaskException`. Nothing
  wrote a crash report. Nothing on the next start noticed that the last run had crashed.

## Decision

### Handlers (`Folio.App.Wpf/CrashHandler.cs`)

- **`AppDomain.UnhandledException`** (any thread; the process will end). Steps, each guarded, and never re-entrant:
  1. Log Critical.
  2. Crash flush of unsaved buffers, 5 s at most.
  3. Write the crash report.
  4. Flush the log, 2 s at most.

  The runtime then ends the process as usual; nothing tries to keep it alive. Exceptions on the WebView2 thread or any other
  background thread are therefore fatal, but flushed first.
- **`Dispatcher.UnhandledException`** (UI thread). The event is marked handled and Folio keeps running. Every exception is
  logged at Error. A session write starts at once (`FlushAfterUiException`). One message at a time tells the user that Folio
  is still running and unsaved changes are kept.

  An exception storm (`ExceptionStormGuard`: 5 within 30 s) is treated as fatal. Folio runs the same steps as above, then
  calls `Environment.Exit(1)`. The run marker stays, so the next start reports the crash. Nothing is swallowed silently.
- **`TaskScheduler.UnobservedTaskException`.** Logged at Warning and marked observed; Folio does not crash.
- **WebView2 `ProcessFailed`.** The existing recovery is kept. `EditorHostService.EditorRecovered` now shows the recovery
  notice: "Part of the editor stopped unexpectedly and was restarted", with a note that the text came from Folio's own copy.
  This applies to the editor only. HTML view process failures keep their existing silent reload (ADR 0402); revisit if users
  miss them.
- **First-chance exceptions** are not crashes and are not handled.
- **`Program.Main`'s catch** goes through the same fatal path.

### Crash flush (`SessionStore.FlushForCrash`)

The crash flush runs on the crashing thread. Its rules:

- It is time-boxed. It never throws and never raises events.
- It is not re-entrant: a second call returns `AlreadyRunning`.
- It waits for the write gate within the time box, else returns `TimedOut`.
- It writes only a snapshot that is newer than the last one written. An empty snapshot is never written over a good one
  (`SkippedEmpty`).
- It deletes nothing (`cleanup: false`), so a partial or odd state never removes a good buffer; the next normal write cleans
  up.
- It writes only to the data directory, through `AtomicFile`. User files are never written.

When the crash happens off the UI thread, `ShellSession.FlushForCrash` first asks the UI thread for a fresh snapshot
(`PushNow`). That request waits at most 500 ms; a hung UI thread only costs that much. Without the fresh snapshot, the last
pushed snapshot is used.

The flush follows the `hotExit` setting. With hot exit off, unsaved text is not written to disk at a crash, because the user
asked for no copies. Revisit: a crash-only copy could be offered.

### Periodic snapshot: N = 5 s

The existing debounce already is the periodic snapshot: 1 s after the last edit, at most 5 s during continuous edits. A hard
kill (no handler runs) loses at most about 5 s of typing. The process test measured the buffer on disk about 1.2 s after the
tab showed unsaved. No extra timer was added.

### Detecting a crash (`Core/Diagnostics/RunMarker.cs`)

- At startup, `State\running.json` (pid, version, start time) is written atomically, and is deleted after a clean exit.
- If the next start finds the marker, the previous run did not exit cleanly. A torn or unreadable marker also counts as
  unclean. Folio then looks for:
  - the newest crash report written since that run started;
  - that run's log file (by pid).
- An abandoned single-instance mutex was not used: it cannot tell a crash from an update restart, and it carries no details.
- After the session is restored, the notice says:
  - "Folio closed unexpectedly. Your unsaved changes were restored.", with how many tabs came back unsaved and that nothing
    is saved to the files until the user saves; or
  - "Folio closed unexpectedly last time." when nothing was unsaved.

  "Show crash report" (or "Show log") selects the file in Explorer. "Dismiss" hides the notice. Restored buffers come back as
  unsaved tabs, exactly like hot exit; nothing is ever saved into user files automatically.

### Crash report (`Core/Diagnostics/CrashReport.cs`)

`Crash\crash-yyyyMMdd-HHmmss-p<pid>.txt` is written atomically. At most 10 are kept. It contains:

- the time, the handler, and whether the process ended;
- the Folio version, pid and start time;
- the Windows build, the .NET version and the WebView2 runtime version;
- the outcome of the buffer flush;
- the exception's `ToString()` (type, message, stack, inner exceptions);
- the last 200 log lines.

It contains no document text. Paths appear only as the logs already show them: hashed below Debug (ADR 0055). An
exception message can contain a path if the code that threw put one in it. That is the same exposure as the log.

### Minidumps and Windows Error Reporting

Not done. A minidump holds process memory, which includes document text, so it is not private-safe by default. WER
`LocalDumps` would need registry keys. The managed handler runs before WER, and WER's own behaviour is unchanged.

### Test hooks

Both are honoured only when the data directory is overridden (`--data-dir` / `FOLIO_DATA_DIR`), the same rule as the
automation hooks:

- `FOLIO_TEST_CRASH_COMMANDS=1` registers the palette commands "Test: Crash on a Background Thread", "Test: Throw on the UI
  Thread", "Test: Exception Storm on the UI Thread" and "Test: Unobserved Task Exception".
- `FOLIO_TEST_SESSION_DEBOUNCE_SECONDS` sets the session debounce. Tests use it to prove that the crash flush, not the
  debounce, wrote a buffer.

## What is verified, and what is not

`tests/Folio.UiTests/CrashRecoveryTests.cs` runs real processes with a temp data dir and FOLIO_NO_ACTIVATE=1. Each case makes
a tab unsaved, crashes Folio, restarts it, and checks two things: the tab came back unsaved with the edit, and the file on disk
is byte-identical.

| Crash kind | Verified? |
|---|---|
| Unhandled exception on a background thread, with the debounce at 1 h | Yes: the crash flush wrote the buffer |
| Exception storm on the UI thread (exit 1) | Yes |
| Single UI exception, and an unobserved task exception | Yes: Folio keeps running and the buffer is written at once |
| Hard kill (`Process.Kill`) after the debounced write | Yes |
| WebView2 browser process killed | Yes: the editor is rebuilt, the notice shows, and the text is intact |
| Hard kill within the debounce window (under about 1 s after the last edit) | **No**: by design up to 5 s can be lost |
| Power loss | **Approximated only** by the hard kill. `AtomicFile` flushes to disk (`Flush(flushToDisk: true)`) before its rename, but real power loss was not tested |
| Stack overflow, `Environment.FailFast`, native access violations | **Not verified**: no managed handler runs, so they behave like a hard kill |
| Hot exit off | Unsaved text is **not** preserved (decision above) |

## Consequences

- The crash path costs at most about 7.5 s (0.5 s UI snapshot, 5 s flush, 2 s log) before the process ends.
- A crash during a normal session write waits for that write; if it is stuck, the flush reports `TimedOut`, and the previous
  session and buffers remain.
- The notice is shown in every window that the restore opens.

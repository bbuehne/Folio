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

## Amendment 1 (2026-12-12, folio-8gx.12): buffers get their final name only after the session commit

### What went wrong

CI (4 cores, Release) failed `A_hard_kill_after_the_background_write_loses_nothing...`: the test kills Folio as soon as a
`.fhx` file exists, and the next restore reported the tab `Clean`, not `DirtyRestored`. The write order was buffer files
first, then `session.json`. On a slow machine the kill landed between the two, so `session.json` still described the tab
as clean. Reproduced in Core with fault injection (a kill at `BeforeSessionCommit` after a clean session): the buffer file
was on disk, the tab outcome was `Clean`, and the text was only in `RecoveredBuffers`.

The text was not necessarily lost in the app: `RecoveredBuffers` offered unreferenced buffers whose file time was not
older than `session.json`, and `SessionCoordinator` put such a buffer back into its tab. But that rested on comparing file
times. A tie (same timestamp tick) or a reused buffer file with an old time could bring back stale text or skip newer text.
Also, the per-tab outcome that Core reports, and that tests and the shell read, was wrong.

### Decision

A write now runs in four steps (`SessionStore.Write`):

1. **Pending.** Each new buffer is written to `HotExit\<sha256>.pending`. `AtomicFile` writes it to a temp file, flushes
   it to disk and renames it. The name deliberately does not start with `.fhx`.
2. **Commit.** `session.json` is replaced atomically. It references each buffer by final name, SHA-256 and length, and it
   carries `"bufferCommit": "afterSession"`.
3. **Promote.** Each pending file is renamed to `<sha256>.fhx`, an atomic rename in the same folder.
4. **Cleanup.** Buffer, pending and temp files that are no longer referenced are deleted. The crash flush still skips this
   step.

Restore rules:

- A referenced buffer whose `.fhx` file is missing is read from its `.pending` file. It must pass the reference's hash and
  length checks, and it is then renamed into place. This is the interrupted step 3.
- A `.pending` file that no session references is never offered. It is text that no committed session describes, the same
  as text typed after the last write. It is protected until `CompleteRestore`, then cleaned like any leftover.
- With a session carrying the marker, no unreferenced `.fhx` file is offered as `RecoveredBuffers`. By construction it is
  older than the session (a leftover of an interrupted cleanup). No clock is compared.
- Sessions without the marker (written by older builds, buffers before session) keep the old file-time rule, so an upgrade
  that follows a crash still recovers. A missing or unusable session still offers every valid `.fhx` file, as before.
- **Saved-file rule.** A referenced buffer whose file changed on disk is restored `Clean` when the file now holds exactly
  the bytes the buffer would be saved as (same length and SHA-256 of `DocumentCodec.Encode`). This covers the case where
  the user saved, then Folio died before the session marking the tab clean was written. Read-only or unencodable buffers
  never match. If the file differs in any byte, the buffer is restored unsaved with the existing "changed on disk" handling.

If a promotion fails (for example, another process holds the pending file open), the write still succeeds and reports
`BufferWriteFailed`. Cleanup keeps the pending name of every referenced buffer. Restore reads it, and the next write
promotes it again.

**Transient holds.** The `session.json` replace and the pending rename are retried twice (50 ms, then 100 ms) when
another process briefly holds the file: a sharing or lock violation, or "unable to remove the file to be replaced". This
is typically an antivirus scan of a file that was just written. The kill-point suite does hundreds of back-to-back writes
and hit this about once per run before the retry, while the old suite showed 0 failures in 12 runs. Any other failure,
or the third one, is reported as before (`SessionWriteFailed`, or `BufferWriteFailed` for a rename).

### What each kill point now restores (proven by `SessionStoreKillPointTests`)

The test kills the write at every step, with both `FlushAsync` and `FlushForCrash`. Each restore must give exactly the
state before the change or exactly the state after it, then survive a second start that writes and cleans up.

| Kill lands | Restores |
|---|---|
| During or after step 1, before step 2 | The previous committed state. Only `.pending` or `.tmp` files are new, and no new `.fhx` file is visible |
| After step 2, before or during step 3 | The new state: missing `.fhx` files are read from `.pending` |
| During step 4 | The new state |

The scenarios are: clean to dirty (the CI case), further edits, saving the buffer, saving newer text than the buffer, closing
a dirty tab with discard, "Don't save" at exit, Save As of a file tab, Save As of an untitled tab, and two tabs edited in one
write (both old or both new). Separate tests cover a crash flush that times out behind a background write, a crash flush
that waits and then dies at each of its own steps, a failed promotion, a session from an older build, and an unreferenced
buffer with a tying file time. The process test
`A_hard_kill_the_moment_a_buffer_file_appears_in_a_slowed_write_still_restores_the_unsaved_text` slows each write step by
1.5 s (`FOLIO_TEST_SESSION_STEP_PAUSE_MS`, overridden data dir only). It failed on the old order and passes on the new one.

### Limits that stay (inherent to a debounced write)

- Anything since the last commit (at most about 5 s) is lost on a hard kill. That includes a pending file written just
  before the kill.
- A save, discard or Save As that happened after the last commit is not known to the session. A kill before the next commit
  restores the last committed state:
  - the discarded text comes back unsaved;
  - after Save As, the old tab comes back with its unsaved text, which is also in the new file (a duplicate, not a loss);
  - after saving newer text than the committed buffer, the older buffer comes back flagged "changed on disk", and saving
    asks before overwriting.

  Saving exactly the committed text is covered by the saved-file rule above.
- Power loss is still only approximated. Each file is flushed before its rename, but rename ordering across a power cut on
  NTFS was not tested.

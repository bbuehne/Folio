# 0703. Updates are applied only after the exit flow; never at startup, never a forced restart

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Velopack's updater kills processes running from the install's `current\` folder before it replaces it (ADR 0009).
`ApplyUpdatesAndRestart` exits the process at once; `WaitExitThenApplyUpdates(asset, silent, restart, args)` starts the
updater and lets it wait (60 s at most) for the app to exit by itself. With `SetAutoApplyOnStartup(true)` (the default)
any start of the exe applies a downloaded update. Folio is single-instance: second launches (Explorer, `folio file.md`,
`git` with `--wait`) start `current\Folio.exe` and forward to the primary, which may hold unsaved edits. Hot exit and
the exit flow (ADR 0080, 0101) are what protect unsaved work.

## Decision

- `SetAutoApplyOnStartup(false)`: no launch ever runs the updater on its own.
- The only apply path: `UpdateCoordinator` calls `IUpdateService.ApplyAfterExit(offer, restart)`, which only records it;
  `Program.Main`, after the WPF shell returned and every store (session, hot-exit buffers, recents, settings) was flushed
  and disposed, calls `WaitExitThenApplyUpdates` and returns.
- **Restart and Update** first schedules the update without restart, then runs `AppViewModel.ExitAsync` (session and
  buffers written, unprotected dirty tabs prompted, all windows closed). Only when that returns true is the restart flag
  set. A cancelled exit keeps Folio running; the update is installed when Folio next closes normally, without restart.
- **Install When Folio Closes** schedules without restart; the updater runs silently after the user exits.
- After a restart, Folio restores the session and hot-exit buffers as after any exit.

## Consequences

- Unit tests prove the order with a scripted session store: the session write (with the dirty buffer) and the closing
  of every window happen before the restart flag; a cancel never sets it (`UpdateCoordinatorTests`).
- Not verified: the real updater against a real install (needs an install: folio-4x5.8, RELEASING.md "Testing an install"); what
  Velopack does with a second Folio still running from `current\` at apply time (a `folio --wait` client would presumably be killed; the
  primary has already exited).
- A crash after scheduling applies nothing (the apply call is at the end of a normal `Main`).

## Alternatives considered

- **`ApplyUpdatesAndRestart` from the dialog:** exits without the exit flow; unsaved work at risk.
- **Auto-apply on next start:** a second launch would kill the running primary.

## References

- SPEC 5.1, 5.3, 5.9; ADR 0009, 0080, 0082, 0101, 0700, 0702; Beads folio-4x5.1
- https://docs.velopack.io/reference/cs/Velopack/UpdateManager (WaitExitThenApplyUpdates), https://docs.velopack.io/integrating/overview

# 0101. Exit with hot exit: prompt only for unprotected tabs; the last window closing is exit

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0080 makes `SessionStore.ExitAsync` report `UnprotectedTabIds` (buffer too large, write failed, hot exit off) and
stop accepting updates. ADR 0082 requires the normal close prompt before `ExitAsync` when hot exit is off. Not decided:
what closing a window means with hot exit on, what happens when the user cancels after the store already exited, and
how "Don't save" is honoured for a tab the store could not protect.

## Decision

- `AppViewModel.ExitAsync` delegates to the session coordinator when one is attached.
- **Hot exit on:** write the final session with `ExitAsync` first, without asking. Prompt (one `CloseGuard` prompt,
  ADR 0063) only for dirty tabs in `UnprotectedTabIds`. If the session file itself could not be written, nothing is
  considered protected: an error message says so and the prompt lists every dirty tab.
- **Hot exit off:** prompt for every dirty tab first; Cancel changes nothing. Then write the final session (windows,
  file tabs, view state; no buffers, ADR 0082).
- **Cancel after the store exited:** `ISessionPersistence.Resume()` replaces the exited store with a fresh one on the
  same folders, and updates continue. The old store's exit write has completed, so there is no concurrent writer.
- **"Don't save" on an unprotected tab:** after the prompt the final session is written again with those tabs
  stored clean (file tabs reopen from disk) or left out (untitled), so text the user discarded never comes back.
- **Closing the last window is exit** (title-bar X, Alt+F4, taskbar): with hot exit on its dirty tabs
  are kept without a prompt and the window comes back next launch. **Closing one of several windows prompts** for
  that window's dirty tabs as before, even with hot exit on: the window is gone for good and will not be restored.
- `--wait` requests whose tabs are open at exit complete (exit 0) when Folio exits, even though those tabs come back
  next launch: restored tabs belong to no wait request (ADR 0070 unchanged).
- A second exit request while the first one is prompting returns false; it does not start a second flow.

## Consequences

- Exiting with only protected dirty tabs never asks anything, like VS Code.
- A failed session write at exit degrades to the normal prompt instead of silently losing text.
- Two session writes happen at exit only when the user had to answer the prompt.

## Alternatives considered

- **Flush first, prompt, then `ExitAsync`:** `FlushAsync` returns "nothing to write" (with no unprotected ids) when the
  debounced write already ran, so it cannot tell which tabs are unprotected.
- **Closing any window keeps its dirty tabs:** the window is not restored, so the text would be stored but unreachable.
- **Add a "resume" to `SessionStore` (Core):** possible, but the persistence wrapper does it without changing Core's
  tested write ordering.

## References

- SPEC 5.1; ADR 0063, 0070, 0080, 0082, 0100
- Beads: folio-72m.20

# 0346. Deleted files: a 3 s grace window, renamed away is deleted

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3

## Context

SPEC 5.4: "if it reappears within a few seconds, treat as a modification". Editors and agents save by delete + create or
rename away + rename back; a notice for each would be noise. The monitor already folds gaps under 300 ms into one
`Changed` (ADR 0340), so the machine sees `Deleted` only after the file has been missing for 300 ms.

## Decision

- `DocumentChangeOptions.DeleteGracePeriod` = 3 s, counted from the monitor's `Deleted` event (about 3.3 s after the
  delete). A `Reappeared` or `Changed` inside it cancels the deletion and is handled as a modification (reload or notice).
- After it, a `Deleted` notice (Keep open as unsaved, Close). `RenamedTo` from the monitor is shown ("renamed to b.md");
  otherwise renamed away is handled exactly like deleted.
- A file that reappears later replaces the notice with whatever its content calls for (nothing if it is the same).
- During the grace period and while the notice is shown, Save asks and autosave does not write, so Folio never
  recreates a file the user has not decided about. Keep open as unsaved marks the buffer's baseline unknown (dirty until
  saved; saving recreates the file).

## Consequences

Tested with the fake clock and the monitor fakes (delete + create inside and outside the window) and once on the real
file system. Revisit 3 s if slow tools (network drives) need longer.
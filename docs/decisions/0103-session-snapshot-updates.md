# 0103. Session snapshots are built on the UI thread and coalesced per dispatcher turn

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`SessionStore.Update` (ADR 0080) never touches the disk and debounces writes (1 s quiet, at most 5 s). Someone still
has to notice every change and build a `SessionSnapshot` from view models that live on the UI thread. Edits and
scroll updates can arrive dozens of times per second.

## Decision

- `SessionCoordinator` subscribes to: the window list, `MostRecentWindow` (activation), each window's tab list (add,
  close, reorder, move between windows), `ActiveTab` and `Placement`, and each tab's `DocumentChanged`, `IsDirty`,
  `ViewMode`, `ViewState` and `FilePath`. Tabs and windows that leave are unsubscribed.
- Any change posts one `Push` to the UI dispatcher unless one is already queued; `Push` builds the snapshot and calls
  `Update`. A burst in one dispatcher turn (typing, a scroll stream, a merge of many tabs) costs one snapshot.
  Building is cheap: it references the immutable `TextDocument` snapshots and copies no text.
- No timer-based throttle is added on top: the store's debounce already limits disk writes, and a snapshot is a few
  small records per tab. Revisit if profiling with many tabs (M8) shows the per-turn build matters.
- `hotExit` changes from settings (including external edits to settings.json, ADR 0052) go straight to
  `SessionStore.HotExitEnabled`, which is thread safe.
- Every write is logged (`Folio.Session`): failures and diagnostics as warnings, the counts at debug level.

## Consequences

- The session on disk trails the UI by at most the store's debounce (5 s under continuous change); a crash loses at
  most that much.
- Updates stop while an exit is in progress and resume if the exit is cancelled (ADR 0101).

## Alternatives considered

- **Snapshot only at exit:** a crash would lose everything since launch.
- **Build snapshots off the UI thread:** view models are UI-thread objects (ADR 0063).

## References

- SPEC 5.1; ADR 0052, 0063, 0080, 0101
- Beads: folio-72m.20

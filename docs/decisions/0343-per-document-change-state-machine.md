# 0343. Per-document change state machine: pure, effects out, five notice kinds

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3

## Context

SPEC 5.4 lists what an open document does when its file changes: reload when clean and auto-reload is on, a notice
when it is off, never reload a dirty buffer, a grace window for deletions, notices for unreadable files, and "Keep mine"
making the next save ask. The monitor (ADR 0340) reports confirmed `FileChange` events; something has to turn them,
plus the buffer's state, into actions. It must be testable without real timers and without WPF.

## Decision

- `Folio.Core.Changes.DocumentChangeStateMachine`, one per open document. It is pure: it reads the time from an injected
  `TimeProvider`, owns no timer, and is not thread-safe (the UI thread drives it). The host calls `ProcessDue` at
  `NextDue`.
- Inputs: `OnFileChange(change, decodedContent, buffer)`, `OnBufferChanged`, `OnSynced(disk)` (save, revert, reopen),
  `OnReloadCompleted(outcome, buffer)`, the user's answers (`Reload`, `KeepMine`, `KeepOpenAsUnsaved`, `Dismiss`),
  `SetAutoReload`, `MarkDiverged`. Each returns effects in order: `ReloadRequested(content, isExplicit)`,
  `DiskAdopted(content)`, `NoticeChanged(notice?)`.
- Notice kinds and actions (`ExternalChangeNotice`, the banner's model for folio-e33.5):
  - `ChangedOnDisk` (clean, not auto-reloaded): Reload, Show changes, Keep mine.
  - `Diverged` (dirty, or kept before): Show changes, Reload (the view model asks first), Keep mine.
  - `LineEndingsOnly` (same lines, other terminators or encoding; the diff would show "No differences"): Reload, Keep mine,
    with a sentence saying what differs.
  - `Deleted` (also renamed away, with the new name): Keep open as unsaved, Close.
  - `Unreadable` (locked, binary, too large): Dismiss.
- `RequiresOverwriteConfirmation` is true while the buffer is diverged, a change or deletion notice waits, or a deletion is
  inside its grace period. The view model mirrors it into the existing `DocumentTabViewModel.IsExternallyChanged`, so the
  existing Save prompt ("File changed on disk ... Overwrite") and the autosave block apply without new dialogs.
- Dismissing an unreadable notice whose disk content is known to differ (binary, too large) makes the buffer diverged.

## Consequences

Every rule is unit tested on a fake clock (`DocumentChangeStateMachineTests`) and with the monitor engine's fakes
(`ChangePipelineTests`). The machine knows nothing of the page; how a reload is applied is the host's job (ADR 0347).
Revisit if the banner task needs states the five kinds cannot express.
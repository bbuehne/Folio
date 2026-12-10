# 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`SessionStore.RestoreAsync` (ADR 0080) returns per-tab outcomes but leaves the shell to decide what each one becomes
in the UI. ADR 0063 defines "dirty" as "differs from the baseline", yet a restored buffer has no in-memory baseline:
the store keeps the edited text, not the file it was based on. The command line of a restoring launch may also name
files (folio-72m.20 brief).

## Decision

- `SessionCoordinator` (`Folio.ViewModels.Session`) restores. It reads every file the tabs need concurrently, then
  creates windows and tabs in one UI-thread pass, so a window never appears half-filled. Then
  `CompleteRestore()`, then it starts observing (ADR 0103). It never throws for file problems; each becomes one
  sentence in `SessionRestoreReport.Notices`, shown in one message after startup has finished.
- Per outcome: `Clean` reopens the file (a load failure is a notice). `DirtyRestored` opens the buffer as a dirty tab.
  `Missing` opens nothing and adds a notice. `BufferUnavailable` with a path reopens the file from disk and says the
  unsaved changes were lost; without a path (untitled) it is only a notice.
- **Dirty baseline** (`DocumentTabViewModel.CreateRestored`): untitled tabs use the empty document, so restored text
  is dirty. A file tab re-reads the file; if its length and SHA-256 equal the buffer's original `DiskState`, that
  snapshot is the baseline (undoing the edits makes the tab clean). Otherwise (changed, missing, unreadable) the
  baseline is unknown and the tab stays dirty until it is saved or reverted (`IsBaselineUnknown`).
- A file that **changed** while Folio was closed also gets `IsExternallyChanged = true`, so Save asks before overwriting
  (ADR 0063) until the M3 change monitor offers the real diff. Missing and unreadable files only get a notice.
- **Recovered buffers** (written after the session, ADR 0080): one whose tab id matches a session tab replaces that
  tab's content (it is newer); the rest open as dirty tabs in the window that will be active. A buffer for a path
  that is already open is skipped with a log entry, since two tabs never show one file (ADR 0063 amendment).
- Tab ids are `DocumentTabViewModel.Id` formatted `"N"`; restored tabs keep them. Untitled numbers are kept and the
  app counter is raised above them; duplicates get the next free number. Unknown view-mode names and modes a
  format does not offer become Raw. A lost active tab falls back to its nearest left neighbour, else the first tab.
- `DocumentTabViewModel.ViewState` (caret, first visible line, opaque blobs) is restored and persisted. Nothing
  consumes it yet: the Monaco and preview integrations (folio-7aq.3 and later) must read it on first show and set it.
- **Startup order:** the shell starts `RestoreAsync` before the WPF application exists, restores before opening
  command-line targets, and only then lets queued open requests from other launches run. So command-line files open
  in the restored most recent window, like any later single-instance open. `--new-window` still opens a new window;
  with no targets it adds an empty window next to the restored ones. No session and no targets: one empty window.

## Consequences

- A restored tab is never shown clean unless the file on disk is byte-identical to what the edits were based on.
- One modal message at startup when something could not be restored; none when all is well.
- The read of each dirty tab's file doubles the disk reads for restored dirty tabs (once in Core, once here).

## Alternatives considered

- **Store the baseline text in the buffer file:** doubles buffer size; the file on disk is usually the baseline anyway.
- **Treat every restored file tab as dirty:** simpler, but undo back to the file would never make it clean.
- **Open command-line files in a separate new window:** surprising, and inconsistent with later single-instance opens.

## References

- SPEC 5.1, 5.4, 5.9; ADR 0063, 0070, 0080, 0081, 0082, 0101, 0102, 0103
- Beads: folio-72m.20

## Amendment (folio-72m.24): wording of the restore notice

Seen in `docs/screenshots/m1/restore-notice-*.png` the first version quoted full temp paths in the middle of sentences
and leaked Core's internal reason ("the buffer file failed its hash check"). Now: a lead sentence ("Folio could not bring
back everything from your last session."), then one paragraph per problem: what happened to the file by its name, the
full path on its own line, and what the user can do or what Folio did ("If the file was moved, open it from its new
place", "The file was reopened as it is on disk, without those changes", "Saving asks before it overwrites the newer
file"). A damaged, missing or unreadable saved copy is said in words; a reason Core gives that is not recognised stays
in brackets so nothing is hidden. The title stays "Restoring the last session".

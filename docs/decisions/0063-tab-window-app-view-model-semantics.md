# 0063. Tab, window and app view model semantics

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.1 to 5.4 describe tabs, windows, close prompts, Save/Save As/Revert and the dirty and "externally changed"
markers, but leave many details open: what exactly "dirty" means, which formats offer which views, what happens to
a window with no tabs, how a batch save fails. These choices decide whether a user can lose data, so they are
written down here (ADR 0014, 0016, 0031 and 0034 supply the document model underneath).

## Decision

**Seams.** The shell implements `IDialogService`, `IUiDispatcher`, `IClipboard`, `IThemeService` and
`IWindowManager` (namespace `Folio.ViewModels.Shell`). Names follow the task brief; ARCHITECTURE 2 calls two of them
`IClipboardService` and `IWindowService` and lists more seams (`IShellIntegration`, `IWebSurfaceFactory`) that
later tasks add. `IThemeService` reports only light/dark for now.

**Dirty.** A tab is dirty when its snapshot's `Text` or `Encoding` differs (ordinal) from the *baseline*: the
snapshot last loaded from or saved to disk, or an empty document for an untitled tab. Undo back to the baseline
text is clean again. Line structure alone does not count (same bytes). An untitled tab with no text is clean, so
closing it never prompts.

**Saving.**
- Save on a clean file-backed tab writes nothing (agents watch these files; do not touch the timestamp).
- Save on an untitled tab runs Save As. Save As overwrites the picked path (the dialog already asked).
- Save on a tab whose `IsExternallyChanged` marker is set asks "Overwrite?" first (SPEC 5.4 "saving then asks to
  overwrite"). The marker itself is set by the M3 change monitor; here it is state plus this one guard.
- Failures (`DocumentSaveException`, `DocumentEncodingException`, I/O, access) show an error and change nothing:
  snapshot, dirty state, path and disk stay as they were. Cancellation is not an error.
- Edits that arrive while a save runs are kept; the tab stays dirty if they differ from what was written.
- Read-only documents (ADR 0016) cannot be edited, saved or "saved as" from the view model. The explicit
  encoding-conversion command ADR 0016 allows is a later task.
- Revert reloads from disk, asking first when dirty. Untitled tabs cannot revert.

**Views (SPEC 4).** Markdown, HTML, LaTeX and CSV/TSV offer Raw, Rendered and Split; every other text file offers Raw
only. Setting an unavailable mode throws; Save As into a format without a rendered view resets the mode to Raw. A new
untitled tab is Markdown (SPEC is silent; Folio is a Markdown tool). Default view mode is Raw; session restore sets
others.

**Close.** One implementation (`CloseGuard`) serves closing a tab, a window and exiting. It shows ONE prompt listing
all dirty documents. *Save* saves them in order and stops at the first that fails or whose Save As dialog is
cancelled; nothing closes, tabs saved before it stay saved. *Don't save* closes. *Cancel* keeps everything.
Closing the last tab leaves an empty window (the shell may show a start page); closing the last window raises
`AppViewModel.ShutdownRequested`.

**Open.** Paths are compared with the recent-list identity (ADR 0059; see the amendment below). A path open in any window is activated there
(and its window brought forward) instead of opened twice, also if the same file is requested again while it loads.
Binary, too-large and unreadable files show a message and open nothing. Opening records the path in `RecentStore`;
so does Save As.

**Windows.** `AppViewModel` tracks the most recently activated window (the shell calls `NotifyWindowActivated`);
single-instance opens go there unless `newWindow` is set. Moving a tab to another window or detaching it updates the
view models first, then calls `IWindowManager.TabMoved`; a window left empty by a move is closed. A window's only
tab cannot be detached. "Merge all windows" moves every tab into the most recent window (after its own tabs,
others in creation order).

**Threading.** View models are UI-thread objects. Core events (recent list, theme) are marshalled with
`IUiDispatcher.Post`.

## Consequences

- No path through the view models discards a buffer without an explicit Don't save or Revert confirmation.
- The shell's close handler must call `WindowViewModel.CloseAsync`, cancel the native close, and close the view only
  through `IWindowManager.CloseWindow` (documented on the interface).
- Save As onto a path another tab has open is refused (see the amendment below).
- The binary-file message does not yet offer "Open with default app" (SPEC 4): that needs `IShellIntegration`.

## Alternatives considered

- **Dirty as a Core version counter (ARCHITECTURE 4.2 mentions `version != savedVersion` plus Monaco's alternative
  version id):** needs the bridge session (folio-7aq.1). Comparing against the baseline text gives the same answer
  from data this layer already has and needs no page. The bridge session can still feed edits through `ApplyEdits`.
- **Continue saving the remaining tabs after one fails:** more data saved, but several error dialogs and a half-closed
  state; stopping at the first failure is simpler to reason about.
- **Close the window when its last tab closes:** common in browsers, but surprising in an editor that may be
  the user's only window.

## References

- SPEC 4, 5.1, 5.3, 5.4
- ARCHITECTURE 2, 4.2, 4.3, 7
- ADR 0014, 0016, 0019, 0031, 0034, 0058
- Beads: folio-72m.7

## Amendment 2026-12-09 (folio-72m.19)

- **Path identity.** Tabs, the open pipeline and the in-flight open table use `RecentPath.Normalize` (after
  `Path.GetFullPath` makes a relative path absolute), compared `OrdinalIgnoreCase`: the same file spelled with a
  `\\?\` prefix, forward slashes, `.`/`..` segments or a trailing separator is one tab and one recent entry. A path
  that cannot be normalized throws `ArgumentException` from `OpenDocumentAsync`; a tab path that cannot be
  normalized never matches anything. Like ADR 0059 this does no disk access, so 8.3 names, junctions and subst
  drives are still different identities.
- **Save As onto an open path: refuse.** If another tab (any window) already shows the chosen path, Save As writes
  nothing, shows an error naming the other tab ("Could not save ..."), activates that tab and its window, and
  returns false; the saving tab keeps its identity and buffer. Saving a tab onto its own path (any spelling) is
  allowed. Rejected alternatives: *merge* (silently discarding or overwriting one of two buffers risks data loss
  and has no obvious right answer) and *close the other tab* (destroys its unsaved edits). The check runs after
  the dialog returns and before any write; a tab that opens the same path during the write itself is not guarded
  (the open pipeline sees the old path until the save completes).
- **Command failures.** `ICommand.Execute` is `async void`: an exception would be rethrown on the UI
  synchronization context and end the process. `FolioCommand` now catches it, ignores cancellation, raises
  `FolioCommand.Failed` and the registry's failure reporter (the app wires it to `IDialogService.ShowErrorAsync`,
  title `"<command>" failed`, message the exception message). A reporter or handler that throws is swallowed and
  traced so the safety net cannot itself crash. `ExecuteAsync` (palette, bridge) still propagates exceptions to its
  caller.
- **Test seams.** `DocumentTabViewModel.SaveWriter` / `SaveAsWriter` (internal, visible to the test assembly)
  replace the write so a test can hold a save mid-flight deterministically.

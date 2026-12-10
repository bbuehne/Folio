# 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.6

## Context

SPEC 5.7 asks for Find in Files on Ctrl+Shift+F, text and regex, include/exclude globs. The Core engine (ADR 0503) starts a
run per query and cancels the previous one through `FindInFilesSession`. The panel has to decide when a search starts and
what the query starts as.

## Decision

- Command `search.findInFiles` ("Find in Files", category Search, default gesture `Ctrl+Shift+F`) opens the most recent
  window's panel and asks the shell to focus the query box with its text selected. With a string argument (scripts, tests)
  that text is the query.
- Without an argument the query is seeded from the active tab's **editor selection, as last reported** in the tab's view
  state (`view.state`, the `monaco` blob, ADR 0131) when it is non-empty and on one line; the text is cut from the Core
  document at those columns (`EditorViewStates.SingleLineSelectionText`). A seed different from the current query replaces
  it and searches at once. No new bridge request is used: the page throttles `view.state`, so a selection made a moment
  before the key press may not be seen yet (then the previous query stays). A multi-line selection is never a query.
- Typing in the query or changing an option (case, whole word, regex, include, exclude) starts a search after 300 ms of quiet
  (`FindInFilesViewModel.TypingDelay`); Enter searches at once. Each search goes through the panel's one `FindInFilesSession`,
  so it cancels the one before (ADR 0503). An empty query, or no open folder, clears the results instead of searching.
- Reopening the panel with a query but no results (for example after the folder changed while it was closed) searches again.
- The search root is always the window's `WorkspaceRoot`; when it changes (folder opened, closed, replaced) the results are
  dropped and, if the panel is open, the query runs again in the new folder. Without a folder the panel says to open one and
  offers an Open Folder button.
- `ExcludedDirectoryNames` and `UseIgnoreFiles` keep their engine defaults (ADR 0508).

## Consequences

- The command palette lists Find in Files with its shortcut; the `Ctrl+Shift+F` reservation in the palette tests became an
  assertion that this command owns it.
- The seed can lag the editor by the `view.state` throttle; acceptable for a convenience, and no stale text is invented:
  positions outside the current document give no seed.
- The selection seed is unit tested on the view state; it was not exercised end to end with a real editor selection.

## Alternatives considered

- **A new page request for the selected text:** exact, but a bridge change (not allowed for this task) and a round trip on
  every Ctrl+Shift+F.
- **Search only on Enter:** simpler, but slower to use; the engine is cancellable and fast (ADR 0501), so search-as-you-type
  costs little.

## References

- SPEC 5.7; ADR 0131, 0501, 0503, 0505, 0507, 0508; Beads folio-y2u.6

# 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.6

## Context

The window has one left column, the workspace sidebar (ADR 0520), shown only while a folder is open. Find in Files needs a
place that also exists without a folder (to say "open a folder"), and Quick Open (folio-y2u.3) is built at the same time and
also touches the window's menus and keys.

## Decision

- The panel (`Controls/FindInFilesPanel`, a UserControl) sits in the same grid column as the tree. While it is open it takes
  the pane and the tree is hidden (`WindowViewModel.ShowsWorkspaceTree`); the column is shown while either is
  (`ShowsLeftPane`) and keeps the width the user dragged it to. Closing the panel gives the pane back to the tree.
- Contents: the query with three toggles (Aa match case, underlined ab whole word, .* regex), "Files to include" and "Files to
  exclude" (comma-separated globs, `PathGlobSet`), an error line (invalid regex with the parser's message), a status line
  (searching, counts, stopped at 10,000, cancelled, no matches), a detail line (skipped binary, over 10 MB and unreadable
  files, folders that could not be listed, files where the regex timed out), and the results tree. Fluent brushes only.
- The results tree reuses `WorkspaceTreeView` rows: double click, Enter or UI Automation Invoke on a match opens it, as in
  the folder tree. File rows fold and unfold through the tree itself (double click, arrow keys, ExpandCollapse). A single
  click only selects.
- Keys: Ctrl+Shift+F is a window key binding from the command registry and is offered to the editor's key routing like the
  other command gestures (ADR 0136); Enter in the query searches now; Escape cancels a running or scheduled search, and when
  nothing runs it closes the panel.
- Entry points: File > Find in Files..., the command palette, and a search button in the sidebar header.
- UI Automation: the panel is a Pane named "Find in Files" (`FindInFilesPanel`); `FindQuery`, `FindMatchCase`,
  `FindWholeWord`, `FindRegex`, `FindInclude`, `FindExclude`, `FindError`, `FindStatus` (live region), `FindDetail`,
  `FindResults`, `FindClose`. File rows are named "path, N matches", match rows "Line N: preview".

## Consequences

- Only one of tree and search shows at a time, as in VS Code's side bar. A narrow pane clips long previews, so a match row
  drops its indentation and, when more than 24 characters come before the match, keeps only the last 14 or fewer (from a
  word start when there is one) after an ellipsis. The row's tooltip and accessible name keep the whole preview line.
- Not verified with real keyboard input (UI tests run in no-activate mode and use UI Automation): the Ctrl+Shift+F key from
  the editor, Enter and Escape in the panel. The view model behaviour behind them is unit tested.

## Alternatives considered

- **A bottom panel (Visual Studio style):** more room for previews, but a new layout row and splitter in a file the Quick Open
  task edits at the same time, and a second place for the eye to go.
- **Tree and search stacked in the column:** both cramped at the default width.

## References

- SPEC 5.7; ADR 0136, 0520; Beads folio-y2u.6, folio-y2u.3

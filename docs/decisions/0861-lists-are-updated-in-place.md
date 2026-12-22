# 0861. Lists that follow an agent's writes are updated in place

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-927.4 (folder tree), folio-927.5 (Problems, Backlinks, LaTeX problems, Outline)
- **Builds on:** [ADR 0520](0520-workspace-tree-semantics.md), [ADR 0530](0530-outline-panel-scope-extraction-and-placement.md),
  [ADR 0203](0203-latex-build-ui-and-errors.md), [ADR 0845](0845-link-checker-and-backlinks.md)

## Context

Folio is a window onto files that agents rewrite, so its lists change while somebody is reading them.

- The folder tree kept its rows, but a file that appeared or went moved every later row one place, one collection change each.
  Saving through a temp file in a folder of 3,000 files raised 2,999 changes (measured by the new test on the old code).
- Problems, Backlinks and the LaTeX problems were cleared and filled again on every update, and the Outline panel replaced all
  its elements. The selected row, the keyboard focus and the reading position were gone each time.

## Decision

**One rule for all: an entry that is still there keeps its row, and the row is told the new facts.** `ListSync` (ViewModels) does
it for the four host lists; the Outline is part of the editor page, so `matchHeadings` in `outlinePanel.ts` is the same rule in
TypeScript.

- **Identity** says what makes an entry the same one; the line number is never part of it. The strictest key is tried first and
  a looser one only for what is left:

  | List | Same entry when equal |
  |---|---|
  | Folder tree | folder or file, and name; then the name without letter case (by the platform's rule) |
  | Problems | document, kind, target and source text; then without the source text |
  | Backlinks | document, target, fragment and source text; then without the source text |
  | LaTeX problems | severity, kind, file, message and source text; then without the source text; then without the numbers in the message (TeX writes line numbers and widths into it) |
  | Outline | level and text; then the text |

- **Equal entries** (the same broken link three times, "Example" in every section) are matched as one edit leaves them: from the
  top as long as the lines are the same, the rest counted from the end. An edit above, between or below them, and one of them
  removed, all give the right rows. With several edits at once the match can pick the wrong one of two entries that read the same.
- **Fewest changes:** one removal per entry that went, one insertion per new one, and a move only for rows outside the longest
  run that is already in order. A list of which nothing stays is cleared once. An entry whose facts changed raises only its row's
  property changes.
- **Selection** is in the view models (`SelectedProblem`, `SelectedBacklink`, `SelectedDiagnostic`). It stays with its row. When
  the entry is gone, the row that took its place is selected (the one after the nearest earlier row that stayed, else the last
  one); nothing is selected when the list is empty, and Folio never selects a row when none was. In the folder tree a removed
  file still leaves no selection, as before: commands such as Delete act on the selected file, so it must not slide to another.
- **Keyboard focus:** rows that stay keep their WPF container, and so the focus. When the focused row itself goes, WPF gives the
  focus to the window; `ListFocusKeeper` gives it to the newly selected row, or to the empty list, and only if the focus was on
  the removed row. The Outline does the same in the page; its empty list gives the focus to the panel's Hide button.
- **Another document** starts a new list: Backlinks when the active file changes, the Outline when another document or language
  opens.
- **A rename on disk** is one removal and one insertion. A listing cannot tell a rename from a delete and a new file, and the
  common one (a temp file renamed onto the real one) must keep the real file's row.

## Consequences

- A temp file that comes and goes costs the tree one insertion and one removal, whatever the folder's size.
- Proven by tests: `ListSyncTests` (500 random lists against a list built anew, with the least number of changes), the tree with
  3,000 files and with a mixed batch, the view models, the real WPF lists (`ListsKeepTheirPlaceTests`: same selected item and
  container), and the page's outline (Vitest).
- Not verified: the focus in an activated window (tests never take it; `ListFocusKeeper` is tested with a stand-in focus) and a
  screen reader.
- The rows above the visible part are not used as an anchor: when problems are added or fixed above it, the list shifts by them.

## Platforms

- **Logic:** `ListSync` and the identities are in ViewModels, without WPF types. The Outline's are in the web layer.
- **Platform services:** none. `ListFocusKeeper` is WPF only.
- **macOS:** same view models; the native list needs its own answer to a focused row that goes.
- **iOS companion:** a list bound to the same view models gains the same; no keyboard focus to keep in most cases.
- **Data and protocol:** nothing stored or sent.
- **Web layer:** plain DOM, works in WKWebView. `Element.moveBefore` is not used because WebKit may not have it.
- **Linux (later):** names that differ only in letter case are two rows: the exact name is tried first.

## Alternatives considered

- **Clear and refill, then select the old row again:** loses the container, the focus and the scroll position in between, and a
  screen reader reads the row again.
- **The line number as identity:** every line moves when an agent inserts one at the top.
- **A range or reset notification for big changes:** WPF's collection view does not take ranges, and a reset loses what this
  decision keeps.

## References

- SPEC 5.4, 5.7; Beads folio-927.4, folio-927.5
- WPF moves the focus of a removed element at input priority: `KeyboardDevice.ReevaluateFocusAsync`,
  https://github.com/dotnet/wpf/blob/release/10.0/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Input/KeyboardDevice.cs

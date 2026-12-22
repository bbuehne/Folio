# 0140. Tab drag: reorder, tear off, move between windows

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-72m.10

## Context

SPEC 5.1 asks for tabs that can be dragged:

- to reorder them within a window;
- out of the window, to make a new window;
- onto another Folio window, to move them there;
- and "Merge all windows" as a command.

ADR 0063 already settled the view-model side: `AppViewModel.MoveTabToWindow`, `DetachTab` and `MergeAllWindows`, and a window left empty by a move closes without a prompt. ADR 0130 settled that a moved tab's editor is recreated in the new window, not re-parented.

What was left open: how the shell turns mouse movement into one of those calls, where a torn-off window goes, and how to test it without real input (ADR 0072).

## Decision

**Mouse capture, not OLE drag and drop.**

- `DocumentTabControl` starts tracking on a left press on a tab header. A press on the close button does not count.
- Once the pointer passes the system drag threshold (`SystemParameters.MinimumHorizontal/VerticalDragDistance`), the control captures the mouse. Moves and the release outside the window still arrive.
- Escape or lost capture cancels. Nothing changes.
- OLE `DoDragDrop` was not used. It is modal, and it has no drop target for "outside every window", which is what tear-off needs.

**The rules are in one class without WPF input: `TabDragTracker`.**

All points are screen device pixels, so windows on monitors with different DPI compare correctly. For a point after the threshold, in this order:

1. Over another Folio window's tab strip (its strip, plus 12 DIP above and below): move there, at the insertion slot under the pointer.
2. Within 40 DIP of the source strip: reorder. Beside the strip, the slot is clamped to the first or last position.
3. Anywhere else: tear off at the point.

An empty window has no strip. Its whole client area accepts a drop, at index 0.

**Index math.**

- The insertion slot is the number of tabs whose horizontal centre is left of the pointer (0 to tab count).
- For a reorder, the new index is `slot > sourceIndex ? slot - 1 : slot`. A drop on the tab's own slot changes nothing.

**Hit-testing other windows.**

- `WindowManager.StripAt` uses `WindowFromPoint`, then the root window, so it gets real z-order.
- It matches the root against Folio's visible, non-minimized windows, and asks that window's `DocumentTabControl` for its strip and tab bounds in screen pixels.

**Insertion indicator.**

- A 2 DIP accent bar (`TabInsertionAdorner`) is drawn in whichever strip is under the pointer.
- It is hidden while the pointer is in tear-off territory.
- There is no floating image of the tab (a "ghost"). That is polish; see Consequences.

**Carrying out a drop: `TabDropHandler`.** It only calls the view models, so a drag behaves exactly like the commands:

- **Reorder:** `WindowViewModel.MoveTab`, then the tab is activated.
- **Move:** `AppViewModel.MoveTabToWindow(tab, target, index)`, then the target window is activated (in no-activate mode it is only recorded as most recent, ADR 0114).
  - If it was the source window's last tab, the source window closes. There is no prompt: the tab moved, it did not close.
- **Tear off:** `AppViewModel.DetachTab(tab, placement)` opens a new window at `placement`.
  - Placement is the drop point, converted to DIPs with the scale of the monitor under it, minus the grab offset. The grab offset is the pointer's offset from the source window's top-left corner, minus the dragged tab's offset from the first tab. This puts the new window's only tab under the pointer.
  - The window gets the source window's normal size.
  - `WindowPlacement.FitTo` keeps it on a monitor.
  - Like session restore (ADR 0102), the window is positioned before `ShellActivation.Show`.
- **Tear off of a window's only tab:** the window itself moves there. A new window would be identical, and `DetachTab` refuses it (ADR 0063).

**Merge.**

- `MergeAllWindows` no longer activates each moved tab on the way.
- Each activation would show the tab and so create its editor (ADR 0130), only for the next tab to hide it.
- Only an empty target window activates the first tab it receives.

**Guard.**

- `MoveTabToWindow` now checks that the target is an open window *before* removing the tab from its source.
- Before this change, a move into a closed window threw after the tab had left its old window, so the tab belonged to no window.

**Keyboard.**

- Ctrl+Shift+PageUp/PageDown (move left/right) and Window > Move Tab to New Window / Merge All Windows cover the same operations without a mouse.
- The drop indicator has no UIA name: it only exists during a mouse drag.

**What follows a move, unchanged:**

- Core keeps the text, dirty state, read-only state, view mode and view state, because they live on the tab view model.
- `--wait` trackers watch every window's tabs and check after the move settled (`WaitTracker`).
- The session snapshot is rescheduled by the windows' and tabs' collection changes (ADR 0103).

## Testing (ADR 0072: no real input)

- `TabDragTests`:
  - the tracker with synthetic points and fake window bounds: threshold, slot and index math, tear-off distance, other window's strip, empty window, cancel;
  - tear-off placement at 150 % scale with `FitTo`;
  - the drop handler on real view models;
  - a real `DocumentTabControl` in a non-activating window, driven through `BeginDrag`/`DragTo`/`DropAt` with points computed from its own tab bounds: indicator position, reorder, tear-off, cancel, indicator moving to a second window's strip.
- `TabEditorTests`: a moved tab gets a new editor in the target window with Core's text, the view state and the edit typed just before the move (ADR 0141).
- FlaUI `TabMoveTests`:
  - Move Tab to New Window and Merge All Windows through the menu, on Folio.exe;
  - `--wait` survives a move.

## Consequences

- **Not tested end to end:** a real mouse drag, real capture, and `WindowFromPoint` against real overlapping windows. These need foreground input, which tests must not send. The pieces either side of them are tested: the event handlers only convert `MouseEventArgs` to screen points and call the tested entry points.
- **Mixed-DPI placement** uses the same "DIPs of the window's own monitor" convention as session restore (ADR 0102). Dropping across monitors of different scale has not been tried on real hardware here (one monitor).
- **No ghost image** follows the pointer outside the window. Feedback outside a strip is the absent indicator. A ghost (a non-activating layered popup) can be added later without changing the decision logic.
- A tear-off drop over another application's window still tears off. Folio does not know what is under it beyond its own windows.

## References

- SPEC 5.1; ADR 0063, 0072, 0102, 0103, 0114, 0130, 0141.

## Addendum 2026-12-21: dropping on a strip that wraps onto several rows (folio-5xd.5)

- **Problem:** the insertion slot was counted from the pointer's horizontal position alone, so on a strip with two or more rows the
  tab landed in the wrong place and the indicator was drawn on the wrong row.
- **Decision:** `TabInsertionGeometry` (pure, on rectangles) finds the **row under the pointer's height** first, then the slot among
  that row's tabs by horizontal position. A row is a run of consecutive tabs whose centres share a vertical extent (a selected tab
  drawn a little higher stays in its row). WPF's tab panel puts the row of the selected tab next to the content, so rows are found by
  height, not by order. Above all rows: the top row; below all: the lowest; in a gap between rows: the nearer, the upper on a tie.
  The result is the slot plus a mark (`MarkTab`, `MarkAfter`): the end of one row and the start of the next are the same slot, so the
  bar is drawn against the tab on the pointer's row. One row, scrolling strips and other windows' strips behave as before; the
  tear-off distance and the strip area are unchanged.
- **Right to left:** the strip reports its flow direction; the slot counts tabs whose centre is right of the pointer and the bar is
  drawn on the matching edge. Before, a right-to-left strip counted left to right, so this is no worse. Not tried with a real
  right-to-left layout.
- **Tests changed:** the control test that dropped on the last tab of a three-tab strip used the first row's height with a pointer
  over the last tab's column; with the fixture's tabs wrapped onto two rows that only passed because height was ignored. It now
  points at the last tab's own row.
- **Platforms:** the geometry is plain rectangles and has no WPF types beyond `Rect`/`Point`, so a macOS shell reuses the rule
  unchanged; desktop only (the iOS companion has no tab strip to drag).

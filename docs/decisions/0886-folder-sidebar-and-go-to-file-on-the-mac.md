# 0886. The folder sidebar and Go to File on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Folio for Mac could open files one by one only. The folder tree and Quick Open have their logic in `Folio.ViewModels`; the views are WPF.
- MAUI on the Mac has no tree control. A native list with a drawn indent does the same job and reads well with VoiceOver.
- WebKit takes keys for a text field only if the field gets the focus while the page has the keyboard (ADR 0850). Every view of the Mac's
  own that takes the keyboard therefore has to see to the page it takes it from.
- Found while testing: letters typed right after Return in Go to File went into the document shown before, because closing the panel gave
  that one the keyboard until the new file was there.

## Decision

- **Rows:** `WorkspaceTreeRows` (`Folio.ViewModels`) turns the tree into the flat list of visible rows, with the moves of the arrow keys.
  The Mac view, `FolderTree`, is a `UITableView` that only draws rows and passes on keys and clicks.
- **Clicks:** as on Windows. One click chooses, a double click opens; one click on the arrow opens or closes a folder. An accessibility
  press opens.
- **Keys:** arrows, Home, End, Page Up, Page Down, Return, F2 and Command+Delete, in the tree only. The same commands are in a Folder menu
  without their keys: from the menu bar, Command+Delete would delete a file while the user types.
- **Width:** 260 points, fixed.
- **Delete** moves to the Trash, after the question of the shared logic.
- **Go to File (Command+P)** is a panel inside the window, not a window or a popover: the keyboard stays in one window. It closes on
  Escape, on a click beside it, when a menu command runs, and when the keyboard goes elsewhere.
- **A file opened from the tree or from Go to File gets what is typed from that moment on.** A hidden text view holds the letters until
  the file is shown, then they go to it. If the file does not open they are dropped; they never go to the document shown before.
- **A page that loads again after a crash** keeps early keys too, as at its first load.
- **A page that becomes ready** does not take the keyboard back from the sidebar or the panel.

## Consequences

- Whether the sidebar is shown and the three filters are not remembered after a restart. That is the shared logic, and the same on Windows.
- Tested by hand on macOS with a test copy, by accessibility presses and real key events: opening, moving, renaming, new file, new folder,
  Trash, hidden files, changes from outside, restore after a restart, Go to File with and without a folder, typing at once, dark theme.
- **Not tested:** the context menu, a real mouse (double click, click on the arrow, click beside the panel), F2 as a key, Reveal in Finder,
  a folder dropped on the Dock, VoiceOver, two windows, letters typed for a file that then does not open.
- No automated test covers the Mac views. `WorkspaceTreeRowsTests` covers the rows and moves.

## Platforms

- **Logic:** `WorkspaceViewModel`, `WorkspaceTreeRows` and `QuickOpenViewModel`, portable.
- **Platform services:** `IWorkspaceShell` (`MacWorkspaceShell`), `IRecycleBin` (`MacTrash`), `IQuickOpenPresenter` (`MacPanels` since ADR 0893).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** not applicable; `WorkspaceTreeRows` would serve a list there.
- **Data and protocol:** nothing new. `Info.plist` names folders, so Finder can open one with Folio.
- **Web layer:** unchanged.
- **Linux (later):** `WorkspaceTreeRows` serves any toolkit without a tree control.

## Alternatives considered

- **Nested MAUI layouts for the tree:** every row a view, slow in a large folder, and no keyboard moves.
- **A popover for Go to File:** another window with its own keyboard, and an animation during which keys have no place to go.
- **Give the keyboard back to the old document when the panel closes, always:** the fault described above.

## References

- SPEC 5.7, ADR 0540 (Quick Open), ADR 0850 (the Mac shell), ADR 0885 (the keyboard follows the shown tab)

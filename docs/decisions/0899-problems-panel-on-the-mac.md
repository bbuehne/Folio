# 0899. The Problems panel on the Mac, and panels that share the width

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.39

## Context

- The link check and the lists of problems and backlinks are shared code (ADR 0845). The Mac app had no view for them, so the two commands
  were in no menu.
- The history was the only panel at the right of the document. A second one needs a rule for a window too narrow for both. Windows has one,
  in shared code: `SidePanelLayoutPlanner` (ADR 0859). The Mac app used a simpler rule of its own.

## Decision

- **View > Problems (Control+Command+M) and View > Backlinks** open the panel at the right edge of the window, on that list. The same item
  closes it. The key was agreed with the Mac's list of shortcuts (ADR 0871).
- **Two buttons at the top change between the lists** and show how many entries each has. The kind of a problem is a word ("Broken link",
  "Note"), not a sign.
- **One click opens the file at the link,** as in the change history of the Mac app; Windows asks for a double click. With the keyboard,
  the arrow keys choose and Return opens, Tab goes to the text and Escape closes.
- **A click finds its row before the list takes the keyboard,** and chooses no other row. In the first version the keyboard came first, which
  showed the first row: in a scrolled list without a chosen row, the click then opened another file than the one under the pointer.
- **Rows are as high as their text.** A message wraps instead of being cut off.
- **When the keyboard comes before the check has finished,** the first row is chosen as soon as there is one.
- **The Mac app now uses `SidePanelLayoutPlanner`:** first the sidebar and the panels get narrower, then the panel opened first closes. The
  text keeps 320 points, and 520 in Split.
- **F6 includes the panel,** after the history (ADR 0898).
- The note about upper and lower case said that a link works on Windows. It now says Windows and most Macs, on both systems.

## Consequences

- In a narrow window the history can close when Problems opens, and the other way round. Before, the history took up to half of the room.
- Two faults of the page showed up here and are fixed apart from this record (folio-t17i): a jump to a line in Split view stopped halfway, or
  put the line at the top edge.
- Tried by hand on macOS with a test copy and a folder of 45 files, in light and dark: both menu items and both buttons; Up, Down, Home, End, Page Down,
  Return, Tab and Escape; a click on a backlink; a link repaired and a file added on disk while the panel was open, with the chosen row
  staying in place; the history and the problems together in Raw, and the history closing the problems in Split; F6 from the text to the rendered
  view with the panel open, from the panel to the folder and back; Control+Command+M opening and closing it; no folder open; a click with the
  mouse pointer in a scrolled list of 40 backlinks without a chosen row.
- **Not tried:** a person's own keyboard and mouse (keys and clicks were sent by a program), a second window, another folder opened
  while the panel is open, a folder with thousands of files, VoiceOver.
- `ProblemsPanelViewModelTests`, `LinkIndexTests` and `SidePanelLayoutPlannerTests` cover the shared logic, `MacListRulesTests` the keyboard
  and click rules of the list, `MacUserGuideTests` the guide. No automated test covers the Mac views.

## Platforms

- **Logic:** `ProblemsPanelViewModel`, `SidePanelLayoutPlanner` and `SidePanelOpenOrder` unchanged; one sentence in `LinkIndex`.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the same native list fits; on an iPhone as a screen of its own, since there is no room beside the text.
- **Linux (later):** its shell draws the lists its own way; the logic and the widths are shared.

## Alternatives considered

- **Keep the Mac's own rule for widths:** it knew one panel, and more are to come.
- **Draw the lists in a web page:** the folder, the search and the history are native lists, and a page would bring the keyboard rules of
  another web view.

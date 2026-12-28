# 0898. From one part of the window to the next on the Mac (F6)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.38

## Context

- Focus Next Region and Focus Previous Region (F6, Shift+F6; ADR 0821) did nothing in the Mac app: no view answered the request, so the
  commands were in no menu and not in the command palette.
- The order of the parts and what counts as shown are shared logic (`FocusRegions`). A shell has to say where the keyboard is and move it.
- A menu of the Mac could not show a function key: `MacMenuKey` knew characters and arrow keys. F8 (Next Change) was in the menu without
  its key and worked only from the page.

## Decision

- **Where the keyboard is, the Mac's own first responder says.** The window looks for that view and for the part it is in. Inside the
  editor page, the page says which of its parts has the focus.
- **The window asks `FocusRegions` for the next part and tries it;** a part that cannot take the keyboard is passed over.
- **The parts on the Mac:** Find in Files, or the folder; in the page the notice of a change, the text, the rendered view and the outline;
  the HTML page or the PDF; the history. Without a chosen row, the first row of the folder is chosen.
- **Passed over:** the tabs and the notices above the page. They are buttons of the Mac, which take the keyboard only through the Mac's own
  keyboard navigation. Panels that the Mac app does not have yet are not drawn.
- **A blue frame** round the folder and the history while a command gave them the keyboard, like the frame in the editor page. A chosen row has
  the same color without the keyboard, and the history can have no chosen row.
- **Both commands are in the Window menu, with their keys.** The menu now shows F1 to F12, so F8 and Shift+F8 also work outside the page.
- While a file is being opened, F6 does nothing: what is typed then belongs to that file (ADR 0885).

## Consequences

- One press moves one step, also from the page: the key does not count in the menu and in the page.
- An HTML page and a PDF show no frame when they get the keyboard.
- Tried by hand on macOS in a test copy in front, with keys sent by a program: F6 and Shift+F6 through folder, text, rendered view, outline
  and history in Markdown; folder, HTML page and history in HTML, with the arrow keys in the page afterwards; a PDF
  in Rendered and in Split, with the arrow keys afterwards; out of the box of Find in Files
  and back; the notice of a change; a letter typed in the text after coming from the folder, the notice and the outline; F6 held down;
  F6 with the command palette open, which closes it and moves on; F8 and Shift+F8, one change for each press, F8 also while the folder had the keyboard; F7 and F3 in the text;
  F2 in the folder.
- **Not tried:** a real keyboard, a second window, a function key that a user chose in the settings, VoiceOver.
- `FocusRegionsTests` covers the order, `MacMenuKeyTests` the function keys, `MacUserGuideTests` that the guide names the menu and the keys as
  they are. No automated test covers the Mac views.

## Platforms

- **Logic:** `FocusRegions` unchanged; `MacMenuKey` got the function keys.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** with a keyboard, the same way through the first responder.
- **Linux (later):** its shell finds the focused control its own way; the order is shared.

## Alternatives considered

- **Remember which part took the keyboard last:** a click, Tab or a closed panel moves it without a word, and the memory is then wrong.
- **Choose the newest version when the history gets the keyboard:** that opens the version in place of the document.
- **Give the tabs the keyboard:** a tab would need a view of its own that takes keys. Control+Tab changes tabs from everywhere.

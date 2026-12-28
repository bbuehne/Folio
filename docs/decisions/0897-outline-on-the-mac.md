# 0897. The outline on the Mac: a menu item with a key of its own

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.37

## Context

- The outline is part of the editor page (ADR 0530), so the Mac app had it already: its button and, as the page's own key, Control+Command+O
  (ADR 0871). It was in no menu.
- In a test copy the page got that key as one that repeats without end, and the panel opened and closed again and again. macOS does not
  report the release of a key while Command is held. The keys were sent by a program to an app in the background; what a real keyboard
  does there is not known.
- The page's own key does nothing while an HTML page has the keyboard: that is another web view.

## Decision

- **View > Toggle Outline**, between Toggle Sidebar and Local History. For HTML and LaTeX in Rendered it changes to Split, as on Windows (ADR 0534).
- **On a Mac Control+Command+O is the command's default key** (`MacShortcuts`), and the page has none. So the menu shows the key, the user
  can change or remove it, and one press cannot count twice. The page's buttons name no key there.
- **Windows is as before:** Alt+Shift+O is the page's key, and the command has no default (ADR 0534).
- **The page's key changes the panel once while it is held down.** The repeats are still kept from the editor. This is new on Windows too.
- **A heading picked while an HTML page is loading** is kept, and the page goes there when it has loaded, instead of to its old place.

## Consequences

- A shortcut that a user gave another command wins over this default, as everywhere (ADR 0866). Control+Command+O was refused for commands before.
- Tried by hand on macOS with a test copy: the menu item in Markdown, and in HTML and LaTeX from Rendered; the headings in the list;
  Control+Command+O three times, which opened, closed and opened the panel; Option+Tab from the text to the list, the arrow keys and Return,
  which moved the text and the HTML page to the heading.
- **Not tried:** a real keyboard and mouse (the keys were sent by a program to the app in the background), Control+Command+O while an HTML page
  has the keyboard, a heading picked while a page loads, VoiceOver.
- `MacShortcutTests` covers the key on both systems and that a user's own shortcut wins, `outlinePanel.test.ts` the key held down,
  `outline.spec.ts` that the page leaves the key alone on a Mac. No automated test covers the Mac views.

## Platforms

- **Logic:** one line in `MacShortcuts`; `DocumentTabViewModel.ToggleOutline` unchanged.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the panel is in the page; a button of the app would send `view.toggleOutline`.
- **Linux (later):** the page's own key, as on Windows, until its shell says otherwise.

## Alternatives considered

- **Only ignore the repeats in the page:** the panel then opened, but later presses counted as repeats too, and it did not close.
- **Keep the key in the page and in the menu:** a press that reaches both would open and close the panel.

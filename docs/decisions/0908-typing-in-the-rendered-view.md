# 0908. Typing in the rendered view: a short note with a button to Raw

- **Status:** Accepted (the owner chose the note over opening Raw by itself, 2026-12-28, q117)
- **Date:** 2026-12-29
- **Task:** folio-u9nm
- **Builds on:** [ADR 0733](0733-files-open-in-the-rendered-view-by-default.md) (files open in Rendered),
  [ADR 0851](0851-edit-menu-undo-redo-cut-copy-paste-select-all.md) (what the Edit commands do in each view)

## Context

- Markdown, HTML, LaTeX, tables, logs, notebooks and drawings open in Rendered. Nothing there takes text. Someone who clicked into the page
  and typed saw nothing happen, and nothing said why.

## Decision

- **A letter, digit or sign typed in the rendered view shows a note** at the foot of the page: "Rendered is for reading. To type, choose Raw
  or Split.", with the buttons **Go to Raw** and **Dismiss**.
- **Go to Raw** runs the same command as View > Raw View and puts the keyboard in the text. What was typed before is not entered: the
  person typed it without seeing where.
- **The note never takes the keyboard,** also not when one of its buttons is clicked with the mouse (WebKit would leave the keyboard with
  nobody then). The What changed bar does the same now, and gives the keyboard back to the view that is shown. The note is a status text for screen readers. It goes away with Dismiss, with Escape, when the view or
  the document changes, and 15 seconds after the last key, unless the pointer or the keyboard is on it.
- **Escape hides the note first** and clears the change marks with the next press.
- **No note** for keys that already do something (space, Enter, arrows, shortcuts), for an input method that is composing, in boxes of the
  page (the find bar, a log's filter, a table's filter), in Split and Raw, in the diff and history views, in a read-only document, and for
  pictures, which have no text.
- The page may ask the host for the command `view.raw` for this, also when the person took its shortcut away.

## Limits

- **HTML and PDF pages show no note.** They are drawn by a view of their own, which has no connection to Folio on purpose; HTML pages have
  boxes and scripts that use letters themselves.
- **Text entered without a key shows no note**, for example from the emoji panel. The page gets no event for it when nothing takes text
  (measured in WebKit).

## Tested

- **Automated:** `typingNote.test.ts` (which keys, how long, the keyboard), `typingNote.spec.ts` in Edge (click and type, the button, Escape,
  the find bar, a log, read-only, Split), the accessibility audit in the four themes, and the host's list of commands a page may ask for.
- **By eye:** pictures in the four themes, in forced colours and in a narrow window.
- **In the Mac app, by the Mac session:** a click and a letter, Escape, Go to Raw with the mouse, also with the shortcut taken away; no note
  for an HTML page and a read-only file. It found the lost keyboard after a click on Dismiss.
- **Not tried:** a screen reader; the installed app on Windows.

## Platforms

- **Logic and view:** in the web layer, the same on every system.
- **Platform services:** none. The host runs its own Raw View command; its rule for what a page may ask for is in `EditorHostContext`,
  shared by Windows and Mac.
- **Windows and macOS:** nothing of their own.
- **iOS companion (iPhone, iPad):** a page that is only read has no keyboard; with a hardware keyboard the note works, if there is a Raw
  view to go to.
- **Data and protocol:** nothing is stored; `command.invoke` is unchanged.
- **Linux (later):** the same page.

## Alternatives considered

- **Go to Raw by itself and enter the letter:** a key pressed by mistake would change the document.
- **A beep or nothing:** does not say what to do.
- **A message box:** takes the keyboard for something that needs no answer.

# 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0025: Core owns keybindings; `bridge.hello.forwardedShortcuts` lists chords the page sends as
`command.invoke`. SPEC 5.2 asks for zoom per view with Ctrl+wheel and Ctrl+0. ADR 0025 asked
folio-7aq.3 to list Monaco defaults that clash with app commands. Core's settings have
`editor.zoom` with range 0.25..5 (ADR 0050); the bridge's `EditorViewState.zoom` carries the zoom
of one view and is restored by `doc.open`.

## Decision

- A capture-phase `keydown` listener on the window runs before Monaco's textarea. Order:
  1. a chord in the forwarded table: `preventDefault`, stop, send `command.invoke`;
  2. Ctrl+= / Ctrl+Shift+= / Ctrl+NumpadAdd, Ctrl+- / Ctrl+NumpadSubtract, Ctrl+0 / Ctrl+Numpad0:
     page zoom of this view;
  3. everything else goes to Monaco.
  Chords use `[Ctrl+][Alt+][Shift+]<KeyboardEvent.code>`; host chords are normalized (modifier
  order and case). Windows-key chords and IME composition are never intercepted.
- Ctrl+wheel (capture-phase, non-passive) zooms this view and stops the browser's page zoom.
- Zoom is owned by the page: steps of 0.1, clamped to 0.25..5, applied as Monaco font size
  (`fontSize * zoom`), reported in `view.state`, restored from `doc.open.viewState.zoom`. Monaco's
  own `mouseWheelZoom` and font-zoom contribution are off (its zoom is global and unreported).
- The host may take any of these keys, zoom included, by listing it.

Monaco 0.58.0 defaults that collide with likely app commands, for the keybinding table
(folio-72m.2/.15) to decide: Ctrl+G (go to line), Ctrl+H (replace), Ctrl+F/F3 (find), Ctrl+D
(add next match), Ctrl+L (select line), Ctrl+U (cursor undo), Ctrl+M (tab focus mode), Ctrl+/
(comment), Ctrl+K as a chord prefix (Ctrl+K Ctrl+C comment, Ctrl+K Ctrl+0 fold all, and others):
forwarding Ctrl+K for the Markdown link helper (folio-7aq.15) makes those chords unreachable.
Ctrl+V/C/X/A/Z/Y are Monaco's clipboard and undo keys. In the bundled contributions nothing is
bound to Ctrl+S, Ctrl+N, Ctrl+O, Ctrl+W, Ctrl+Tab, Ctrl+P or Ctrl+Shift+V (grep of the 0.58.0
contrib sources); Ctrl+Shift+O (go to symbol), Ctrl+I/Ctrl+Space (suggest) and Ctrl+Shift+P/F1
(command palette) are free because those contributions are not bundled (ADR 0121).

## Consequences

- Shortcuts behave the same with focus in WPF chrome or in the page, once the host lists them.
- folio-72m.22 must send the real table in `bridge.hello`; until then the page forwards nothing.
  A changed table after hello needs a new message (not in M1); the page API already supports it.

## Alternatives considered

- **Monaco `addCommand` per chord:** only works while the editor has focus and does not see find
  widget inputs.
- **Host-owned zoom:** the zoom is per view and belongs in the view state the page already reports.

## References

- SPEC 5.2, 5.10; ARCHITECTURE 6.6; ADR 0025, 0050, 0121
- Beads folio-7aq.3, folio-72m.2, folio-72m.15, folio-7aq.15
- `KeyboardEvent.code`: https://developer.mozilla.org/en-US/docs/Web/API/KeyboardEvent/code
- Monaco keybindings: monaco-editor 0.58.0 contributions (find, gotoLine, multicursor, comment)

## Amendment 2026-12-22 (folio-cb6)

The message for a changed table exists: `shortcuts.changed` (ADR 0866). An entry with an empty command id gives a zoom key back to the
editor.

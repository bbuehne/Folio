# 0025. Core owns keybindings; the page forwards app shortcuts

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.10 asks for keyboard shortcuts for everything common and a Command
Palette. Keyboard focus is usually inside a WebView2 page (Monaco), where WPF
input bindings do not see the keys first; Monaco has its own keybindings
(Ctrl+P, Ctrl+Shift+P, Ctrl+S may clash with app commands). A WinUI 3 shell
later must behave the same (SPEC 3.2).

## Decision

- Keybindings live in Core's settings schema (folio-72m.2), one table for the
  whole app.
- `bridge.hello`'s response tells the page which key chords to forward. The
  page intercepts those before Monaco and sends `command.invoke {commandId, args}`;
  the host runs the same command as the WPF menu or shortcut would.
- Editor-local keys (Ctrl+B/I/K Markdown helpers, find/replace, multi-cursor)
  stay in Monaco unless the table says otherwise.

- *(2026-12-21, folio-927.14)* The host accepts `command.invoke` only for the commands in the list it gave the page and for Copy as
  Rich Text (ADR 0622), and only with the argument `from`. Anything else is logged and not run.

## Consequences

- One source of truth for shortcuts; changing a binding in settings applies to
  both WPF chrome and pages (`settings.changed`).
- Monaco defaults that clash (for example its own command palette) must be
  unbound or remapped; folio-7aq.3 lists them.
- Ports to WinUI 3 unchanged.

## Alternatives considered

- **WPF handles keys before the WebView:** WebView2 hosts a separate HWND;
  reliable pre-translation of keys from it was not verified and would be
  WPF-specific.
- **Page owns shortcuts:** WPF chrome (tabs, menus) would need a second table.

## References

- SPEC 3.2, 5.3, 5.10
- ARCHITECTURE 6.6 (`bridge.hello`, `command.invoke`), section 11 item 12
- Beads: folio-72m.2, folio-72m.15, folio-7aq.1, folio-7aq.3

## Amendment 2026-12-22 (folio-cb6): how overrides are stored and sent

Overrides are built (ADR 0866). They are the setting `keyboard.shortcuts`, an object of differences from the defaults. Open pages do
not learn of a change through `settings.changed`, as written above, but through the event `shortcuts.changed`, which carries the whole
table. The list the host checks `command.invoke` against is the table in effect, not the one it gave the page when it loaded.

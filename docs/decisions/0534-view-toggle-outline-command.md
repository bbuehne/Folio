# 0534. View > Toggle Outline: a host command and the view.toggleOutline event

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.7

## Context

The outline panel is page-local: a floating toggle in the editor page's corner, plus Alt+Shift+O while the page has focus
(ADR 0530). The page cannot add a menu item or a command-palette entry, so the outline was hard to discover. ADR 0530 named
this task for the host side.

## Decision

- **Command:** `view.toggleOutline`, "Toggle Outline", category View. It is in the command palette and in the View menu after
  "Cycle View Mode". It is enabled when the active tab has an outline (Markdown or HTML, `DocumentTabViewModel.HasOutline`).
  LaTeX and plain text have no outline in 1.0.
- **No default gesture.** Alt+Shift+O stays the page's own key. A host gesture with the same chord would be forwarded from the
  page as `command.invoke` and also handled by the page, so the panel would toggle twice. There are no user keybindings yet
  (ADR 0123); when they come, the command id is the stable name to bind.
- **Host to page:** `view.toggleOutline { docId, open? }` (M5). Without `open` the page toggles; with it the page sets that
  state. The page ignores the event for another document or for a format without an outline.
- **HTML in Rendered:** the editor page, which holds the outline, is hidden (ADR 0406). The command switches the tab to Split
  and sends `open: true`, so the user sees the panel rather than a toggle with no visible effect. In every other case it
  toggles without changing the view mode. The Markdown page shows its outline in every mode.

## Consequences

- The panel's open state stays a page setting (the same `localStorage` key as the page's own toggle). The host does not track it,
  so the menu item has no check mark.
- Additive bridge change: an older page ignores the event. Golden files cover both forms.

## Alternatives considered

- **A checked menu item mirroring the page state:** this needs a page-to-host state event and a host copy of a page setting,
  for little gain.
- **Alt+Shift+O as a host gesture with the page key removed:** the page would then lose the key in the Playwright harness and
  the preview handler, which have no host.

## References

- SPEC 5.7; ADR 0406, 0530, 0533; ARCHITECTURE 6.6, 6.7; Beads folio-y2u.7.

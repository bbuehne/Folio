# 0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.1 requires dragging a tab out into a new window and between windows.
With one WebView2 per tab (ADR 0018), moving a tab means moving or rebuilding
its page. Whether the WPF `WebView2` control survives being removed from one
window's visual tree and added to another's is **not verified**; no
documentation found during M0 confirms or rules it out.

## Decision

1. First approach (folio-72m.10): move the existing WPF `WebView2` control to
   the target window's tab host. If it keeps working (renders, keeps input,
   bridge messages still flow, no crash under repeated moves), use it.
2. Fallback: dispose the page in the source window and create a new one in the
   target window, restoring buffer, cursor, selections, scroll position and view
   mode from Core (`doc.open` with `viewState`). Undo history is lost in this
   path, and folio-72m.10 records that in PROGRESS.md.
3. Whichever path ships, FlaUI tests drag a dirty tab to a new window and back
   and check that content and dirty state are intact.

## Consequences

- The fallback always works because Core owns the document (ADR 0014); the
  only loss is Monaco's undo stack.
- Tear-off is the shell feature most likely to need several approaches
  (EXECUTION_PLAN 7); this ADR lists the first two.

## Alternatives considered

- **Always recreate:** simpler, but loses undo on every move even if
  reparenting works.
- **Serialize the undo stack through the bridge:** Monaco exposes no
  supported API for this as far as checked in M0 (not verified in depth);
  revisit only if undo loss proves a real problem.

## References

- SPEC 5.1
- ARCHITECTURE 5.4, section 11 item 6; ADR 0014, 0018
- Beads: folio-72m.10
- EXECUTION_PLAN 7

## Amendment 2026-12-10 (folio-72m.10, Gate M1): recreate was chosen, reparenting was not tried

ADR 0130 decided that a moved tab's editor is recreated in the target window from Core, because moving a WebView2 HWND across top-level windows needs `ParentWindow` changes the WPF control does not support. Reparenting was therefore never tried, and the question this ADR left open ("does the WPF control survive being moved") is still unverified. The page undo history is lost on every move or cap eviction; Core's text and the saved view state survive. Drag mechanics are in ADR 0140; the drain before disposal is in ADR 0141. Status stays Accepted (revisit): reparenting could be tried later to keep undo history.

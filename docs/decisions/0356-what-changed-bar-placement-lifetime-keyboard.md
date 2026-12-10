# 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7.

## Decision

- **Where.** `WhatChanged` (`src/editor/whatChanged.ts`) adds one `div.folio-whatchanged` as the *first* child of `#app`, absolutely positioned at the top right over whichever pane
  is shown (Raw, Rendered, Split), outside the document content like the remote-content bar. It is non-modal: nothing is blocked, focus is not taken.
- **Content.** Status text `File reloaded from disk.`, a `What changed` button and a `Dismiss` button (real `<button>`s, `type="button"`).
- **Lifetime.** Appears after a reload edit with `reason:'reload'`, `highlight:true` that changed text. Disappears when: the user dismisses it (button, or Escape while focus is in it,
  which returns focus to the editor); the user opens the diff (it has served its purpose); the user edits the document (typing, paste, undo, redo, an accepted hunk: any `doc.changed` whose origin is not `host`);
  another document opens or the session closes; or 30 s pass (`WHAT_CHANGED_VISIBLE_MS`), unless the pointer is on it or focus is inside it (then the timer starts over). A newer reload replaces it and restarts the timer. It releases the
  pre-reload text whenever it hides. 30 s is long enough to notice and act, short enough that it does not become permanent chrome; a person who looks away for longer can still use the host's banner and Show diff flow.
- **While a diff is open** CSS hides it (`#app[data-folio-diff='open']`), because at the top right it would cover the diff toolbar's Close button; it returns when that diff closes if the 30 s have not run out. The page does not show it
  at all if a diff is already open when the reload arrives.
- **Keyboard.** First in the page, so Tab from the page start reaches `What changed` (tested: Tab, then Enter opens the diff). Inside Monaco, Tab edits text as usual (Monaco's own
  rule), so a keyboard user who is in the editor reaches the bar by Shift+Tab from the page start or with the host's command when folio-e33.5 adds one; **I did not add a global shortcut** (the chord space is the host's, ADR 0136).
- **Accessibility.** `role="group"` with an accessible name; the status text is a `role="status"` live region that is filled after the bar is shown. Not tried with a screen reader.

## Consequences

The bar only knows page events (reload edit, user edit, close), not the host's reload state machine. If the banner flow (folio-e33.5) wants the bar suppressed or shown by other rules, the host can send a new event; none is needed now.

# 0124. Editor page: render-complete signal, themes, settings and read-only

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Folio.Snap and the Playwright/FlaUI tests wait on `data-folio-render-state="complete"` with the
`doc.open` sequence number (ARCHITECTURE 10.1), never on sleeps. `bridge.hello` carries the theme
(light/dark/high contrast, accent, reduced motion) and the effective settings; `doc.setOptions`
carries per-document overrides and `readOnly`. SPEC 5.2 requires a visible message when the user
types into a read-only document.

## Decision

- Render state: `pending` when `doc.open` starts; `complete` (with that `seq`) once the model is
  set, the saved view state and zoom are restored and two animation frames have passed, then
  `view.ready`. A newer `doc.open` supersedes an older one that has not finished. Before any
  `doc.open`, the empty page reports `complete` for seq 0 after fonts load. rAF only runs in a
  visible page, so a hidden WebView2 does not reach `complete` until shown.
- Themes: three Monaco themes built on `vs`, `vs-dark` and `hc-black`, with the Windows accent as
  focus border and cursor colour (not in high contrast, which keeps the system's colours).
  `html[data-folio-theme]` mirrors the choice for page CSS. High contrast light is shown with
  `hc-black` in M1 (folio-72m.x theming may add `hc-light`).
- Reduced motion: solid cursor, no smooth scrolling.
- Settings from hello / `settings.changed`: word wrap, minimap, line numbers, font family/size,
  tab size, insert spaces; `doc.setOptions` overrides them per document. Indentation is detected
  from the file and the settings are the fallback.
- Read-only: Monaco's `readOnly` with `readOnlyMessage` "This document is read-only. Folio will
  not change this file."; the model is never written.

## Consequences

- Measured in Edge through Playwright, 50 MB (52,428,859 chars, CRLF): model created 81 to 110 ms
  after `doc.open` arrives, rendered at 112 to 148 ms, `doc.flush` hash 188 to 223 ms. Through real
  WebView2 (`LargeDocumentTests`, run 2026-12-09): `doc.open` of 50 MB end to end 2.76 s (UI max
  wait 16 ms), `doc.getText` back 1.65 s, a new tab with 50 MB 2.61 s; ADR 0092's ranges still hold.
  20 tabs (`MemoryTests`, 200-line documents): private 1,920 MiB in total, 20 renderers 1,437 MiB
  (about 72 MiB each); ADR 0091 measured 782 MiB / 437 MiB with the pre-Monaco page, so Monaco
  costs about 50 MiB private per tab. Suspending hidden tabs did not lower it (1,912 MiB). SPEC sets no
  memory budget; whether this needs action (shared renderer, fewer live editors, discarding
  hidden pages) is for folio-72m.22 and the M1 gate to decide.

## References

- SPEC 5.2, 5.10, 7; ARCHITECTURE 10.1; ADR 0025, 0050, 0092
- Beads folio-7aq.3
- Monaco `IEditorOptions` (`readOnlyMessage`, `cursorBlinking`, `smoothScrolling`), `editor.defineTheme`:
  https://microsoft.github.io/monaco-editor/typedoc/functions/editor.defineTheme.html

## Amendment (folio-72m.26): one `view.state` when a document has opened

`view.state` used to follow only cursor, scroll and zoom changes (trailing, 200 ms), so a tab that was opened and never
touched had no caret in Core and the status bar showed no "Ln X, Col Y". The page now sends one `view.state` right
after each `doc.open` finishes rendering: after the `doc.open` reply, before `view.ready`, not throttled, from the
view as it really is (the restored selection, scroll position and zoom, else Ln 1, Col 1, zoom 1). A trailing event
that was still waiting from before the open is cancelled, since this snapshot replaces it. Every reopen, including
the resync reopen of ADR 0131, passes through the same path. An open that a newer `doc.open` supersedes before it is
rendered sends nothing (same rule as `view.ready`).

Tests: `tests/unit/editor/session.test.ts` (order, restored values, reopen, superseded open), `tests/e2e/monaco.spec.ts`
(real Monaco: 1:1 at once; a restored 120:5 at 1900 px scroll and zoom 1.2 comes back), `BridgeSessionTests` (the tab
gets its caret from that first event), `TabEditorTests` (real WebView2 round trip, below).

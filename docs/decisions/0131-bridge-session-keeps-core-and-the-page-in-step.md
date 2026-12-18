# 0131. BridgeSession: how Core and the editor page stay in step

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.22. Builds on ADR 0014, 0120, 0122, 0123 and 0124.

## Context

Each tab's page talks to its `DocumentTabViewModel` through the bridge. The rules for edits, versions, reloads and view state needed one owner. That owner must be unit-testable without WebView2, so it lives in `Folio.ViewModels/Editor/BridgeSession`.

## Decision

**Hello**

The hello reply carries:

- the theme (mode, the Windows accent, reduced motion);
- editor settings mapped from `FolioSettings` (`EditorHostContext.MapSettings`);
- the locale;
- `forwardedShortcuts`, built from the command registry's gestures (`EditorShortcuts`).

Gestures map to ADR 0123 chords, for example `Ctrl+S` becomes `Ctrl+KeyS`. Only gestures with Ctrl or Alt, or F-keys, are forwarded. Win chords are never forwarded.

Font family, tab size and insert-spaces are fixed defaults, because the settings schema has none yet.

**Open**

- `doc.open` is sent after every handshake. It carries Core's exact text and the ADR 0120 EOL rule (CRLF-dominant gives `crlf`, anything else gives `lf`).
- Its version is above any version the page has seen.
- It carries the restored view state:
  - the saved "monaco" blob in `TabViewState.Blobs`;
  - else one synthesized from the restored caret;
  - else the zoom only.

**Page edits**

- Each `doc.changed` is applied to Core as **one** `ApplyEdits` batch.
- The version is tracked from `baseVersion` and `version`.
- `origin: 'host'` events only advance the version (ADR 0122).
- User events that arrive while a host batch is pending are dropped. The page has rejected or reordered nothing; Core applies its own batch, and the echo follows.
- A `baseVersion` that does not match is out of step. The page is reopened from Core.

**Core changes (revert, later reload)**

- A Core text change goes to the page as one minimal `doc.applyEdits`: the common prefix and suffix are kept, and only the middle is replaced. It uses `keepScroll` and expects the host echo.
- A conflict, or a reply with no echo, reopens the page from Core.

**Errors from the page**

- `error.report` and `log.write` go to the log.
- After an `error.report`, the session flushes the page and compares the LF hash with Core. If they differ, the page is reopened from Core.

**View state**

- `view.state` updates `TabViewState`: caret line and column, first visible line, and the "monaco" blob as JSON.
- The status bar binds to the caret: "Ln X, Col Y".

**Reveal and commands**

- A `PendingRevealLine` is sent as `view.reveal` once the page has opened the document, then cleared.
- `command.invoke` runs the registry command.

**Pushes**

Theme and settings changes are pushed as `theme.changed` and `settings.changed`.

## Consequences

- Core stays the source of truth for text, EOLs and encoding. The page is a view that can always be rebuilt.
- Every recovery path is "reopen from Core", except a save mismatch (ADR 0132), where the editor wins.
- Unit tests in `tests/Folio.ViewModels.Tests/Editor/BridgeSessionTests.cs` run the session against a scripted page over a real `BridgeEndpoint`.

## Amendment (folio-72m.24, folio-72m.26): the view state round trip

- The first `view.state` of an opened document (ADR 0124 amendment) gives every tab a `TabViewState` at once, so the
  status bar's "Ln {CaretLine}, Col {CaretColumn}" no longer waits for the first caret move.
- The tab's `ViewState` goes back into `doc.open.viewState` when its editor is created again (cap eviction, crash,
  resync), and from there into Monaco: selections and scroll position by `restoreView`, zoom by the page's own zoom
  (the font size). `TabEditorTests.A_new_tab_reports_Ln_1_Col_1_at_once_and_a_saved_view_state_round_trips_through_Monaco`
  checks this in a real WebView2: a state saved for caret 120:5, scroll 1900 and zoom 1.2 is stored in the tab while
  its editor is disposed, the tab is shown again, and the page's own first report (not the seed: the seeded first
  visible line is deliberately not what 1900 px gives) names Ln 120, Col 5, zoom 1.2 and scroll about 1900.
  Then typing at the start of the document moves the stored caret to Ln 1, Col 2 and keeps the zoom.
- `BridgeTestPage` records each `doc.open` payload when the message arrives, not when its answer task starts. Before,
  `WaitForAsync("doc.open", 2)` could return before the payload was queued, which made
  `View_state_goes_to_the_tab_and_is_restored_into_doc_open` read the first open's payload (a test race, not a product bug).

## Amendment (folio-a8y): `view.state` names where a smooth scroll ends

- **Status:** Accepted
- **Date:** 2026-12-18

**Context.** A keyboard reveal (Ctrl+End, PageDown, Find, F8) scrolls Monaco smoothly unless the host asks for reduced
motion (`smoothScrolling: !reducedMotion`). The animation only advances in animation frames, while the page's `view.state`
throttle is a 200 ms timer. The page read `getScrollTop()` and `getVisibleRanges()`, which are the frame the view is at. When
the page's frames stalled (a busy machine, a hidden or occluded WebView2), the report carried the new caret with the old
scroll position (caret 300, scrollTop 0, first visible line 1). If the page then went away before frames ran again (the tab
moved to another window, the editor evicted by the cap, the app closed), that stale state was what the next `doc.open`
restored: the caret at the end, the view at the top. This was the order-dependent failure of
`TabEditorTests.A_tab_moved_to_another_window_...` (the new page showed Line 1.. with the right caret line).

**Decision.** The editor port's `getViewSnapshot` reads the scroll position from Monaco's public `editor.saveViewState()`
(`viewState.firstPosition` and `firstPositionDeltaTop`); Monaco builds that from the scrollable's *future* position (the target
of a smooth scroll in flight; `viewLayout.saveState` in monaco-editor 0.58.0). `scrollTop` is
`getTopForPosition(firstPosition) - firstPositionDeltaTop`, `firstVisibleLine` is `firstPosition.lineNumber`. Without a
model the snapshot is the top. With no animation in flight the values are the same as before. The `keepScroll` path of
`doc.applyEdits` (ADR 0357) reads the same snapshot and so also maps the target, not a mid-animation frame.

**Not chosen.** A test-only wait (a sleep, or waiting for the scroll before the move): the product bug would remain for users
who move or close a tab right after a keyboard jump on a busy machine. Turning smooth scrolling off: a visible UX change.
Restoring by revealing the caret: wrong when the user scrolled away from the caret on purpose.

**Tests.** Playwright `monaco.spec.ts` "view.state reports where a smooth scroll ends, even when no animation frame has run
yet": smooth scrolling on, animation frames held, Ctrl+End; the report sent while frames are held must equal the one sent
after the scroll settled. It fails on the old adapter (reported scrollTop 460 against 5075 settled) and passes with the fix.

**Platforms.** Logic: web layer (editor port). Platform services: none. macOS: same. iOS companion: same page if it ever
shows the raw editor. Data and protocol: unchanged (`EditorViewState` fields keep their meaning; values are now the settled
ones). Web layer: Monaco public API only; works in WKWebView. Linux: nothing extra.

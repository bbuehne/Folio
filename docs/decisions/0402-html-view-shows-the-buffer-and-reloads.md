# 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6 asks for reload on change. Folio's main job is watching files that agents rewrite (SPEC 1). In Split mode the
user also types into the same document. Every load runs the page's scripts again.

## Decision

- `HtmlPreviewSession` (ViewModels) owns what the view shows: an `HtmlViewState` (folder, host, document URI, scripts,
  remote, revision, notice). A higher revision means "load again".
- The document URL answers with **the buffer as UTF-8** and `charset=utf-8`, so the page shows the text exactly as Folio
  decoded it, including unsaved edits. Sibling files come from disk.
- **Reload rules:** a change from disk, Revert, a save that changes the path, or a settings change reloads at once.
  Typing reloads once edits pause for 700 ms (`HtmlPreviewSessionOptions.EditDelay`), never on each keystroke.
- **Scroll:** before reloading the same document, the view reads `scrollX/scrollY` (giving up after 250 ms, so a hung page
  cannot hold the reload) and restores them after the load.
- An untitled document shows a notice ("Save this document to see it rendered") because it has no folder to serve.

## Consequences

- An agent's rewrite reaches the view through the change monitor and the tab, the same path as the editor. Tested:
  `External_change_reloads_the_view_and_keeps_the_scroll_position` (real WebView2) and `HtmlPreviewSessionTests`.
- A page that changes its own height on load may not land on exactly the same text. The restore is by pixels.

## Alternatives considered

- **Serve the file from disk:** unsaved edits would not show in Split mode, and the view could disagree with the editor.
- **Reload on every keystroke:** re-runs scripts constantly and flickers.

## References

- SPEC 1, 5.4, 5.6; ADR 0375.

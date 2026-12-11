# 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.7

## Context

SPEC 5.7: clicking an outline entry moves both views. For HTML the outline is in the app's editor page (ADR 0530), but the
rendered view is a separate, isolated WebView2 from the user-content environment that has no bridge, no host objects and no web
messages (ADR 0400), and the editor page stays in Raw for HTML tabs (ADR 0406). ADR 0531 left the isolated view unmoved and
named this task. The user page has no source map, so the only shared key between the outline and the view is the heading's
position among `h1`-`h6` in document order: the outline extracts HTML headings with `hast-util-from-html` (parse5, the HTML
standard's tree builder), so comments, `script`, `style`, `textarea` and `template` contents are not headings for it, as they
are not elements for `querySelectorAll`.

## Decision

- **Page to host, from the app page only:** a new event `view.revealPreview { docId, headingIndex, line }` (M5). The outline
  sends it for an HTML entry after moving the editor, in every view mode (the host decides whether a view is shown).
  `headingIndex` is the 0-based position of the entry in the outline; `line` is the heading's source line, for logs and a
  possible later fallback. Markdown entries never send it (their preview is the page's own, ADR 0531).
- **Host checks:** `BridgeSession` drops the event unless it is for its own document, the index is 0 to 10,000,000 and the line
  is at least 1. `DocumentTabViewModel.RequestPreviewHeadingReveal` passes it on only for HTML tabs. `HtmlPreviewSession`
  raises `HeadingRevealRequested(int)` only when the rendered view is on screen (Split or Rendered) and has a document
  (an untitled document has none).
- **The scroll:** `HtmlPreviewView` runs `UserContentScripts.RevealHeading(index)` with `CoreWebView2.ExecuteScriptAsync` on
  the view's thread:
  `document.querySelectorAll('h1,h2,h3,h4,h5,h6')[N]?.scrollIntoView({ block: 'start', behavior: 'instant' })`, written so it
  returns `true` or `false`. `instant` overrides a page's `scroll-behavior: smooth`.
- **Safety:** the script is a constant in `Folio.Core` with one integer formatted with the invariant culture. No text from the
  document, the editor page or the bridge goes into it (heading text, ids and URLs never do). Its result is compared with the
  string `true` and nothing else is read. The call is awaited asynchronously and given up after 2 seconds, so a page stuck in a
  loop holds nothing. Per the WebView2 docs, `ExecuteScriptAsync` also runs when the page's scripts are off, and the WPF test proves
  this. The view still gets no bridge: the script is one-way, host to page.
- **Loads:** a pick that arrives while the view is loading (an edit, a reload, scripts toggled) is kept (the newest wins) and
  run when that load completes, in place of restoring the old scroll position. The scroll restore itself is now instant too, so a
  smooth restore cannot carry the view back after a pick.
- The outcome is reported as `HtmlViewActivityKind.HeadingRevealed` ("heading N: shown | not found | timed out | failed").

## Consequences

- A hostile or script-heavy page can still defeat the scroll for itself: it can redefine `querySelectorAll` or
  `scrollIntoView`, add or remove headings at run time, or scroll itself back. That only affects its own view, and the
  outline, the editor and the host are unaffected. A page whose scripts insert headings sees the outline (built from the
  source) and the view disagree. Accepted: the source is what the user edits, and the outline says what the source contains.
- Headings inside an `iframe` or a shadow root are not reached. They are not in the outline either.
- Raw mode does not move the hidden view, the same as the hidden Markdown preview in Raw.
- New bridge message: `Milestone` gains `M5`. The change is additive: an older host ignores an unknown event (ARCHITECTURE 6.2),
  and an older page never sends it.

## Alternatives considered

- **Give the isolated view a bridge, or post a web message to it:** rejected. It breaks ADR 0400's rule that user content
  never talks to the host, for one scroll.
- **Locate the heading by its text or id:** that would put user strings into a script, or need escaping that must be exactly
  right forever. The position needs neither.
- **Inject a source map (data attributes) into the served HTML:** changes the document the user sees and the bytes the
  filter serves (ADR 0406 serves the buffer as is).
- **`location.hash = id`:** only works for headings with ids, adds a history entry, and is a navigation the policy would see.

## References

- SPEC 5.6, 5.7; ADR 0400, 0406, 0530, 0531; ARCHITECTURE 6.6, 6.7; Beads folio-y2u.7.
- WebView2 `CoreWebView2.ExecuteScriptAsync` (Microsoft.Web.WebView2 1.0.4370.26): runs in the top-level document, returns
  the JSON result, and runs even when `IsScriptEnabled` is false.

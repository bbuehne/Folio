# 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.2

## Context

SPEC 5.7: clicking an outline entry navigates both views. In this app the "preview" of a Markdown tab is the page's own
preview pane (a view of the same page), but the rendered view of an HTML tab is a separate, isolated WebView2 that the
host owns (ADR 0400, 0406): user HTML never gets the bridge, and the editor page stays in Raw for HTML tabs.

## Decision

- **Editor:** the caret goes to the heading's line and column and that line is scrolled to the top of the view
  (`reveal`, then `scrollToLine(line, 0)`), so the result is the same in Raw and Split. Skipped when the editor pane is hidden (Rendered mode).
- **Markdown preview:** `LivePreview.revealLine(line)` scrolls the heading element whose `data-source-start` equals the
  entry's line to the top edge of the pane (the scroll map places the line when the shown render has no such element yet). It
  counts as a programmatic scroll, so Split-mode sync does not echo it. A heading near the end of the document stops where the
  pane's maximum scroll allows. Skipped in Raw mode.
- **HTML:** only the editor moves. This page has no HTML preview, and the isolated view cannot be scrolled from here.
- Entry identity is the source line (the outline is rebuilt from the live model, so lines are current); slugs are not used,
  so duplicate titles go to their own heading.

## Consequences

- **Not done, needs the shell:** clicking an HTML heading does not scroll the isolated HTML view in Split or Rendered. It needs a
  host-bound event (for example `view.revealPreview { docId, line, column? }`, page to host), a `Folio.Core` bridge record
  generated for it, and `HtmlPreviewSession` (ViewModels) to run a scroll in the user-content WebView2 by locating the n-th heading element
  or the source line. The user page has no source map (ADR 0406), so the shell would match by heading ordinal among `h1`-`h6`
  (the same document order the outline uses). Tracked as folio-y2u.7 (discovered from folio-y2u.2).
  **Done since (folio-y2u.7, ADR 0533):** the page sends `view.revealPreview { docId, headingIndex, line }` and the host scrolls
  the isolated view to the n-th `h1`-`h6` with a fixed script that carries only that integer.
- A Markdown preview that is stale (a render still in flight) is scrolled by the older layout; the next render keeps the
  scroll anchor (ADR 0214).

## Alternatives considered

- **Slug anchors (`#id`):** the preview has ids (`user-content-<slug>`), but the editor needs a line anyway, and duplicates
  would need the `-1` suffix logic repeated.
- **Centering the heading in the editor (Monaco's reveal default):** in Split, scroll sync then moves the preview to the editor's top line, away from the heading.

## References

- SPEC 5.7, ADR 0170, 0217 (scroll sync), 0400, 0406, ARCHITECTURE 6.6 (`view.reveal`).
- Beads folio-y2u.2.

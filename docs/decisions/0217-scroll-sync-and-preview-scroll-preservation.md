# 0217. Bidirectional scroll sync and preview scroll preservation

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.14

## Context

SPEC 5.2: in Split mode the editor and preview scroll together both ways, using the source
positions the Markdown module puts on block elements (`data-source-start` / `-end`, ADR 0212).
Raw HTML blocks are dropped (ADR 0216) and blank lines and front matter have no element, so some
source ranges have no anchor. The preview must also keep the reader's place across re-renders and
across a page reload or a reopen of the same document (agents rewrite files under the reader).

## Decision

**Mapping (`scrollMap.ts`, pure).** Lines are continuous (12.5 is halfway down line 12). Every
preview element with source attributes contributes (start, top) and (end + 1, bottom); with
(1, 0) and (lineCount + 1, contentHeight) at the ends the points are sorted, made monotone, and
interpolated linearly. Source ranges without elements (raw HTML, blank lines, front matter) map
onto the space between their neighbours. Elements with zero height or inverted ranges are skipped.
The map is rebuilt lazily after a patch or when a ResizeObserver reports a size change (images,
fonts, pane width).

**Sync (`scrollSync.ts`, DOM- and Monaco-free).** The editor surface (`createMonacoScrollSurface`)
gives the fractional top line from `getTopForLineNumber` / `getBottomForLineNumber`; the preview
surface uses the map. A scroll on one side is coalesced to one sync per frame and applied to the
other side. Both ends are pinned (top to top, bottom to bottom) so short documents line up.
**Loop suppression:** every programmatic scroll records the position it reached; the scroll event
it causes, arriving within 150 ms at that position, is recognised as an echo and ignored. A user
scroll during the window lands elsewhere and is handled. Sync runs only in Split mode; entering
Split syncs from the side last scrolled.
Amended 2026-12-24 (folio-w6kt): Monaco reports a scroll while the position is still being set, before it
is recorded. An event of the side that is being set is therefore ignored too.

**Preservation.** Before a patch the preview records an anchor: the first visible block element and
the offset within it (or the top line if that node goes away). After the patch it restores that
element's offset, so an edit or an agent's rewrite above the visible part does not move what the
reader sees (Playwright: ten lines inserted at the top leave the top block within 2 px). In Split
mode, when the editor drove the last scroll, the preview follows the editor instead. The top line
per document is kept in memory and in `sessionStorage` (`folio.preview.topLine.<docId>`), saved on
the next frame after a scroll, and restored on the first render after a reopen or a page reload of
the same docId (Playwright: page reload plus `doc.open` restores within 3 lines). In Split mode the
first render follows the editor's restored view state instead.

## Measurements

Playwright, Edge, long-document.md in Split mode: editor scrolled to top line 159, preview top
block at line 159; preview scrolled to block line 461, editor top line 460. Neither side moved
again in the 500 ms after a sync (no feedback loop).

## Consequences

- The accuracy is block-granular: inside a long paragraph or code block the position is
  interpolated. Finer anchors (list items, table rows, code lines) can be added by putting source
  attributes on more elements; the map takes any number of anchors.
- Async renderers (Mermaid, Vega) change block heights after the first paint; the ResizeObserver
  invalidates the map, but an anchor restore that ran before the resize is not repeated.

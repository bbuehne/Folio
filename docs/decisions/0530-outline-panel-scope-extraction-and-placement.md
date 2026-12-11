# 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.2

## Context

SPEC 5.7 asks for an outline panel for the active document: Markdown headings, HTML headings, LaTeX sections post-1.0
(ADR 0200, owner decision q7: `.tex` is plain text in 1.0). Clicking an entry navigates both views. The outline must stay
in the web layer; the Markdown module (`src/markdown/`) stays isolated, and it already has the pure part:
`parse(text).headings` (mdast headings with 1-based positions; front matter and code are not headings).

Facts about the existing page: the editor page is one flex row (`.folio-views`: editor pane, splitter, preview pane, diff
pane), `#app` is positioned absolutely, the Markdown parse already costs 12 ms (4 KB) to 216-361 ms (152 KB) in the preview
worker (ADR 0213), and 38 existing Playwright tests measure the layout of the panes or screenshot the preview pane.

## Decision

- **Scope:** Markdown (`languageId` `markdown`) and HTML (`html`). Every other language, `.tex` and CSV included, has no
  outline and no outline UI. LaTeX is not an outline kind until the LaTeX milestone after 1.0.
- **Markdown headings** come from the Markdown module's `parse(...).headings` unchanged, so the rules are the module's:
  ATX (closing hashes dropped), setext, headings inside blockquotes and lists count, headings in fences, indented code
  and front matter do not. Titles are the plain text of the heading (markup removed). Duplicate titles are separate entries
  and identify themselves by source line, not by slug.
- **HTML headings** come from `hast-util-from-html` (parse5, MIT, already a direct dependency for the math scope):
  `h1` to `h6` elements with their source positions. Comments, `<script>`, `<style>`, `<textarea>` and `<template>`
  content are not elements of the tree, so they are not listed. Title: the text content, `br` as a space, `img` as its `alt`, whitespace collapsed.
- **Where it runs:** on the page's main thread, in `src/outline/` (not in the Markdown module, which has no UI and no
  HTML parser). Both parsers are loaded with dynamic `import()` on first use, so they are separate Vite chunks and the entry
  chunk is unchanged. Edits are coalesced for 250 ms. Above 2,000,000 UTF-16 code units the outline is not built and the panel says so
  (a parse of that size would stall typing; ADR 0213 measured the cost). Nothing is built while the panel is closed.
- **Placement:** an `aside` at the right edge of the `.folio-views` row, 240 px wide, closed by default, state remembered in `localStorage`
  (`folio.outline.open`). Closed, it takes **no layout space**: a 26 x 22 px button floats at the top-right of the page (faint
  until hovered or focused), and `Alt+Shift+O` toggles. Open, the panel has its own close button. While the diff view is open both are hidden.
- **Keyboard:** entries are real buttons in a list; Up, Down, Home and End move between them; Enter or Space picks one.

## Consequences

- No bridge, shell or .NET change. The toggle is page-local because the page cannot add a menu item or a command-palette
  entry; making it discoverable in the View menu needs a host command and a `view.toggleOutline` host event (Beads folio-y2u.7).
  **Done since (folio-y2u.7, ADR 0534):** View > Toggle Outline and the palette entry send `view.toggleOutline`; the floating
  toggle and Alt+Shift+O stay as they are.
- A closed outline leaves every existing pane measurement and screenshot unchanged except the faint toggle in the corner
  (inside the screenshot tolerance of the 36 fixture shots; all 220 Playwright tests pass without baseline changes).
- The outline is parsed again on the page although the preview worker parses the same text. Accepted: the outline also
  works in Raw mode where nothing renders, and for HTML, where the page never renders. Sharing the worker's parse is possible later.
- Very large Markdown documents get no outline.

## Alternatives considered

- **A rail with a vertical "Outline" tab always visible:** discoverable, but takes 24 px of layout and broke the equal-width
  Split test and every rendered snapshot; changing those baselines to fit a new control was not justified.
- **A hand-written heading scanner (regex per line):** fast, but wrong for setext, fences inside lists and front matter edge cases.
- **Running the parse in the preview worker:** no extra parse in Rendered/Split, but nothing in Raw and nothing for HTML, and the worker protocol would change.
- **Open by default:** more discoverable, but it narrows every Markdown and HTML tab by 240 px for users who never wanted it.

## References

- SPEC 5.7, ADR 0200, 0213, 0212, ADR 0400 and 0406 (HTML tab layout), ARCHITECTURE 3.1, 6.7.
- hast-util-from-html 2.1.0 (MIT): positions are included in the hast tree (package readme, `fromHtml(value, { fragment })`).
- Beads folio-y2u.2.

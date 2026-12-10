# 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Scroll sync (folio-7aq.14) and task-list write-back (folio-7aq.12) need to map rendered blocks
back to source. Sanitization (folio-7aq.5, DOMPurify, SPEC 4.1) lives in `src/render/` because
it needs a DOM, which the Markdown module may not touch (ADR 0030). mdast-util-to-hast copies
`position` onto the hast elements it creates; hast-util-to-html escapes `raw` nodes unless
`allowDangerousHtml` is set; mdast-util-to-hast drops `html` nodes unless `allowDangerousHtml`
is set. Neither library filters `javascript:` URLs.

## Decision

- `toHast(tree, options)` runs, in order: mdast-util-to-hast with Folio handlers; a text stage
  (emoji, abbreviations); the source-position stage; then `options.hastTransforms`, the caller's
  stage slot. It never mutates the mdast.
- **Positions:** block elements (`p h1-h6 blockquote div ul ol li pre table tr hr dl dt dd`) get
  `data-source-start` / `data-source-end` (1-based lines) and `data-source-offset-start` /
  `data-source-offset-end` (0-based UTF-16 offsets into the exact string given to `parse`).
  Inline elements do not. Raw HTML blocks have no attributes. `sourcePositions: false` turns it off.
- **Ids:** heading ids and footnote ids use `idPrefix`, default `user-content-` (GitHub and
  remark-rehype's default), so user text cannot clobber page globals by id. `parse().headings`
  returns the bare `slug`; the link handler maps `#slug` to `idPrefix + slug`.
- **Raw HTML:** `rawHtml: 'drop'` (default) removes it. `'keep'` keeps it as `raw` nodes and
  `hastToHtml`/`renderToHtml` emit them verbatim. That output is unsanitized by contract and may
  only reach a DOM through the folio-7aq.5 sanitizer.
- **Seam for folio-7aq.5:** `hastTransforms` (URL rewriting, remote-content blocking, attribute
  filtering on the hast) plus DOMPurify on the HTML string in `src/render/`. The module ships no
  URL filtering of its own; a test pins that a `javascript:` href reaches the transforms.

## Consequences

- folio-7aq.14 reads `data-source-*` for scroll sync; folio-7aq.12 reads the offsets on
  `li.task-list-item` and finds `[ ]` / `[x]` in that source range.
- folio-7aq.5 must turn on `rawHtml: 'keep'` only together with sanitization, and must handle
  in-document `#slug` links and `javascript:` URLs.
- Raw HTML blocks are invisible to scroll sync unless 7aq.14 interpolates between neighbours.

## Alternatives considered

- **rehype-raw + rehype-sanitize inside the module:** SPEC names DOMPurify; two sanitizers
  would disagree. The module stays DOM-free and sanitizer-agnostic.
- **Unprefixed heading ids:** `#slug` links work without help but user ids can shadow globals.
- **Line attributes only:** write-back needs offsets; offsets are cheap to add.

## References

- SPEC 4.1, 5.2; ARCHITECTURE 3.1, 4; ADR 0030, 0210
- Beads: folio-7aq.4, folio-7aq.5, folio-7aq.12, folio-7aq.14
- mdast-util-to-hast `allowDangerousHtml`, `clobberPrefix`: https://github.com/syntax-tree/mdast-util-to-hast
- hast-util-to-html `allowDangerousHtml`: https://github.com/syntax-tree/hast-util-to-html
- unist positions: https://github.com/syntax-tree/unist

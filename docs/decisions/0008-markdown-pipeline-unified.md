# 0008. Markdown pipeline: unified / remark / rehype, not markdown-it

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 2 fixes the Markdown pipeline as unified / remark / rehype (mdast + hast)
and gives two reasons: (a) it carries source positions for scroll sync, and
(b) the Phase 2 WYSIWYG editor (Milkdown/ProseMirror) works on the same mdast
model. This ADR records the choice and the facts behind it.

Checked on 2026-12-09:

- unist nodes carry `position.start`/`position.end`, each a point with 1-based
  `line` and `column` and a 0-based character `offset`. Offsets are what the
  WYSIWYG "splice by source range" plan needs (ADR 0030).
- markdown-it 15.0.3 produces a flat token stream; `Token.map` is documented as
  "Source map info. Format: `[ line_begin, line_end ]`": line ranges for
  block tokens only, no columns or offsets. I found no Markdown serializer in
  the package (it renders to HTML).
- `@milkdown/transformer` 7.25.0 depends on `remark` ^15 and `unified` ^11, so
  Milkdown parses and serializes through the same ecosystem.
- Licenses: unified, remark-parse, remark-rehype, rehype-stringify are MIT
  (npm registry); markdown-it is MIT too, so license was not a factor.
- Versions current on 2026-12-09: unified 11.0.5, remark-parse 11.0.0,
  remark-rehype 11.1.2, rehype-stringify 10.0.1.

## Decision

Use unified with remark-parse (plus micromark/remark extensions for GFM, math,
front matter, alerts, emoji, definition lists, sub/sup, mark, abbreviations),
remark-rehype, and rehype for HTML. The parse/serialize part lives in the
isolated module `src/Folio.Web/src/markdown/` (ADR 0030). Pin exact versions
when folio-7aq.4 adds them.

## Consequences

- Every rendered block can carry `data-source-start/end` from mdast positions
  for bidirectional scroll sync (SPEC 5.2).
- Some SPEC 4.1 extensions (alerts, abbreviations, sub/sup, highlight) may not
  have maintained remark plugins; folio-7aq.4 checks each and writes small
  in-repo micromark/remark extensions where needed, with tests.
- remark-stringify is not lossless (ADR 0030); serialize is used per changed
  block only, never over a whole file.
- unified is generally slower than markdown-it; the 150 ms preview target
  (SPEC 5.2) is measured in folio-7aq.4 (ADR 0032).

## Alternatives considered

- **markdown-it:** fast and well-extended, but line-only block source maps and
  no mdast for Milkdown. Rejected by SPEC 2.
- **marked / micromark alone:** no full AST pipeline to hast with positions.

## References

- SPEC 2, 3.3, 4.1, 5.2
- ARCHITECTURE 3.1, 3.2; ADR 0030, 0032
- Beads: folio-7aq.4
- unist Position/Point: https://github.com/syntax-tree/unist
- unified: https://github.com/unifiedjs/unified
- remark-stringify options: https://github.com/remarkjs/remark/tree/main/packages/remark-stringify
- markdown-it 15.0.3 `Token.map` (package source `dist/markdown-it.mjs`):
  https://github.com/markdown-it/markdown-it
- Milkdown dependencies: `npm view @milkdown/transformer@7.25.0 dependencies`;
  https://milkdown.dev/docs/guide/why-milkdown

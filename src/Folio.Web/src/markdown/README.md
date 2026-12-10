# markdown

The isolated Markdown pipeline (ARCHITECTURE 3.1, ADR 0030). Pure functions only: no DOM, no Monaco, no bridge. ESLint (`no-restricted-imports`) and the `node`-environment Vitest project enforce this (ARCHITECTURE 1.2 item 4). Built by Beads task `folio-7aq.4`.

| File | What it holds |
|---|---|
| `index.ts` | Public API: `parse`, `toHast`, `hastToHtml`, `renderToHtml`, `serialize`, `markdownExtensions`, types |
| `processor.ts` | The unified processors and the extension list shared by parse and serialize (ADR 0210) |
| `syntaxSubSup.ts`, `syntaxMark.ts`, `syntaxAbbr.ts` | In-repo micromark + mdast extensions for `~sub~`, `^sup^`, `==mark==`, `*[ABBR]: ...` (ADR 0211) |
| `nodes.ts` | mdast node types for those extensions and the type-map registrations |
| `outline.ts` | Front matter data and headings with GitHub-style slugs |
| `toHast.ts` | mdast to hast: alerts, ids, emoji, abbreviations, `data-source-*`, raw HTML policy, `hastTransforms` seam (ADR 0212) |

Sanitization is not done here. Raw HTML is dropped unless the caller passes `rawHtml: 'keep'`, and that output must go through the sanitizer in `src/render/` (folio-7aq.5). Tests: `tests/unit/markdown/`.

# 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

ADR 0008 fixed unified/remark and left the plugin choice per SPEC 4.1 feature to folio-7aq.4.
Each feature must parse with positions, render to hast, and (for the WYSIWYG phase, ADR 0030)
serialize back. Checked on npm on 2026-12-10:

- Maintained and on the current unified 11 / micromark 4 line: remark-gfm 4.0.1,
  remark-frontmatter 5.0.0, remark-math 6.0.0, remark-parse/remark-stringify 11.0.0,
  mdast-util-to-hast 13.2.2, hast-util-to-html 9.0.7, micromark-extension-definition-list 2.0.2
  with mdast-util-definition-list 2.0.1 (both MIT, published 2026-10, include from/to-markdown
  and to-hast handlers).
- Sub/superscript: remark-supersub 1.0.0 and remark-sub-super 1.0.21 are text-node regex
  transforms on unist-util-visit 2/4, with no serializer. Highlight: micromark-extension-mark
  1.0.2 targets micromark 3 (micromark-util-* 1.x); remark-flexible-markers 1.4.0 is a text
  transform with no serializer. Abbreviations: remark-abbr 1.4.2 depends on unist-util-visit 2
  (remark 12 era). None serializes.
- Alerts: remark-github-blockquote-alert 2.1.1 and remark-github-alerts 0.1.1 rewrite the mdast,
  so `serialize` would lose the `[!NOTE]` marker.
- Emoji: remark-emoji 5.0.2 and remark-gemoji 8.0.0 replace shortcodes in the mdast, so serialize
  would write the emoji character instead of `:smile:`.
- All packages added are MIT or ISC (`pnpm licenses list --prod`).

## Decision

- Use remark-gfm (with `singleTilde: false`, ADR 0211), remark-frontmatter (`yaml`), remark-math
  (syntax only; KaTeX rendering stays with folio-7aq.6), the definition-list micromark/mdast
  packages directly (not the remark-definition-list wrapper, which re-exports
  hast-util-to-mdast), mdast-util-to-hast and hast-util-to-html directly (no remark-rehype or
  rehype-stringify: plain functions make the hast stage seam simpler, ADR 0212).
- Write micromark + mdast extensions in-repo for sub/sup, mark and abbreviation definitions
  (ADR 0211), each with from-markdown and to-markdown halves and tests.
- Alerts, emoji and abbreviation expansion happen at the mdast-to-hast / hast stage only; the
  mdast keeps the source text, so serialize keeps `[!NOTE]` and `:smile:`.
- Emoji names come from gemoji 8.1.0 (GitHub's list); heading slugs from github-slugger 2.0.0;
  front matter data from yaml 2.9.1 (core schema, `maxAliasCount` 100).
- Every version is pinned exactly in package.json.

## Consequences

- Four small parsers are Folio's to maintain (`syntaxSubSup.ts`, `syntaxMark.ts`,
  `syntaxAbbr.ts`; `syntaxMark.ts` follows micromark-extension-gfm-strikethrough's design).
- remark-math pulls katex 0.16.x in transitively for its unused HTML half; folio-7aq.13/.14
  must check it is tree-shaken out of the page bundle, and folio-7aq.6 picks its own katex pin.
- `markdownExtensions` in `src/markdown/processor.ts` lists the registered extensions.

## Alternatives considered

- **The text-transform plugins above:** no serializer, so the WYSIWYG phase could not write
  these constructs back; also they cannot honour backslash escapes.
- **markdown-it plugins:** rejected with markdown-it itself (ADR 0008).

## References

- SPEC 4.1, 3.3; ARCHITECTURE 3.1; ADR 0008, 0030, 0211, 0212
- Beads: folio-7aq.4, folio-7aq.6, folio-7aq.13, folio-7aq.14
- micromark extension authoring (Context7 /micromark/micromark, readme "Creating a micromark extension")
- remark-gfm options (`singleTilde`): https://github.com/remarkjs/remark-gfm
- mdast-util-to-hast options and handlers: https://github.com/syntax-tree/mdast-util-to-hast
- yaml options (`maxAliasCount`, core schema): https://eemeli.org/yaml/ (Context7 /eemeli/yaml/v2.9.1)
- gemoji: https://github.com/wooorm/gemoji; github-slugger: https://github.com/Flet/github-slugger

## Amendment (2026-12-10, folio-7aq.6)

remark-math is replaced by micromark-extension-math 3.1.0 + mdast-util-math 3.0.0 used directly, with an
in-repo inline construct that applies Pandoc's dollar rules (ADR 0261). The mdast nodes are unchanged.

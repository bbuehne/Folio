# 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.2

## Context

The file must look like the preview and load with the network off: no external stylesheet, font, image or script.

## Decision

- **Styles.** The built-in stylesheets the rendered Markdown uses (`render/preview.css`, `code.css`, `math.css`,
  `mermaid.css`, `vega.css`, `map.css`, plus `export/export.css` for the page frame) are imported as text with Vite's
  `?inline` in `src/export/styles.ts`, a chunk loaded on the first export. A Vitest guard fails when a render module
  imports a stylesheet missing from that list. The build-time text must contain no URL except `data:`; `buildStylesheet`
  throws otherwise. The user's preview stylesheet (`styles\preview.css` in the app data, ADR 0271) is appended after the built-in
  ones with `@import` rules dropped and every non-`data:` `url()` turned into `none`. `</style` is escaped.
- **KaTeX.** Only when the content has `.katex` output: KaTeX's stylesheet is included and its 20 woff2 fonts are read
  from the app origin and embedded as `data:font/woff2;base64,...` (about 340 KB of base64). The Vite plugin that drops
  woff/ttf (ADR 0263) now also applies to the `?inline` copy.
- **Font license.** The KaTeX fonts are SIL OFL-1.1, which is not on the literal license allowlist; ADR 0263 accepted
  it as "similarly permissive" (Accepted (revisit)). An exported file is a redistribution of the fonts: OFL-1.1 allows
  bundling and redistribution with any work, provided the copyright and license travel with them and they are not sold
  alone. Each font keeps its own copyright and license in its name table (embedded unmodified), and the file carries an
  HTML comment naming the fonts, the license, the copyright holders and the Reserved Font Names. **This relies on ADR
  0263 and is flagged for the owner.** If the owner rejects OFL, the fix is to leave the fonts out (math then falls back
  to system fonts) or use another math font.
- **Code highlighting** is baked in: Shiki's per-token custom properties (`--sl`, `--sd`, `--sh`) are in the markup and
  `code.css` picks the theme's colour.
- **Theme.** The file uses the app's theme at the time of export (`html[data-folio-theme]`: light, dark or
  highContrast, with the matching `color-scheme`). Mermaid, Vega and map colours are drawn for that theme, so a file that
  followed the reader's `prefers-color-scheme` would mix colours. Recorded as revisit: an "export as light" option may be
  wanted for printing.
- **No script.** No `<script>` is ever written; `prepareContent` removes script, iframe, object, embed, link, meta,
  base, form, template, non-SVG style and every `on*` attribute even though sanitization already did, and SVG `href`s are
  kept only for `#fragment` or `data:`. The file's CSP is
  `default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'`
  and it sets `referrer no-referrer`. Links stay links (to `https:`/`mailto:`, and in-document links are pointed at the
  `user-content-` ids).
- **Interactive parts** (copy buttons, line-number toggles, map pan/zoom) are not in the file; task checkboxes are
  disabled.

## Consequences

- An exported Markdown file with math is about 0.5 MB larger than one without.
- The look follows the preview's styles but is not compared pixel by pixel with it (only checked by eye during
  development and through the Playwright checks of fonts, colours and drawn sizes).

## Owner decision (2026-12-10)

The owner accepted SIL OFL-1.1 as "similarly permissive" for fonts (docket q12): exports keep embedding KaTeX's fonts unmodified, with the license notice in each file.

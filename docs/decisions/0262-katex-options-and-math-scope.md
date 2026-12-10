# 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.6

## Context

KaTeX 0.19.1 (MIT) renders TeX to HTML (and optionally MathML). Its `trust` option gates `\href`,
`\url`, `\includegraphics`, `\htmlClass`, `\htmlId`, `\htmlStyle`, `\htmlData`; `strict` controls
warnings; `maxSize`/`maxExpand` bound sizes and macro expansion; macros defined with `\gdef` persist in
the `macros` object across calls.

## Decision

Options (`src/render/math.ts`): `output: 'html'`, `throwOnError: true`, `trust: false`, `strict:
'ignore'`, `maxSize: 50` (em), `maxExpand: 1000`, `globalGroup: false`, and a fresh `macros` object per
formula (no `\gdef` leak between formulas, tested). Formulas over 20,000 characters are refused with
an error box.

- **HTML only, no MathML.** MathML would need a third scope vocabulary (`math`, `mi`, `annotation` ...)
  in the allowlist. Accessibility instead: the formula root has `role="img"` and `aria-label` = the TeX
  source (KaTeX marks its HTML `aria-hidden`). Revisit when MathML in WebView2 is worth the allowlist.
- **trust: false.** The trust-gated commands render as error-coloured source text, never as links,
  images, ids, classes or styles (tested in the math XSS corpus, node, jsdom and Edge).
- **Errors.** `throwOnError: true` and the worker catches: a bad formula becomes an inline error box
  (`span` inline, `div` display) with the title "Math error", KaTeX's message and position, and the
  source in `code`, marked `data-folio-error="true"`. The rest of the document renders; each error box
  counts once in `render.completed.blockErrors`.
- **Math scope allowlist** (`blockPolicy.ts`): tags `span`, `div`, `code`, `svg`, `path`, `line`; the
  KaTeX classes (from the installed `katex.css`, guarded by a test) and Folio's; styles limited to the
  properties KaTeX emits (height, vertical-align, top, bottom, left, margins, padding-left, widths,
  min-width, border widths and styles, colours as hex or names, `position: relative`) with lengths up to
  four integer digits; SVG `width`, `height`, `viewBox`, `preserveAspectRatio`, `path d` (path syntax
  only) and `line` coordinates. A survey of KaTeX 0.19.1 output over its test corpus produced this list.

## Consequences

- `\color{...}` and `\textcolor` work with names and hex; other colour syntaxes are dropped with the
  whole `style`.
- A KaTeX upgrade must re-run the class test and the survey (`katex-survey` in the folio-7aq.6 notes).

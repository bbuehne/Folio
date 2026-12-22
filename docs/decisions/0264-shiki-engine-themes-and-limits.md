# 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.10

## Context

SPEC 4.1 asks for Shiki highlighting with bundled grammars and themes (offline), light/dark following
the app theme. Shiki 4.6.1 (MIT) offers an Oniguruma WebAssembly engine and a JavaScript regex engine
(`oniguruma-to-es`), fine-grained bundles (`shiki/core` plus per-language and per-theme modules) and
multi-theme output.

## Decision

- **Engine.** `createJavaScriptRegexEngine({ forgiving: true })` in the render worker: no WebAssembly,
  so the page CSP needs no `wasm-unsafe-eval` and no change at all. Forgiving mode skips the rare
  patterns the JS engine cannot translate instead of failing the grammar.
- **Bundling.** `shiki/core` + `shiki/engine/javascript` + explicit `import('shiki/langs/<id>.mjs')`
  loaders for the grammars of ADR 0265, each its own chunk loaded when a document first uses it; the
  worker is built as an ES module worker (`worker.format: 'es'` in vite.config.ts) so chunks split.
- **Themes.** github-light (github-light-default since ADR 0815: github-light keywords were 4.3:1), github-dark, github-dark-high-contrast. Tokens are rendered once with all
  three (`codeToTokensWithThemes`) and written as `style="--sl: #..; --sd: #..; --sh: #.."`; `code.css`
  picks one by `html[data-folio-theme]`, so a theme change re-renders nothing. Font styles become
  classes (`fi`, `fb`, `fu`, `fs`). The block background stays the preview's `--folio-md-pre-bg`
  (preview.css), not the theme's, so code blocks match the rest of the preview.
- **Unknown languages** (and no language): plain text, one `span.line` per line, escaped (text nodes).
- **Limits.** Blocks over 100,000 characters are not highlighted (plain); lines over 2,000 characters
  are not tokenized past that (`tokenizeMaxLineLength`). Highlighting runs in the worker, so even a
  large block never blocks typing; the limit bounds worker time and DOM size.

## Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

- dist: 4,891,806 bytes / 24 files before; 7,965,145 bytes / 123 files after. Of the 3.07 MB: grammars
  2.45 MB as 56 lazy chunks (only fetched when a document uses the language), katex.js 259 KB (lazy),
  KaTeX woff2 fonts 256 KB, Shiki core 106 KB (lazy), themes 37 KB, render worker +31 KB, editor.js
  +12 KB (seam, toolbar, policy), editor CSS +30 KB (KaTeX CSS and Folio styles).
- First render of a small math document (KaTeX load + fonts): about 146-150 ms render.completed.
- A 1,100-line TypeScript block (79,205 characters, 24,200 token spans): first render 1,230 ms
  (worker; the page stays responsive). Typing in a paragraph beside it, 10 keys 200 ms apart:
  render.completed 51-79 ms per key; longest gap between animation frames 16.9 ms (no stall).
- A 5,000-line block (371,705 characters, over the limit, plain): first render 405-465 ms; typing
  beside it 22-46 ms per key; longest frame gap 16.9 ms.
- WebView2 (App.Wpf test): a document with two formulas and a highlighted block reaches
  render.completed in about 145 ms.

## Consequences

- Revisit the 100,000-character limit with real documents; it trades colour for worker time.
- A grammar whose regexes the JS engine cannot translate highlights partially rather than failing.

## Amendment 2026-12-22 (folio-0rg): a line gets 3 s, not Shiki's default of 500 ms

Shiki stops colouring a line after `tokenizeTimeLimit` (default 500 ms) and shows the rest of it in one colour. It counts
elapsed time, so on a PC busy enough to keep the worker waiting, `const x = 1;` came out as one piece, and that result stayed
until the block was rendered again. Seen twice in 16 test runs under artificial CPU load; no user has reported it.

`HIGHLIGHT_LINE_LIMIT_MS` is now 3,000. The limit stays, because it saves the rest of a document from one line that a grammar
handles very badly: without it such a line could use up the time limit of the whole render (ADR 0862), and the document would
not show at all. The cost: such a line now takes up to 3 s instead of 0.5 s, in the worker, so typing is not held up; ten of
them would use up the 30 s a small document gets. No such line is known with the bundled grammars.

**Platforms.** Page TypeScript only, the same everywhere. No stored data, no platform service.

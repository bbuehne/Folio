# 0274. The `--folio-md-*` variables are the contract between preview stylesheets

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.11

## Context

Several stylesheets paint inside the preview pane: `preview.css`, `csv.css`, the maths and code stylesheets of the
async-block work (folio-7aq.6, .10), and the user's `preview.css`. They must follow the theme without each knowing
the palette.

## Decision

Stable names, declared on `.folio-pane-preview` in `src/render/preview.css` (documented in its header comment), with one
value set per theme (`light` base, `dark`, `highContrast`):

| Variable | Meaning |
|---|---|
| `--folio-md-bg`, `--folio-md-fg`, `--folio-md-muted`, `--folio-md-border` | page, text, secondary text, rules and borders |
| `--folio-md-code-bg`, `--folio-md-pre-bg`, `--folio-md-stripe` | inline code, code blocks and table headers, striped rows |
| `--folio-md-link`, `--folio-md-mark` | links, `<mark>` |
| `--folio-md-note`, `-tip`, `-important`, `-warning`, `-caution` | alert accents |
| `--folio-md-error` | error text (a failed maths expression or diagram) |
| `--folio-md-syntax-fg`, `-comment`, `-keyword`, `-string`, `-number`, `-function`, `-variable`, `-constant`, `-tag`, `-attr`, `-type`, `-deleted`, `-inserted` | code token colours (GitHub's palette per theme) |
| `--folio-md-font`, `--folio-md-mono` | body and monospace font stacks |

- A first-party stylesheet uses these, never a literal colour, so a theme switch and a user override reach it.
  New names get added here (one more line per theme block) and in the header comment.
- `pre` text uses `--folio-md-syntax-fg`; a highlighter should colour tokens with the `--folio-md-syntax-*` names and
  leave the background to `--folio-md-pre-bg`.
- Users override a variable by declaring it on `.folio-markdown` (ADR 0271).
- The names are API once users depend on them (SPEC 4.1 custom CSS): renaming one needs an ADR.

## Consequences

- The code and maths stylesheets of the parallel task reuse the existing names and the new `--folio-md-syntax-*` and
  `--folio-md-error` ones; any extra name they need is added in the three theme blocks of `preview.css` by whoever merges.

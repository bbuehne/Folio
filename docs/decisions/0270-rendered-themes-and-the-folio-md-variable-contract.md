# 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.11

## Context

SPEC 4.1 wants light and dark rendered themes that follow the app theme, GitHub alerts with distinct colours, and a
GitHub-like default stylesheet. The M1 theme path already exists: the host sends `theme.changed {mode}` (and the
mode in `bridge.hello`), and the page sets `data-folio-theme` (`light`, `dark`, `highContrast`) on `<html>`
(`monacoAdapter`). `preview.css` (folio-7aq.14) already defined a first set of `--folio-md-*` variables.

## Decision

- **Themes are CSS variables, never JavaScript.** `preview.css` declares every colour as a `--folio-md-*` custom
  property on `.folio-pane-preview`: light as the base, and one override block each for
  `html[data-folio-theme='dark']` and `'highContrast'`. A theme switch therefore restyles the existing DOM: no
  re-render, same nodes, same scroll position (Playwright `themes.spec.ts` checks all three).
- **The pane background and text colour moved from `views.css` into `preview.css`** (`--folio-md-bg`, `--folio-md-fg`)
  so one file owns the preview's palette. `color-scheme` is set per theme so scrollbars and the task-list checkboxes
  follow it.
- **Palette.** Light is GitHub's light palette. Dark keeps the editor's `#1e1e1e` page and `#d4d4d4` text (so the split
  view is one surface) with GitHub's dark accents. Own CSS throughout; `github-markdown-css` is not used and nothing is
  added to `THIRD_PARTY_NOTICES.md`.
- **Alerts** (markup from the Markdown module, ADR 0211): a coloured left rule, a tint of the same colour
  (`color-mix(... 8%, transparent)`) and a title with a 16 px icon. The icon is an inline SVG in a `data:` URL used as
  a CSS `mask` over `currentColor`, so it takes the title colour in every theme, needs no network and no asset
  file, and is allowed by the page CSP (`img-src data:`). Icons are drawn for Folio (stroke shapes), not copied from
  Octicons.
- **High contrast.** `data-folio-theme='highContrast'` (the M1 handling: the host maps the Windows contrast theme) is a
  black page, white text and borders, yellow links, and its own five alert colours; every pair is at least 7:1.
  Independently, `@media (forced-colors: active)` (the engine recolouring to the system palette) drops tints and
  striping and sets the alert icon's background back to `CanvasText` with `forced-color-adjust: none`, because a mask
  icon is a background and would otherwise be forced to the invisible canvas colour.
- **Other stylesheets follow.** The CSV table (`csv.css`) already reads the variables; it now also uses the shared font
  variable. Code highlighting and maths (folio-7aq.6, .10) read `--folio-md-syntax-*` and `--folio-md-error`. The
  full list is the header comment of `preview.css` and ADR 0274.

## Consequences

- Dark/light striping, blockquote, `kbd`, footnote and task-list styles follow GitHub's; headings keep GitHub's sizes.
- A new theme is one more override block. Accent colour from Windows is not used in the preview (links stay GitHub blue).
- **Not verified:** the forced-colors rules were exercised only by Playwright's `forcedColors: 'active'` emulation, not
  under a real Windows contrast theme; the `highContrast` palette was checked by computed colours, not by eye on a
  contrast theme.

# 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.1
- **Amended by:** [ADR 0614](0614-light-print-theme.md) (`print.theme`, default light: dark documents print light unless set to `document`)

## Context

File > Export > PDF... and File > Print... (SPEC 5.8) need page size and margins, a print stylesheet, and a decision on what
is printed. The page already produces a self-contained export document (ADR 0600 to 0602).

## Decision

- **Settings** (settings.json, `print` group, schema descriptors in `SettingsSchema`): `print.pageSize` (`auto` | `letter` |
  `a4` | `legal` | `a3` | `a5`, default `auto`), `print.orientation` (`portrait` | `landscape`, default portrait),
  `print.marginMm` (0 to 50, default 20), `print.backgrounds` (default true), `print.headerAndFooter` (default false).
  `auto` is Letter for US, CA, MX, CL, CO, VE, PH, GT, CR, PA, DO, SV, HN, NI, PR and BZ regions and A4 elsewhere.
  Page size and orientation apply to the PDF. For Print the system dialog's choices win (paper, orientation, copies,
  duplex, colour, page range); margins, backgrounds and header/footer still come from the settings.
- **Print stylesheet** in `src/Folio.Web/src/export/export.css` (`@media print`, no `@page`: the engine is given the sheet
  and margins): full-width article, wrapped code, tables that repeat their header row, no breaks inside code blocks, quotes,
  images, alerts, diagrams and display math, headings kept with what follows, orphans/widows 3, exact colours.
- **Dark documents** print dark: the export carries the app theme at export time and the bridge cannot override it
  without a schema change (out of this task's scope). Light text on white paper would vanish, so for a dark or
  high-contrast document backgrounds are always printed and the html background is painted in the print rules. A forced
  light print theme is filed as a follow-up.
- **Header/footer** off by default; when on, the footer URI is blanked so the made-up host never prints.
- **Gestures:** Print is Ctrl+Alt+P (Ctrl+P is Quick Open, ADR 0543); Export to PDF has none.
- **Scope:** Markdown documents only (see ADR 0612).

## Consequences

- The settings are editable only in settings.json; Settings window controls are a follow-up.
- A dark-theme print is dark until the follow-up lands.

## Not verified

Ctrl+Alt+P inside the running app; printing to a physical printer.

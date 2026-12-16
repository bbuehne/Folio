# 0612. Print and PDF scope: Markdown only for 1.0 work so far

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.1
- **Amended by:** [ADR 0613](0613-print-and-pdf-of-html-documents.md) (HTML documents are printed since folio-hgo), [ADR 0830](0830-latex-export-and-print-use-the-compiled-pdf.md) (LaTeX documents export and print their compiled PDF since folio-06s.2)

## Context

Markdown documents have the export document. HTML documents live in the isolated user-content view with no bridge.
LaTeX is out of 1.0 (owner decision q7).

## Decision

- Export to PDF and Print are available for Markdown documents only (`CanExportPdf` / `CanPrint`); the commands are
  disabled for everything else and nothing is shown.
- **HTML documents:** not supported now. The isolated view can print itself, but that needs its own design (the view owns
  the page, scripts may be on, headers and layout differ). Filed as a follow-up bead discovered from folio-u6y.1.
- **LaTeX:** "LaTeX prints the compiled PDF" is out of scope (q7); not implemented.

## Consequences

Users of HTML documents cannot print from Folio yet.

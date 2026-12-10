# 0305. Charts: relative-file data, interaction and links are deferred

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Context

SPEC 4.1 mentions chart data from a relative file path next to the document.

## Decision

Refused for now: any `data.url` is an inline error box. Reading a sibling file needs a CSP `connect-src`
change, a host-served document-folder fetch (as images, ADR 0233) or a new bridge message, each a
security-surface decision of its own.

**Deferred, recommended follow-up:** serve data files through the existing document-file route with the
same containment checks as images, and let the chart worker's loader fetch only that. Until then the
relative-data sections of `fixtures/markdown/vega.md` and `vega-lite.md` render error boxes.

Also not built: tooltips, signals bound to input, pan/zoom, hyperlinks (static SVG; `<a>` is unwrapped).

# 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-124 (discovered from folio-7aq.18)

## Context

1. The fixture Gantt spans seven days. With no `tickInterval`, Mermaid 12.4.1 (`ganttDiagram`, `makeGrid`) hands the
   axis to d3, which for that span picks 12-hour ticks; the default label format is `%Y-%m-%d`. Result: 13 labels,
   `2026-12-01 2026-12-01 2026-12-02 ...`, crowded and repeated. Confirmed in Edge by the e2e test failing with the fix
   removed.
2. The `<sub>` in the "Allowed" paragraph looks clipped in the baselines. Measured in Edge (box, text range, overflow
   of every ancestor): nothing is clipped. The sub is 12 px, lowered below the baseline, and the following comma
   sits on the normal baseline, so it reads as a raised mark glued to the `b`. Same as GitHub's rendering.

## Decision

1. Mermaid offers no span-aware setting (`tickInterval` is fixed, `axisFormat` cannot know the span; a document may
   still set both), so Folio post-processes the rendered SVG (`mermaidGantt.ts`, called from `sanitizeMermaidSvg`):
   on each `g.grid` axis, a tick whose label equals the previous tick's label is removed with its grid line.
   The first tick of a run (the start of the day) stays. Non-neighbouring repeats (`%H:%M` across days) stay.
2. No CSS change for `<sub>`; the finding is recorded here and tested (`renderingFixes.spec.ts`: glyph box inside the
   paragraph, no clipping ancestor). Not a defect to fix.

## Consequences

- Spans of a few days lose the half-day grid lines; one labelled line per day remains. Longer spans are unchanged
  (the recorded multi-week Gantt has no duplicates).
- Revisit if Mermaid adds an automatic tick interval for Gantt, or if the half-day grid matters to someone.

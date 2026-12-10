# 0321. Playwright snapshot tests over the fixtures

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.18

## Context

SPEC 8.1/8.2 and ARCHITECTURE 10 call for rendering snapshots per fixture, light and dark.

## Decision

`tests/e2e/snapshots.spec.ts` renders every Markdown fixture and `fixtures/data/sample.csv` / `.tsv` in Rendered
mode (the fake host of `harness.ts`, the real built page), waits on render-complete, and compares `#folio-preview`
with `toHaveScreenshot`:

- viewport 900 px wide, height grown to the document, rounded up to 100 px (Mermaid sizes boxes from measured text,
  so the height varies by a pixel or two between runs), capped at 12000 px;
- `animations: 'disabled'`, `caret: 'hide'`, `threshold: 0.2`, `maxDiffPixelRatio: 0.01` (set in `playwright.config.ts`);
- the document folder host is served from `fixtures/markdown`, so relative images load for real; remote content
  stays blocked (a console "Failed to load resource" for it is the lockdown working and is ignored, other page
  errors fail the test);
- a guard test fails when a Markdown fixture is neither snapshotted nor listed as skipped (`long-document.md` is
  skipped: 150 KB of generated text, covered by `preview.spec.ts`);
- light and dark are separate fresh pages. Three theme-switch tests (`mermaid`, `kitchen-sink`, `vega-lite`) open
  light, switch to dark and compare with the fresh dark baseline (at most 6000 differing pixels; two renders of one
  page differ by 100 to 1600). They prove the themed redraw finished before render-complete. They only compare and
  skip themselves when baselines are updated, so the fresh render owns every baseline.

HTML and LaTeX fixtures are not rendered by this page (the isolated HTML view is a later task).

Baselines: `tests/e2e/__screenshots__/snapshots.spec.ts/<name>-<theme>.png`, committed; `snapshotPathTemplate` has
no platform or project part. Regenerate with `pnpm run build` then `pnpm run test:e2e:update`, and look at every
changed PNG before committing. Regenerate when rendering changes on purpose: a theme or renderer change, a new block
kind (Leaflet maps change `geojson` and `topojson`), relative chart data (ADR 0323).

## Consequences

About 30 s more e2e time and 2.4 MB of PNGs in the repository.

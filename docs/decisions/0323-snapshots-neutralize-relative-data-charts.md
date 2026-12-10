# 0323. Snapshots neutralize charts with relative data (temporary)

- **Status:** Superseded (folio-brw, 2026-12-10): folio-7aq.20 merged first; the snapshot spec now serves the fixture folder's data files through the fake host's `content.readData` and the charts render for real. The neutralization code is removed.
- **Date:** 2026-12-10
- **Task:** folio-7aq.18 (real fix: folio-7aq.20; Beads folio-brw)

## Context

Vega specs that load a data file next to the document render an error box today (ADR 0305). folio-7aq.20 will make
them render charts. The two states differ in height, which would move everything below them in a baseline.

## Decision

This is a **temporary** measure. `snapshots.spec.ts` finds the Vega and Vega-Lite fences whose spec has a non-http
`"url"` and, before the shot, replaces those blocks (by index among the chart blocks) with an empty box of fixed
height and a dashed outline. The baselines therefore do not change when folio-7aq.20 lands.

**Plan for the real fix:** after folio-7aq.20 is merged, delete `relativeDataCharts` and `neutralizeCharts` from the
spec and run `pnpm run test:e2e:update`. The spec's folder host already serves `data/cars.csv` and `data/cars.json`
from `fixtures/markdown`. A Beads issue (discovered from folio-7aq.18) tracks it. Until then the snapshots do not
show whether those charts render.

The `geojson` and `topojson` baselines currently show the code fences; they change on purpose when Leaflet maps are
built.

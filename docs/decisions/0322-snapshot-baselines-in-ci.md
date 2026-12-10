# 0322. Snapshot baselines are compared in CI with a tolerance

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.18

## Context

The baselines of ADR 0321 were made on the owner's Windows 11 machine. CI is windows-latest (Windows Server, a
possibly different Edge build and font set), so pixels can differ. Generating baselines in CI is not allowed.

## Decision

CI compares against the committed baselines with the tolerance of ADR 0321 (1 percent of pixels, colour threshold
0.2), which absorbs antialiasing and sub-pixel text differences but not a missing block, a wrong colour or a layout
change. The page uses system fonts (Segoe UI, Consolas) that exist on both machines; KaTeX fonts are bundled. No
platform-specific baseline is kept. If CI reports differences that are font or Edge-build noise, the remedy is to
raise the tolerance in `playwright.config.ts`, or to regenerate the baselines on a machine whose output CI matches;
never a CI-only update job. The CI job already uploads the `playwright-report` artifact, which holds expected,
actual and diff images of any failure.

## Consequences

**Unverified:** no CI run had compared these baselines when this was written. The first run after merge may fail on
fonts; that is the signal to apply the remedy above.

# 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 8.1/8.2: every milestone gate takes light and dark screenshots with
`tools/Folio.Snap` into `docs/screenshots/mN/`. CLAUDE.md: never modify
`fixtures/` originals; automation always runs with a temp data dir.

## Decision

- `Folio.Snap --exe <Folio.exe> --out <dir> --manifest <snap.json>` (net10.0
  console, references Folio.Core only for the pipe client and identity).
- Manifest v1 (`SnapManifest`, strict: unknown members are errors, comments
  and trailing commas allowed): `defaults {width,height,themes}` and `shots[]`
  with `name` (lowercase-kebab, unique), `files[]` (each `path` relative to the
  manifest, or `name` + `base64` for generated inputs such as invalid UTF-8),
  `viewMode`, `width`, `height`, `themes` (default light and dark).
- Run: temp root `%TEMP%/folio-snap/<guid>` with `data/` and `inputs/<shot>/`;
  every input is copied there (attributes reset), Folio is started with
  `--automation --data-dir <temp>/data` and `FOLIO_DATA_DIR` removed from its
  environment. The first `setTheme` doubles as the readiness probe. Per shot:
  open once, then per theme setTheme, waitRendered, capture, move the PNG to
  `<out>/<name>-<theme>.png`; then close. Finally quit, wait for exit, require
  exit code 0.
- Every step has a timeout (startup/step/render/exit, defaults 60/60/60/30 s,
  overridable) and races Folio's process exit. No sleeps anywhere.
- Exit codes: 0 ok, 1 failure (message names shot and step; Folio is quit or
  killed; the temp dir is kept and printed), 2 usage or manifest error.
- `tools/Folio.Snap/m1.snap.json` is the M1 gate manifest.

## Consequences

- Fixture originals are only read. Shots are reproducible because each run
  has an empty data dir (no session restore, no recent files).
- Adding a shot is a manifest edit; its validation is unit tested.

## Alternatives considered

- **Command-line shot lists:** unreadable for 5+ shots with several files.
- **Snap inside the test projects only:** the gate needs a tool the
  orchestrator runs by hand.

## References

- SPEC 8.1, 8.2; ADR 0110-0112
- `tools/Folio.Snap/README.md`; Beads: folio-72m.12

# 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3

## Context

SPEC 5.4: an agent writing many times a second must not make the editor flicker; reloads are rate-limited to "a few per
second", intermediate contents are skipped, and the final content always lands. The monitor already coalesces raw events
(ADR 0340) but a steady stream still produces a probe every 400 ms or more often.

## Decision

- `DocumentChangeOptions.MinReloadInterval` = 250 ms: the first change reloads at once; a change inside the interval
  waits until it ends, and a newer change replaces the waiting content (never queued).
- Content that arrives while a reload is in flight waits for its result, then is evaluated again (so it still lands).
- A reload that reports `Busy` (a save, a doc.open or another host edit in flight) or `Failed` is retried after the
  interval, at most `MaxReloadRetries` = 5 times; then a `ChangedOnDisk` notice says Folio could not reload it.

## Consequences

100 writes in one second end on the last content with at most six reloads (fake clock: `DocumentChangeStateMachineTests`,
`ChangePipelineTests`; real time: `ChangePipelineIntegrationTests`). Revisit the interval if users find it slow.
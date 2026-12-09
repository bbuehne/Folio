# 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0045 owed the end-to-end 50 MB measurement through WebView2's own IPC to folio-7aq.2 and said
to adopt `PostSharedBufferToScript` if chunking misses SPEC 5.10's "open a 50 MB text file
without freezing". The page had no bridge wiring yet (Monaco is folio-7aq.3), and the page build
id is not stamped by any build step yet.

Measured by `LargeDocumentTests` (Debug build, dev machine, 50 000 000 UTF-16 units with CRLF,
non-ASCII and emoji; UI wait = longest delay of an `Input`-priority dispatcher operation queued
every ~1 ms from another thread):

| Path | End to end | Longest UI wait | Mean UI wait |
|---|---|---|---|
| `doc.open` host -> page (chunked, ADR 0045) | 2.0 to 2.6 s | 9 to 32 ms | 1.2 to 2.1 ms |
| `doc.getText` page -> host | 1.5 to 1.8 s | 17 to 73 ms | 1.0 to 3.1 ms |
| New tab: WebView2 creation + page load + hello + `doc.open` of 50 MB | 2.0 to 2.9 s | 47 to 66 ms | 2.4 to 3.4 ms |
| New tab with a 5-character document | 0.36 to 0.57 s | 53 to 73 ms | 7 to 11 ms |

The new-tab rows exclude showing the test window (170 to 400 ms synchronous, a WPF/shell cost).

## Decision

- Keep chunked transfers (ADR 0045); do not adopt shared buffers. The UI thread never waits on the
  transfer: serialization and chunking run on a thread-pool thread, and each post is one short
  dispatcher operation.
- The tests assert a longest UI wait under 250 ms: a clearly felt hitch but far from a freeze,
  with headroom for CI and GC pauses. The measured numbers above are the baseline to compare.
- Until Monaco lands, the page keeps the latest `doc.open` as a plain string
  (`src/Folio.Web/src/host/pageHost.ts`) and answers `doc.getText` and `doc.flush` from it, so the
  host path is testable end to end. folio-7aq.3 replaces `PlainTextDocument` with the Monaco model.
- Build id: page `dev` (`src/buildInfo.ts`), host `EditorWebViewOptions.BuildId` default `dev`. A
  mismatch is only a warning (ADR 0048). Stamping a real id into both belongs with packaging.

## Consequences

- 2 s for 50 MB is the transfer alone; Monaco's own model creation and tokenization for 50 MB are
  not measured here (folio-7aq.3 and M8 must measure the page side with Monaco).
- The 250 ms bound would catch a regression to synchronous work on the UI thread.

## Alternatives considered

- **PostSharedBufferToScript now:** more code (buffer lifetime, no page-to-host equivalent) for a
  problem the measurements do not show.
- **A 100 ms assertion bound:** the dev machine already showed 73 ms; it would be flaky on CI.

## References

- SPEC 5.10; ARCHITECTURE 4.5, 6.5, 7; ADR 0045, 0048, 0090.
- Beads folio-7aq.2, folio-7aq.3.
- `tests/Folio.App.Wpf.Tests/LargeDocumentTests.cs`, `Infrastructure/UiLatencyProbe.cs`.

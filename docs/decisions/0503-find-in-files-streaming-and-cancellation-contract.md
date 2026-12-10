# 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.4

## Context

The panel (WPF, a later task) must show the first results at once, stay responsive while a search runs, replace a search
when the user types again, and show why files were left out. The engine lives in Core and must not depend on any UI thread.

## Decision

- `FindInFilesEngine.Start(FindInFilesQuery, CancellationToken)` returns a `FindInFilesRun` at once; all work runs on the
  thread pool.
- `FindInFilesRun.Results` (`IAsyncEnumerable<FileSearchResult>`, backed by an unbounded channel) yields one result per file
  with matches, as soon as that file is searched, in completion order (not path order). It ends when the run ends, whatever
  the reason. Each result holds the file's matches in file order, the path (full and relative, '/'-separated), the encoding
  used and a `TimedOut` flag.
- `FindInFilesRun.Completion` (`Task<FindInFilesSummary>`) never faults and never cancels. `Status` is `Completed`
  (including a capped search, `Truncated = true`), `Cancelled`, `InvalidQuery` (empty pattern, invalid regex with the parser's
  position and reason, missing folder; nothing searched) or `Failed` (the root could not be listed). It also carries files
  searched, files with matches, match count, skipped binary / large / unreadable files, timed-out files, ignored and excluded
  folders and the elapsed time. It completes after the last result was written.
- `FindInFilesRun.Cancel()` (and `Dispose`) stops it at the next file or at the next 512 lines / 1,024 matches of the file
  being searched; the caller's token does the same. Results already delivered stay valid.
- `FindInFilesSession` holds the newest run: `Start` cancels the previous run first, so only the newest search delivers
  results. The view model (ViewModels layer) owns one session per panel and marshals results to the UI thread itself.

## Consequences

- The WPF panel task (folio-y2u.6) binds to this contract; no engine change should be needed for it.
- Results arrive unsorted; the panel sorts or groups (by `RelativePath`) as it wants.
- A reader that never reads `Results` keeps them buffered; the match cap bounds that memory.

## Alternatives considered

- **`IAsyncEnumerable` alone, summary as a last item:** a discriminated stream is clumsier to bind and to test.
- **`IProgress<T>` callbacks:** couples the engine to the caller's synchronization context; a channel lets the caller choose.
- **Throwing `OperationCanceledException` from `Completion`:** every caller would wrap it; a status is simpler for a UI.

## References

- SPEC 5.7; ARCHITECTURE 4.6, 7 (threading); ADR 0500, 0501, 0502.
- https://learn.microsoft.com/dotnet/core/extensions/channels (System.Threading.Channels).

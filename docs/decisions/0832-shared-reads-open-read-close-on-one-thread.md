# 0832. SharedFile.ReadUpToAsync opens, reads and closes on one thread; atomic writes wait out a momentary hold

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Tasks:** folio-s67, folio-2jq
- **Builds on:** [ADR 0375](0375-reads-and-other-programs-replace-renames.md), [ADR 0813](0813-document-folder-images-read-into-memory.md)

## Context

**Reads (folio-s67).** ADR 0375 keeps every Folio read of a user's file open for the read only, because any open handle makes
another program's rename-over of that file fail on Windows. `SharedFile.ReadUpToAsync` (folder images for Copy as Rich Text and
HTML export, preview data files, the disk hash) opened the file for asynchronous I/O and awaited the read inside the `using`.
Each completion, and so the close, waits for a free thread-pool thread. Measured with a probe around the open, read and close of
a 4 MB image read back to back by `RichClipboard.BuildAsync` while a writer renamed over it (Windows 11 26200, Defender on,
Debug build):

| From the open call to the close | Alone, async read (2 runs) | In the Core suite (2,853 tests in parallel), async read (3 runs) | In the suite, this decision (3 runs) |
| --- | --- | --- | --- |
| Per read, p50 / p99 / max | 3.7-4.5 / 9.5 / 9.9-10.5 ms | 8-10 / 262-778 / 1,075-1,352 ms | 6.5-9.1 / 26-62 / 29-111 ms |
| Part of the time a Folio handle was open | 39 % | 88-95 % | 39-47 % |
| Longest single rename-over refused for | 43 ms (3 attempts) | 1,064-1,338 ms (69-85 attempts) | 41-71 ms (2-4 attempts) |

Of the open-to-close time alone, about 1 ms is the read and close; the open call itself took 3-9 ms for the first open after
each write and about 0.05 ms for the next ones (measured separately): the on-access virus scan, which runs inside the opener's
call. Folio cannot shorten that. The read was never done while encoding: the RTF hex encoding runs after the close (read done to
closed: p50 0.03 ms). With no reader at all, 0 of 450 renames were refused.

**Writes (folio-2jq).** `AtomicFile.WriteAllBytes` (export to HTML and PDF, settings, recent files, tab colours, crash report and
others) replaced an existing target with `File.Replace` once. A process that opens the just-written target without sharing
delete, as a scanner or indexer can, makes that replace fail with a sharing violation, "unable to remove the file to be
replaced" or access denied; `HtmlExportFileTests.Replaces_an_existing_file_whole` failed so once in a full Core run. Only
`SessionStore` retried this (its private `RetryTransient`). The document save handles it differently: a failed replace falls back
to an in-place write (ADR 0031).

## Decision

- `SharedFile.ReadUpToAsync` runs the synchronous `ReadUpTo` (open, read into a buffer sized from the length, close) inside
  `Task.Run`. Waiting for a pool thread now happens before the open, never with the file open. The token is checked before the
  read starts; a started read runs to its end (it is one read call for a local file). Signature and results are unchanged.
- `DocumentFile.LoadAsync` uses the same async pattern for whole documents and is not changed here: blocking a pool thread for a
  document read up to `MaxBytes` needs its own measurement (folio-jj3).
- `AtomicFile.RetryTransient` (moved from `SessionStore`, same rule: 3 attempts, 50 then 100 ms apart, only for access denied
  and IO errors 32, 33, 1175) now wraps the commit of every `AtomicFile.WriteAllBytes`. Each failed attempt leaves the target and
  the temp file as they were, so the retry is safe; the last failure is thrown as before and the target stays unchanged.
  `SessionStore` uses the shared helper (its session-file write no longer wraps the temp-file creation, only the replace).
  Error 1176/1177 (the replacement could not be moved) is not retried.
- Tests that race a rename-over against Folio reads model an agent's save racing one read, not a back-to-back read loop: the
  rename can never be strict (any handle refuses it), and against a loop that keeps a read in progress all the time whether it
  finds a gap within its 5 s retry depends on the runner. In-place writes and deletes still race the loop and stay strict.

## Consequences

- An agent's rename-over is refused by a Folio image or data read for the read itself plus the scanner's time at open, not for
  thread-pool latency: in the measurement above, the longest refusal fell from 1.3 s to 0.07 s under the same load (3 runs each; the machine's load varies between runs).
- A read of a slow network file blocks one pool thread for its duration (it held the handle that long before as well).
- Every atomic store write can take up to about 0.15 s longer when its target is held; a target held longer still fails.

## Revisit

If folio-jj3 changes `DocumentFile.LoadAsync`, or if a caller needs cancellation in the middle of a large read.

## Amendment 2026-12-17 (folio-jj3): document loads, on a dedicated thread

**Measured.** A scratch program loaded a 4 MB document at a random pace (0-20 ms apart) for 10 s while an "agent" thread saved
over it by temp + `File.Move(overwrite: true)` at a random pace, retrying a refused rename at once. A probe timed the open call to
the close for a copy of the old code (async handle, awaited reads) and of the new one; the real `DocumentFile.LoadAsync` was run
before and after the change. Thread-pool load was made inside the process, two ways: work items in the global queue, each
blocking its thread 2-20 ms and re-queueing itself (pool capped at 48 threads, 96 or 192 items: a FIFO wait of 62-141 ms for any
other work item), and await loops whose continuations stay on pool threads' local queues (96 loops; the global queue then waits 10-25 s).
Windows 11 26200, 24 cores, Defender on, Release build.

| Per load, open call to close (ms) | No load | Global queue busy | Local queues busy |
| --- | --- | --- | --- |
| Before: async handle, p50 / p99 / max | 5.4-6.0 / 13.5-27.2 / 51-54 | 15.5-15.6 / 31-123 / 62-171 | 574 / 1,233 / 1,233 |
| After: dedicated thread, p50 / p99 / max | 5.0-5.3 / 7.4-8.0 / 8.6-14.7 | 5.3-5.6 / 12.3-15.4 / 17.4-32.5 | 6.0 / 28.3 / 69.6 |

| Real `LoadAsync` | Load call p50 (ms) | Longest refused rename-over (ms) |
| --- | --- | --- |
| Before, no load | 9.4 | 18 |
| Before, global queue busy | 19.4-20.0 | 31-61 |
| Before, local queues busy | 590-625 | 1,200-1,231 |
| `Task.Run` (tried), global queue busy | 58-122 | 11-51 |
| After (dedicated thread), no load | 9.6 | 16 |
| After, global queue busy | 9.3-10.2 | 14-26 |
| After, local queues busy | 9.5-9.6 | 15-31 |

About 5 ms of each hold is the read plus the virus scan at the first open after a write, as above. Read completions are run from
the pool's high-priority queue, so a busy global queue cost the old code less than busy local queues did.

**Decision.** `DocumentFile.LoadAsync` opens, reads and closes synchronously, then hashes and decodes after the close, all on a
thread of its own (`Task.Factory.StartNew` with `LongRunning`, default scheduler), not on a pool thread as `ReadUpToAsync` does:
`Task.Run` held the file as briefly but queued the whole load behind a busy pool (3-6x slower above), and it would take a pool
thread for a read of up to `MaxBytes` (512 MB) or one from a slow share. A load is a user action (open, encoding change, session
restore), so a thread per load is cheap. Bytes, `DocumentLoadResult.Bytes`, encoding and BOM detection, the size limit and the
exceptions are unchanged. Cancellation: the token is checked before the open and again after the close, before decoding; a read
once started runs to its end (an awaited read was cancelled mid-read before). The open no longer runs on the caller's thread.

The same pattern was in `LatexPreviewSession`'s default `ReadPdf` (`useAsync: true`, `ReadExactlyAsync`): the next compile moves
its PDF over that file, retrying only 5 times 100 ms apart. It now reads synchronously inside `Task.Run` (its caller already runs
it on the pool, the PDF is at most 256 MB). `SharedFile.ReadFromStartAsync` lost its last caller and is removed. Left alone:
`TectonicInstaller` writes its download asynchronously (a file Folio creates; nothing renames over it while it is written) and
`RemoteResourceProxy` / `RemoteDataFetcher` read network streams. An Architecture rule
(`SharedReadRulesTests.No_file_is_read_through_an_asynchronous_handle_in_src`) refuses `RandomAccess.ReadAsync` and any open for
reading with `FileOptions.Asynchronous` or `useAsync: true` in `src/`; it flags all three pre-fix sites.

**Consequences.** An agent's save is refused by a document load for the read itself, whatever the pool is doing. A slow network
read blocks a dedicated thread instead of a pool thread. `ReadUpToAsync` stays on the pool: it serves many small reads (images,
data files) where a thread each would cost more than it saves. Not verified: network shares, a slow disk, many tabs restored at
once (one short-lived thread per load).

**Revisit** if a caller needs cancellation in the middle of a large read, or if loads become frequent enough that a thread per
load shows up in profiles.

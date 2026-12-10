# 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.4

## Context

SPEC 5.7: "skip `node_modules`, `.git`, `bin`, `obj` by default" and stay responsive on tens of thousands of files. A search
must also survive what agents leave in folders: minified bundles, logs of hundreds of MB, binaries, and the user's own
catastrophic regex. The settings schema (`SettingsSchema`) has scalar parsers only (bool, int, long, double, enum); a list
setting would need a new parser, writer and value-equality for an array inside the immutable `FolioSettings` record.

## Decision

- **Skipped folder names:** a constant, `WorkspaceDefaults.ExcludedDirectoryNames` = `node_modules`, `.git`, `bin`, `obj`,
  matched case-insensitively against a folder's own name at any depth. Not a settings key yet: adding a list type to the
  settings schema is a shared-contract change for one value. Callers can pass their own list
  (`FindInFilesQuery.ExcludedDirectoryNames`, `WorkspaceEnumerationOptions.ExcludedDirectoryNames`), so the settings key can be
  added later (with the Find in Files panel or the settings UI) without touching the engine.
- **Limits** (`FindInFilesLimits`, defaults used by the app):
  - `MaxFileBytes` 10 MiB: larger files are not read (the directory entry's size decides; a file that grew is caught by the
    read of `MaxFileBytes + 1` bytes) and are counted in `SkippedLargeFiles`. The editor opens larger files, but a search that
    reads them all would stall on log folders; 10 MiB covers any hand-written document.
  - `MaxMatches` 10,000: the search stops when the cap is reached; the summary reports `Truncated`. Exactly the cap is not
    truncation (each file is searched for one match more than the cap to tell the two apart).
  - `RegexMatchTimeout` 1 s, the .NET `matchTimeout` of the `Regex` (it bounds each match attempt). On a timeout the file is
    listed in `TimedOutFiles` (first 100 names), its matches found so far are reported with `TimedOut = true`, and the search
    goes on with the next file.
  - `MaxDegreeOfParallelism` min(processor count, 8): one producer lists files into a bounded channel (1,024); that many
    workers read, decode and match on the thread pool (`Parallel.ForEachAsync`). Nothing runs on the caller's thread.
  - Binary files: skipped when the first 8 KiB hold a NUL byte without a BOM and without the UTF-16-without-BOM shape (the
    editor's ADR 0034 rule), or when the editor's full decode calls them binary. Files above `SniffFirstAboveBytes` (256 KiB)
    are sniffed with an 8 KiB read first, so large binaries are not read whole; smaller files take one read.
  - Previews: lines longer than 250 characters are cut to a 250-character window starting 40 characters before the match,
    never splitting a surrogate pair.
- **Reads** follow ADR 0375: one `SharedFile` read per file (two for a sniffed large file), the handle closed before decoding
  and matching; no handle is ever held while matching.

## Measurements

`tests/Folio.Core.Tests/Search/FindInFilesBenchmarkTests` (trait `Category=Benchmark`), Windows 11 26200, NTFS on SSD,
Defender on, Debug build, 2 runs: 20,000 searchable Markdown files (200 folders, ~300 bytes each, 200 matches) plus 10,000
files in `node_modules` and 10,000 in a `.gitignore`d `build/`. Search: 0.30 to 0.31 s, first result after 32 to 34 ms,
20,001 files searched, 20,003 reads (the files, the `.gitignore` once more for its rules, the absent `.git/info/exclude`),
202 folders listed, 0 listings or reads under `node_modules` or `build/`. Generating and deleting the 40,000 files takes most
of the test's ~12 s. The files were just written (warm cache); a cold disk is not measured.

## Consequences

- Searches of a large log or a 20 MB generated file find nothing there; the summary says how many files were skipped and why,
  so the panel can show it.
- folio-y2u.6 (Find in Files panel, WPF) decides whether to expose the skipped-folder list in settings.

## Alternatives considered

- **A settings key now:** needs a list type in `SettingsSchema` (parser, writer, equality); deferred until a UI edits it.
- **No size limit, stream large files:** keeps a handle open for the whole match (ADR 0375) and stalls on logs.
- **`RegexOptions.NonBacktracking`:** no catastrophic backtracking, but no lookarounds (whole word uses them) or
  backreferences; the timeout keeps the familiar .NET syntax.

## References

- SPEC 5.7, 8; ADR 0034 (binary detection), 0375 (reads), 0500, 0502, 0503.
- https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex.-ctor (matchTimeout);
  https://learn.microsoft.com/dotnet/api/system.threading.tasks.parallel.foreachasync.

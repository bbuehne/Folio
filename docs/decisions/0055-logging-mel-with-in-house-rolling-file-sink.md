# 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.10 asks for rolling log files in app data; the crash handler (M8) and every later milestone need
them to diagnose problems. Core, ViewModels and the shell need one logging API that does not tie them to a
sink. Logs live in `%LOCALAPPDATA%\Folio\Logs` (`AppPaths.LogsDirectory`, ADR 0026). Users will share
logs in a public repo's issues, so they must not leak document contents. The CLI client and a second
Folio instance run as separate processes against the same folder.

## Decision

**API:** `Microsoft.Extensions.Logging` (`ILogger`/`ILoggerFactory`, MIT). Application code depends only on
the abstractions package. `Folio.Core` additionally references `Microsoft.Extensions.Logging` for the
`LoggerFactory` class.

**Sink: a small in-house `ILoggerProvider`, not Serilog.** Weighed:

| | In-house provider | Serilog + Extensions.Logging + Sinks.File (Apache-2.0) |
|---|---|---|
| New packages beyond MEL | 0 | 3 (+ transitive Serilog.Sinks.* pieces) |
| Startup cost | one task, one channel | sink pipeline, templates, enrichers |
| Multi-process | we control the file naming | `shared: true` uses a Windows mutex and flushes every write; rolling file names are shared across processes |
| Crash behavior | flush every time the queue drains | needs `flushToDiskInterval`/`buffered` tuning |
| Retention rules we want (count and total bytes, skip files in use) | about 40 lines | count only |
| Cost to us | about 300 lines we own and test | none, but a dependency to track for notices and updates |

The Serilog column is from the author's knowledge of Serilog.Sinks.File and was not re-verified against current docs; it does not change the outcome, which rests on dependency count and control.

The need is narrow (one line per event, size and day rolling, count and byte retention), so owning ~300
tested lines beats three more dependencies and their release cadence. The `ILoggerProvider` seam means
Serilog (or an OpenTelemetry exporter) can replace the file sink later without touching callers.

**Behavior** (`Folio.Core.Logging`, entry point `FolioLogging.Create(AppPaths | string, FolioLogOptions?)`):

- One line per event, UTF-8 without BOM, CRLF line ends: `2026-12-09T15:30:12.123-06:00 [INF] Category message | exception`.
  CR, LF, tab and control characters inside message or exception text are escaped (`\n`), so a stack trace
  stays on its event's line and the log is greppable. Scopes are not recorded (`BeginScope` is a no-op) until needed.
- Producers format and enqueue into a bounded `Channel` (8192) and never block. A full queue drops the new
  event and the writer later logs one warning with the count. A single background task owns the file and
  flushes whenever the queue runs empty, so a crash loses only events still in flight. `Dispose` completes
  the queue and waits up to 5 s; `FlushAsync()` is available for tests and the crash handler.
- Rolling: new file when the current one reaches `MaxFileBytes` (5 MiB) or the local date changes.
  Retention runs whenever a file is opened: keep at most `MaxFileCount` (10) files and `MaxTotalBytes`
  (50 MiB) total, newest first by last write time, never the file being written, only `folio-*.log`.
- **Multi-process:** every process writes its own file, `folio-<yyyyMMdd>-<HHmmss>-p<pid>-<n>.log`, opened
  with `FileMode.CreateNew` and `FileShare.Read` (readable by `type`/editors while running, never shared for
  writing). No two writers ever share a handle, so lines cannot interleave or corrupt. A file still open in
  another process cannot be deleted by retention; the failed delete is ignored.
- **Failure:** the folder is created on the writer thread. Any I/O failure (unwritable folder, disk full)
  switches the sink to a no-op for the rest of the session and reports once through
  `FolioLogOptions.FallbackReporter` (default: `Debug` and stderr). Nothing is thrown to callers, including
  when a message formatter or the reporter itself throws. Not retried within the session (revisit if disk-full
  recovery proves worth it).
- Minimum level is `FolioLogOptions.MinimumLevel` (default Information) and can change at runtime through
  `FolioLogging.MinimumLevel`, so the settings layer can wire a log-level setting later.

## Privacy policy (applies to all code that logs)

1. Never log document contents: no buffer text, selections, search queries over file content, clipboard, or
   fragments of any of them. Log sizes, counts, encodings, hashes (`ContentHash`) and durations instead.
2. File and folder paths reveal names and usernames. At Information and above log a path only as
   `LogPrivacy.HashPath(path)` (12 hex chars of SHA-256, case and separator insensitive). Raw paths may be
   logged at Debug and Trace only; Debug is off by default and a user shares such a log knowingly.
3. Exceptions are logged whole (type, message, stack). Callers must not put content into exception messages
   they construct. Exception messages from the OS can contain paths; this is accepted for Warning and above
   because diagnosing I/O failures needs them, and is called out in the future crash-report dialog (M8).
4. Rule 1 and 2 are reviewed by humans; the library cannot enforce them.

## Consequences

- New dependencies, both MIT, pinned in `Directory.Packages.props`: `Microsoft.Extensions.Logging` 10.0.14
  and `Microsoft.Extensions.Logging.Abstractions` 10.0.14 (plus their transitive Microsoft.Extensions.* DI and
  options packages, same license). The orchestrator updates `THIRD_PARTY_NOTICES.md`.
- A user who runs many Folio processes at once gets many small files, bounded by retention.
- Verified by tests: placement under an overridden data dir, size and day rolling, count and byte retention,
  retention skipping an in-use file, two concurrent writers, unwritable directory, flush on dispose, exception
  formatting. Not verified: behavior on a genuinely full disk (the unwritable-folder test covers the same code
  path through `Degrade`) and across real separate processes (two in-process writers share the same file naming
  rules; only the process id differs).

## Addendum 2026-12-21 (folio-yzu.5): addresses, Folio's own folders, and a check

- A web address is logged at Information and above only as scheme and host (`LogPrivacy.SiteOf`). The rest can hold text of a document.
- Folio's own folders are logged with the user's folder replaced by its variable (`LogPrivacy.OwnPath`), else hashed.
- A problem line of an export or a copy (`<address>: <reason>`) is logged as its reason only. The user still sees all of it in the message.
- Rule 4 changes: `LogTemplatePrivacyTests` scans every log call in `src/` at Information and above, and fails when a placeholder or
  argument that names a path or an address does not go through `LogPrivacy`. It cannot see text inside an exception or a message that
  code builds itself; those stay a matter of review.
- Crash reports (ADR 0800) copy the last log lines as logged, so the rules hold there too. The exception text itself is still whole (rule 3).

**Platforms:** Core. The variables are Windows'; other systems get the hash until a port names its folders.

# 0040. Command-line grammar and exit codes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.9 names the flags (`--new-window`, `--line N`, `--wait`) but not how
`--line` binds to paths, how errors are reported, or what the process returns.
`--wait` makes Folio usable as `$EDITOR`/git editor, and git treats any non-zero
editor exit as "abort", so exit codes are a contract. ARCHITECTURE 9 adds the
hidden `--data-dir` (ADR 0026). The parser lives in Core and must be pure.

## Decision

- Hand-written parser, `Folio.Core.CommandLine.CommandLineParser`, no third-party
  library: seven options do not justify a dependency (license, pin, notices) and
  System.CommandLine has no stable release.
- Grammar (left to right):
  - `--help`/`-h`/`-?`/`/?` anywhere before `--` shows help and wins over
    everything, including errors; otherwise `--version` does.
  - `--line N` / `--line=N` (N = 1..2147483647, ASCII digits only) applies to the
    **next** path. If no path follows, it applies to the only path when exactly
    one was given, so `folio a.md --line 5` works; otherwise it is an error. Two
    `--line` with no path between them is an error.
  - `--data-dir PATH` / `--data-dir=PATH` at most once; relative values resolve
    against the working directory. An option-looking next argument (`--x`) is
    never taken as a value.
  - `--` makes every later argument a path. Unknown options, a lone `-` (stdin),
    empty paths, wildcards, `" < > |` and control characters are errors; a `"`
    gets a hint about the `"C:\dir\"` quoting trap.
  - `--wait` needs at least one path.
  - Paths are resolved against the caller's working directory with
    `Path.GetFullPath(path, cwd)`; no file system access (file vs folder is the
    shell's business; `--line` is ignored for folders).
- Exit codes (`Folio.Core.CommandLine.ExitCodes`): 0 success; 1 unexpected
  internal error; 2 invalid command line; 3 no instance reachable or startable,
  or the connection was lost / the primary was shutting down before it
  acknowledged (nothing opened); 4 the primary rejected the request (bad
  request, no common protocol version, shell failure); 5 `--wait` only: the
  primary exited, crashed or shut down after acknowledging but before reporting
  the documents closed.

## Consequences

- `folio --line 5 a.md b.md` and `folio a.md --line 5` both behave predictably;
  `folio a.md b.md --line 5` fails loudly instead of guessing.
- The hidden `--automation` flag (ADR 0028) is currently an unknown option; the
  Snap task (folio-72m.12) adds it to the parser.
- The WPF startup glue (folio-72m.8) prints `HelpText`, the version and parse
  errors, and returns these codes.

## Alternatives considered

- **System.CommandLine:** still prerelease; its `--line` binding model would need
  custom code anyway.
- **`--line` applies to all paths, or to the last path:** surprising with several
  files; `file:line` suffixes were rejected because `C:` already uses a colon.

## References

- SPEC 5.9; ARCHITECTURE 9; ADR 0026, 0027, 0028, 0041
- Beads: folio-72m.5, folio-72m.8, folio-72m.12
- Path.GetFullPath(String, String): https://learn.microsoft.com/en-us/dotnet/api/system.io.path.getfullpath

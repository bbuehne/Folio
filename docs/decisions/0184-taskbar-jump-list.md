# 0184. Taskbar jump list from the recent store, applied through a seam

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.8 wants recent files and folders in the Windows jump list. WPF has `System.Windows.Shell.JumpList` (in the
framework; no new dependency).

## Decision

- `JumpListMapper` (App.Wpf, pure) maps the store's lists to `JumpListEntry`: title = name (plus `(parent)` when names
  collide), description = path, categories "Recent files" / "Recent folders", arguments `-- "<path>"` built with
  `WindowsCommandLine.BuildArguments` (new, shares the existing quoting rules). Cap: 10 entries total, 3 slots reserved
  for folders when present.
- Each entry is a `JumpTask` starting Folio.exe, so a click is an ordinary second launch through the single-instance
  pipe (ADR 0041). Not `JumpPath`: it needs a file-type registration.
- `JumpListService` applies at start (after first paint) and after each store change, coalesced into one UI-thread
  apply; failures are logged, never shown. `IJumpListSink` is the seam; `WpfJumpListSink` is the only code touching the shell.
  An item the user removes from the jump list is removed from the recent list.
- **Never applied with an overridden data directory** (tests, Folio.Snap, `--data-dir`): the jump list belongs to the
  user's Folio taskbar button.

## Consequences

- The real shell apply is not exercised by any automated test. Tests cover mapping, quoting (round-tripped through
  `CommandLineToArgvW` and Folio's parser), cap, the service with a fake sink and the `JumpTask`s built.
- Folder entries open the "later version" notice until M5 (ADR 0181); nothing records folders yet.

## References

- SPEC 5.8, ADR 0041, 0181; Beads folio-72m.11

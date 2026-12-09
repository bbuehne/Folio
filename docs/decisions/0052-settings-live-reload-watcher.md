# 0052. Settings live reload: directory watcher, debounce, hash guard

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

External edits must apply live (SPEC 5.10). Editors and agents save by in-place write, truncate then
write, temp file renamed over the target, delete then create, or rename-away then new file
(tools/agent-sim patterns). `FileSystemWatcher` may raise several events per save and can overflow
its buffer (Microsoft Learn: FileSystemWatcher remarks).

## Decision

- Watch the settings folder (not the file, which may vanish) with a `FileSystemWatcher`; react to
  any event whose `Name` or `OldName` is `settings.json` (case-insensitive) and to `Error`.
  Other files, including our own `.tmp` files, are ignored.
- Debounce with a one-shot timer (150 ms default, `SettingsStoreOptions.Debounce`), then re-read.
- Guard: SHA-256 (`ContentHash`) of the bytes last processed, whether read or written by us. If the
  hash is unchanged the reload is skipped, so our own writes cannot loop and no-op saves are free.
- Unreadable file (a writer briefly holds it): retry one debounce later, up to 8 times, then raise an
  UnreadableFile diagnostic; no fixed sleeps anywhere.
- Invalid JSON from outside: keep the last good settings, raise `DiagnosticsChanged`, never write.
  A later valid save clears the diagnostic and applies.
- Deleted file: effective settings become defaults (the file is "missing"); a re-created file applies again.
- `StartWatching()` is separate from construction. It creates the settings folder if missing (never
  the file) because a watcher needs an existing folder, then re-reads once to close the gap.
- Threading: `Current` and `Diagnostics` are immutable snapshots readable from any thread. Events
  from the watcher fire on a thread-pool thread; the shell marshals to the UI thread. `Update` raises
  `Changed` on the caller's thread. A subscriber exception on the watcher thread goes to
  `SettingsStoreOptions.SubscriberFailed`, or is rethrown there if no hook is set (not swallowed).
- `Dispose` disables and disposes the watcher and timer; events never fire afterwards.

## Consequences

- A delete-then-create gap longer than the debounce shows defaults briefly, then the new values.
- Watching only the directory costs one watcher per store; the shell should create one store.

## Alternatives considered

- **Poll the file:** simpler but slower to react and wasteful.
- **Watch the single file path:** misses rename-over on some editors and fails when the file is absent.

## References

- SPEC 5.4, 5.10; ADR 0026; tools/agent-sim/README.md; Beads folio-72m.2
- https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher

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

## Addendum (2026-12-21, folio-yzu.2): what counts as invalid JSON

- **Decision.** "Invalid JSON" above covers every content Folio cannot read reliably, not only what the parser refuses: a key written
  twice in the same object, a key or text that is not valid Unicode, and nesting beyond 64 levels. `JsonNode` reads lazily and used to
  accept the first two and fail later, outside the handling this ADR describes. All of it now gives the `InvalidJson` diagnostic: the
  last good settings stay (the defaults at start), and the file is never written until it is fixed.
- **How.** `Folio.Core.IO.TolerantJson` parses with `AllowDuplicateProperties = false` (`JsonDocumentOptions`, .NET 10), reads every key
  and string once, and turns every failure into `JsonException`. `SettingsSchema.Parse` also turns any other exception while reading a
  value into the same diagnostic, because it runs in the store's constructor and in its timer callback.
- **Stricter than before in one case:** a duplicate key inside an object Folio does not know used to be ignored. It is now a diagnostic,
  since saving such a file would keep the ambiguity.
- **Same reader for the other stored JSON:** the recent list (ADR 0060) and tab colors (ADR 0823) treat it as a corrupt file (start
  empty, keep a `.corrupt` copy at the next change), the session file (ADR 0080) as a corrupt session, the auxiliary window placements
  as none stored. A byte order mark is accepted in all of them.
- **Platforms:** Core only, the same on every platform; the file formats do not change.

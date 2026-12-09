# 0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

The settings file is edited by both the settings UI and people or agents (SPEC 5.10). On Windows,
a process that opens the file without `FileShare.Delete` breaks other tools' atomic saves
(note on folio-72m.1, from agent-sim).

## Decision

- Read: UTF-8 (BOM allowed). `JsonNode.Parse` with `JsonCommentHandling.Skip` and
  `AllowTrailingCommas`. A missing file is defaults and is not created until a setting changes.
  Empty, whitespace-only, non-object or invalid JSON is a file-level Error diagnostic.
- Open with `FileShare.ReadWrite | FileShare.Delete`, read fully, close. No handle is kept.
- Write (`SettingsStore.Update`): re-read and parse the file, set only the keys whose value differs
  between the old and new settings, keep every other key (known, unknown, user-formatted) in place,
  stamp `schemaVersion` (never lower a newer one), serialize indented UTF-8 without BOM.
  **Comments are lost on write** and formatting is normalized: `JsonNode` does not retain comments and
  no robust round-trip is available in the BCL. Documented on `SettingsStore`; the settings UI may say so.
- Atomic: temp file in the same folder (`settings.json.<guid>.tmp`), flush to disk, verify the
  target's hash is still what was merged (else retry, up to 3 times), then `File.Replace` (or
  `File.Move` when the file does not exist). The temp file is always removed. The temp-write, commit and
  cleanup, and the shared read, are `Folio.Core.IO.AtomicFile` / `SharedFile`, shared with recent files and documents;
  the hash check is this store's `beforeCommit` veto.
- Never overwrite an unusable file: if the on-disk file is invalid JSON, `Update` fails with a
  result, not an exception, and the file is byte-identical afterwards. Same for out-of-range values
  passed to `Update` (rejected before writing) and for sharing violations (result carries the error).
- A key that is invalid on disk is only rewritten if the caller changes it to a different value
  than the effective (default) one; setting a key to its current effective value writes nothing.

## Consequences

- Hand-written comments disappear the first time the UI changes a setting. Revisit if users object
  (option: a comment-preserving writer behind the same API).
- A concurrent external save between merge and replace is detected by the hash check; the remaining
  window (check to replace) is microseconds and cannot be closed without OS-level locking.

## Alternatives considered

- **Hand-rolled text patching to keep comments:** fragile with nested objects and trailing commas.
- **Write the whole object from the record:** drops unknown keys and user layout; violates SPEC 5.10 intent.

## References

- SPEC 5.10, 5.4; ADR 0031 (save strategy for documents); Beads folio-72m.1, folio-72m.2, folio-53h.8
- https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsondocumentoptions

# 0031. Save replace strategy (temp + replace vs in place): deferred to folio-72m.1

- **Status:** Proposed
- **Date:** 2026-12-09

## Context

Saving must be safe against crashes mid-write and must preserve the file
exactly (SPEC 5.3). Two broad approaches:

- **Write a temp file in the same folder, flush, then replace the target**
  (for example `File.Replace` or a rename). Atomic from a reader's view; but a
  replace can change file identity, and attributes, ACLs, alternate data
  streams, hard links and symlinks need care. Network shares may behave
  differently.
- **Write in place** (truncate and write). Keeps identity, links and ACLs, but
  a crash mid-write leaves a damaged file.

Either way the self-save suppressor must be armed with the expected hash
before the first byte is written (SPEC 5.4, ARCHITECTURE 4.3).

## Decision

Not decided in M0. folio-72m.1 decides by test on: local NTFS, a file with
custom attributes and ACL, a hard-linked file, a symlink target, a read-only
file, a file open in another process with sharing flags, and a network or WSL
path. The chosen strategy and its fallbacks are recorded in a new ADR that
supersedes this one.

## Consequences

- Until then, no code may write user files outside folio-72m.1's I/O service.

## Alternatives considered

Listed in Context; the choice is the task's job.

## References

- SPEC 5.3, 5.4, 9.9
- ARCHITECTURE 4.3, section 11 item 19
- Beads: folio-72m.1
- File.Replace: https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace

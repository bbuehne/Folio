# 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3, folio-75j

## Context

An agent often writes exactly what the user typed (or the user types what the agent wrote). Some new contents cannot
simply replace an editable buffer: lossy decodes are read-only, binary or very large files cannot be shown. A change of
only the line endings looks like "No differences" in the diff view.

## Decision

- `DiskComparison.Compare(buffer, disk)`: `Same` needs equal text (terminators included), encoding and BOM, and the same
  read-only state. `Same` takes the new disk state as the baseline (`DiskAdopted`): the tab is clean with the new hash,
  no notice, no edit to the page.
- Same lines but other terminators or encoding: a clean buffer with auto-reload on is reloaded; otherwise the
  `LineEndingsOnly` notice, whose detail names what differs (for example "CRLF on disk, LF in Folio").
- New content that would open read-only (lossy) is not reloaded automatically over an editable buffer; a
  `ChangedOnDisk` notice explains it. Binary or too large content gives an `Unreadable` notice.
- folio-75j: the tab's dirty check also compares the read-only state with the baseline, so a restored buffer converted
  from a lossy view (same text and encoding as the lossy file, but editable) stays dirty.

## Consequences

Tested in Core and in `RestoredTabTests` (the 75j test fails without the fix). Revisit if users want automatic reloads of
lossy content.
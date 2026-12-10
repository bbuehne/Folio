# 0220. Encoding commands: Reopen with Encoding and Save with Encoding

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.16.

## Context

SPEC 5.3 and 9.9: never alter a user file except on explicit save; keep encoding, BOM and EOLs exactly. Users still need
to fix a wrongly guessed encoding and to convert files. VS Code splits this into two actions, and so do we.

## Decision

`Change Encoding...` (`encoding.change`) asks which action, then which encoding. Both actions are also commands that accept an
encoding id argument (`encoding.saveWith`, `encoding.reopenWith`), so they can be scripted and tested without dialogs.

- **Reopen with Encoding** re-decodes the bytes on disk with a forced encoding (`DocumentLoadOptions.ForcedEncoding`). It is
  not an edit: the tab is clean afterwards and the baseline is the new decode. It asks first if the tab has unsaved changes
  (they are discarded). The open-time checks still run: a forced decode that looks binary is refused; bytes the encoding cannot
  decode give a read-only view (`InvalidEncodedData`); a non-round-tripping result is read-only (`NotRoundTrippable`). Not
  offered for a tab with no file.
- **Save with Encoding** keeps the text and changes only the encoding used by the next save. It is an explicit dirty change.
  Targets: UTF-8, UTF-8 with BOM, UTF-16 LE/BE and UTF-32 LE/BE (all with BOM), Windows-1252. If the text cannot be represented
  the command refuses with an error naming the characters (code point, line, column, counts), never replacing them. A BOM toggle
  is "UTF-8" vs "UTF-8 with BOM"; no separate command because SPEC only asks to preserve the BOM.
- A read-only document whose decode was lossy can be converted after a confirmation that unreadable bytes become U+FFFD; the
  tab then has an unknown baseline, so it is dirty and savable.
- Hot-exit buffers (.fhx) already store encoding, BOM, newline style and the exact text, so the format is not changed; a test
  covers the round trip. A restored tab whose document differs from disk only in encoding or EOL is dirty.

## Consequences

Re-decoding discards unsaved edits (confirmed first). Windows-1252 is the only legacy code page. Revisit if users ask for more
code pages (would need a pinned dependency and a license check).

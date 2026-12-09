# 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.3 forbids silent normalization: original encoding, BOM, CRLF/LF (even
mixed) and trailing-newline state must survive a save. Monaco reports edits as
1-based line/column ranges in UTF-16 code units, the same unit as .NET `char`
(to be confirmed by contract tests). Monaco's text buffer is believed to
normalize mixed line endings when a model is created; this is **not verified**.

## Decision

- `doc.changed` and `doc.applyEdits` carry `{startLine, startColumn, endLine,
  endColumn}` ranges plus replacement text, never character offsets.
- Core stores the text as lines that each keep their own terminator (`CRLF`,
  `LF`, `CR`, or none on the last line). Any line break inside inserted text
  becomes "new line with the document's dominant EOL".
- Before every save (and after scripted edits in tests) Core sends `doc.flush`;
  the page returns its `version` and the SHA-256 of its text with LF line
  endings. Core computes the same over its buffer. A mismatch aborts the save
  and triggers a resync (ARCHITECTURE 4.3).

## Consequences

- Core never depends on how Monaco stores line breaks; mixed-EOL files keep
  their bytes except where the user typed.
- Contract tests must cover astral-plane characters (surrogate pairs), CRLF and
  CR-only files (folio-7aq.1, folio-7aq.3).
- The resync path should never run; tests make it visible if it does.

## Alternatives considered

- **Offsets:** depend on Monaco's internal EOL representation, which may differ
  from the file's.
- **Full-text sync on every change:** simple but O(n) per keystroke for large files.

## References

- SPEC 5.3
- ARCHITECTURE 4.2, 4.3, section 11 item 2; ADR 0014
- Beads: folio-72m.1, folio-7aq.1, folio-7aq.3
- Monaco ESM integration (API surface used): https://github.com/microsoft/monaco-editor/blob/main/docs/integrate-esm.md

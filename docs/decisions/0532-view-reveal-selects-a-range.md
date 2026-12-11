# 0532. view.reveal selects a range: optional endLine and endColumn

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.11

## Context

Opening a Find in Files match put the caret at the match start and centred the line, but did not select the match
(ADR 0506): the host-to-page `view.reveal { docId, line, column? }` (M1) has no end position. `SearchMatch` already carries the
exclusive end (`EndLine`, `EndColumn`, 1-based line, UTF-16 column, ADR 0502) and `FindInFilesMatchViewModel` exposes it.

## Decision

- `view.reveal` gets two optional fields, `endLine` and `endColumn` (M5). With `endLine` the page selects the range from
  `line`/`column` to `endLine`/`endColumn` (exclusive end, the Monaco convention) and centres it (`setSelection` with a plain
  range, then `revealRangeInCenter`, Monaco 0.58.0 `ICodeEditor`). The caret ends at the range's end, as after a Ctrl+F match.
  Without `endLine` the behaviour is unchanged (caret only, `revealPositionInCenter`); an `endColumn` alone is ignored, and an
  absent `endColumn` means the end of `endLine`.
- Both ends are clamped by the page (`validatePosition`): a file changed since the search may be shorter. An end before the
  start leaves an empty selection at the start.
- Host: `DocumentTabViewModel.RequestReveal(line, column, endLine, endColumn)` stores the end with the position (validated: the
  end is not before the start); `BridgeSession` sends it with the pending reveal and clears it. `RequestReveal(line, column)` and
  `PendingRevealLine` (the `--line` path) send no end. `FindInFilesViewModel.OpenMatchAsync` uses the range form.
- Same message, not a new one: the change is additive. An older page ignores unknown fields (ARCHITECTURE 6.2) and only
  moves the caret; an older host never sends the fields.

## Consequences

- The status bar shows the caret at the match end ("Ln 4, Col 13" for `needle` at column 7), not the start as before.
- The FlaUI test proves the selection end to end through Find in Files' own seed: with the match selected, opening the
  panel again puts the selected text back in the query (ADR 0504).
- `view.reveal`'s row in the catalogue still says M1; the new fields are marked M5 in `protocol.ts` and ARCHITECTURE 6.6.

## Alternatives considered

- **A new `view.select` message:** the same intent twice, and every host path would have to pick one.
- **`editor.action` with positions:** rejected in ADR 0506 already (a protocol change in disguise).

## References

- SPEC 5.7; ADR 0502, 0504, 0506; ARCHITECTURE 6.6; Beads folio-y2u.11.
- Monaco 0.58.0 `editor.api.d.ts`: `ICodeEditor.setSelection(IRange)`, `revealRangeInCenter(IRange, ScrollType?)`.

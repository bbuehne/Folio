# 0120. The Monaco model is a view of Core's lines: mixed EOL, versions and non-edit events

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Core keeps every line's own terminator (CRLF, LF, lone CR) and gives inserted line breaks the
dominant EOL (ADR 0015, 0034). A Monaco model has exactly one EOL. ARCHITECTURE 4.2 said Monaco
"is believed to normalize mixed line endings"; folio-7aq.3 had to verify that and make sure the
editor never changes bytes the user did not edit (SPEC 5.3).

Verified against monaco-editor 0.58.0 in the built page (tests/e2e/monaco.spec.ts):

- CRLF, LF and a lone CR all end a line; `a\rb\r\nc\nd\r` shows 5 lines and `getValue()` returns
  it with the model's single EOL. A CR directly followed by LF is one CRLF break, as in Core.
- `model.setEOL()` (textModel.js) emits one content event with `isEolChange: true` whose single
  change replaces the whole document with its own text. `setValue()` emits the same shape with
  `isFlush: true`. Forwarded as `doc.changed`, either would make Core rewrite every terminator.
- Typed text arrives as one content event per character; undo of a typing run is one event and
  restores the alternative version id of the state before it.

## Decision

- The page shows Core's text as a Monaco model: same line structure, terminators not represented.
  The model EOL (`doc.open.newLineEol`) only decides what Monaco writes for typed breaks; Core
  turns any break in `doc.changed` text into its own dominant EOL. Untouched lines keep their
  terminators in Core because the page only ever sends line/column ranges plus inserted text.
- The host maps a CR-dominant document to `newLineEol: 'lf'` (the protocol has no CR); Core still
  inserts CR. Proven by the golden case "CR-dominant file".
- The page sets the model EOL once, before it subscribes, and never changes it afterwards. The
  user cannot change line endings from the editor in M1. If an `isEolChange` or `isFlush` event
  happens anyway it is **not forwarded**; the page sends `error.report`, and the next `doc.flush`
  hash check finds any real difference (ARCHITECTURE 4.3 resync). A later EOL command
  (folio-7aq.16) changes Core's terminators and the LF view stays identical, so the page needs no
  edit; if Monaco must type a different EOL, add an optional `newLineEol` to `doc.setOptions`.
- `version` is the page's own counter: `doc.open.version`, plus one per forwarded content event.
  `altVersionId` is Monaco's alternative id mapped to the page version of the state it denotes,
  so typing then undoing back reports `altVersionId == doc.open.version` (dirty marker clears if
  that version was saved).
- `doc.getText` returns `getValue()`: Core's line structure, the model's single EOL. It is for the
  resync path only and must never replace Core's terminators where lines can be mapped.
- `doc.flush` hashes `getValue(EndOfLinePreference.LF)`, which equals
  `TextDocument.ComputeLfNormalizedSha256()` because both walk the same lines.

Proof: `tests/bridge-contract/text/editor-roundtrip.json`. Playwright types each case into the real
editor and asserts the exact `doc.changed` events and the flush hash; xUnit
(`BridgeContractTests.Editor_round_trip_golden_...`) applies those events to `TextDocument` and
asserts the expected bytes and the same hash; Vitest applies them to a per-line reference model.
Cases: typing, Enter and Delete/Backspace across CRLF, LF and lone CR; a CR-dominant file; a CR
that ends up directly before a LF (stays two lines on both sides); astral characters; multi-cursor;
undo.

## Consequences

- No silent normalization: opening, viewing and editing a mixed-EOL file changes only what the
  user typed. A line the user creates gets the dominant EOL, as ADR 0034 decided.
- Saving a document where an edit left a lone CR directly before a LF writes `\r\n`, which reads
  back as one break. That is what the buffer holds, not a conversion; it is visible in the hash.
- folio-72m.22 (WPF integration) must apply `doc.changed` with `BridgeTextEdits` as one
  `ApplyEdits` batch per event and treat `error.report` from the page as a bug report.

## Alternatives considered

- **Send `setEOL` changes as edits:** rewrites every terminator; data loss.
- **Keep a per-line terminator table in the page:** duplicates Core's model and its bugs.
- **Use Monaco's version id:** EOL switches and flushes move it without a forwarded event.

## References

- SPEC 5.3; ARCHITECTURE 4.2, 4.3; ADR 0014, 0015, 0034, 0049
- Beads folio-7aq.3, folio-7aq.16, folio-72m.22
- monaco-editor 0.58.0 `esm/vs/editor/common/model/textModel.js` (`setEOL`, `_setValueFromTextBuffer`),
  `monaco.d.ts` (`IModelContentChangedEvent`, `EndOfLinePreference`, `EndOfLineSequence`):
  https://microsoft.github.io/monaco-editor/typedoc/interfaces/editor.IModelContentChangedEvent.html

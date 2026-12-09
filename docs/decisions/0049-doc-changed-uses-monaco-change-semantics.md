# 0049. doc.changed carries Monaco's change list: old ranges, one batch

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ARCHITECTURE 6.6 says `doc.changed` changes are "applied in array order". Core's
`TextDocument.ApplyEdits` (folio-72m.1) takes a batch: 1-based lines, columns in UTF-16 code
units, end exclusive, every range referring to the snapshot before the batch, no overlaps. The
two readings agree only if the page sends ranges in a specific order.

Monaco 0.58.0 `monaco.d.ts`, read from the npm package on 2026-12-09:
`IModelContentChange.range` is "The old range that got replaced", and
`IModelContentChangedEvent.changes` says "The changes are ordered from the end of the document
to the beginning, so they should be safe to apply in sequence."

## Decision

- The page sends `IModelContentChangedEvent.changes` unchanged in content and order
  (`fromMonacoChanges`: `startLineNumber` to `startLine` and so on). One Monaco event becomes
  one `doc.changed` with `baseVersion` and `version`.
- The host applies `changes` as one `TextDocument.ApplyEdits` batch (`BridgeTextEdits`). Since
  every range refers to the model before the event and the list runs from end to start, the
  batch result equals applying them in array order. So 6.6 and Core agree.
- Golden file `tests/bridge-contract/text/doc-changed-apply.json` pins this. xUnit applies it
  as a batch and one by one with `TextDocument`. Vitest maps the Monaco shape and applies it
  both ways with a reference implementation. It covers astral characters, CRLF, lone CR and
  multi-cursor edits on one line.

## Consequences

- No reordering or offset arithmetic on the page; the mapping is field renaming.
- folio-7aq.3 must handle Monaco events that are not plain edits. `isFlush` (whole model
  replaced) and `isEolChange` (model EOL switched) are not covered by this mapping or its
  tests. folio-7aq.3 decides how to report them, for example by a resync through `doc.getText`.

## Alternatives considered

- **Sort ranges on the page into a canonical order:** unnecessary given Monaco's order, and it
  would hide a Monaco behavior change instead of failing the golden test.
- **Send offsets instead of line/column:** ADR 0015 fixed line/column.

## References

- ARCHITECTURE 6.6; ADR 0015; folio-72m.1 (`TextDocument.ApplyEdits`); Beads folio-7aq.1, folio-7aq.3.
- monaco-editor 0.58.0 `esm/vs/editor/editor.api.d.ts` (`IModelContentChange`,
  `IModelContentChangedEvent`): https://microsoft.github.io/monaco-editor/typedoc/interfaces/editor.IModelContentChangedEvent.html

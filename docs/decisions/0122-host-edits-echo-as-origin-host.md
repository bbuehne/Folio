# 0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host"

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`doc.applyEdits` (reload, revert, accept hunk) is applied in the Monaco model first (ADR 0014).
Monaco then fires a content event like for any edit. ARCHITECTURE 4.4 already draws a
`doc.changed` after the page applies hunks; the protocol has `ChangeOrigin 'host'`. Two questions
were open: does the page echo, and what does Core do with the echo? Monaco also clamps invalid
ranges silently, which would hide a host bug and desynchronize the two models.

## Decision

- The page applies `doc.applyEdits` only at `baseVersion` (else `conflict` with
  `details.currentVersion`), as one undoable `pushEditOperations` batch between undo stops.
- It rejects with `bad_request`, without touching the model: positions outside the document,
  start after end, overlapping ranges, and two inserts at the same point (ambiguous order).
- The resulting content event is sent as exactly one `doc.changed` with `origin: 'host'`, before
  the `doc.applyEdits` reply. The reply's `version` is that event's version (unchanged for an
  empty batch).
- **Core must not apply the text of an `origin: 'host'` event.** It already holds the exact edits
  it sent, terminators included; Monaco's text has the model's single EOL. Core applies its own
  edits and takes `version`/`altVersionId` from the event.
- Host edits are undoable in the editor; that undo is an ordinary `origin: 'undo'` event Core
  applies.
- `highlight` marks the new text for 1.5 s (`.folio-host-change`); `keepScroll` restores the
  selections and scroll position.

## Consequences

- One ordered version stream: every version Core sees came through `doc.changed`.
- folio-72m.22 / M3 reload: Core keeps the pending host batch until its echo arrives.

## Alternatives considered

- **No echo:** the page's version moves without Core seeing it, or Core must guess the new version.
- **Echo and let Core apply the echo text:** a reload that inserts LF lines into a CRLF-dominant
  file would write CRLF, so the buffer would not equal the disk after "reload".

## References

- ARCHITECTURE 4.1, 4.4, 6.6; ADR 0014, 0049, 0120
- Beads folio-7aq.3, folio-72m.22
- `ITextModel.pushEditOperations`, `ICursorStateComputer`: monaco-editor 0.58.0 `monaco.d.ts`

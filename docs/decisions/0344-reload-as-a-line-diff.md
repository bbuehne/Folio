# 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits

- **Status:** Accepted
- **Date:** 2026-12-10
- **Task:** folio-e33.3

## Context

A reload must keep the editor's scroll, folding and undo history meaningful and lets the page highlight only what
changed (ADR 0352). Replacing the whole model loses all of that; one common-prefix/suffix edit (`LfText.Diff`) turns a
change at the top and the bottom into one edit over the whole file.

## Decision

- `Folio.Core.Text.LineDiff.ComputeEdits(from, to)`: Myers diff over the lines (content without terminators) of the
  buffer and the disk document, after trimming the common prefix and suffix. Each hunk becomes one Monaco edit against
  the buffer's LF view (the page's model): a replacement of whole lines, an insertion before a line (or after the last
  one), or a deletion of whole lines. Edits are ordered from the end of the document so they never overlap.
- Above 4096 inserted plus deleted lines (`DefaultMaxEditDistance`) the search stops and the changed middle becomes one
  hunk: still correct, just coarser. Diffs of more than 256 K characters run on the thread pool.
- Same lines (only terminators or encoding differ) give no edits: the page's LF view is already right and Core takes the
  new document directly.
- Core never builds the reloaded text from the edits: it takes the decoded disk document itself (exact bytes, encoding,
  BOM and per-line terminators) once the page has applied the edits (ADR 0347).

## Consequences

`LineDiffTests` apply the edits to the LF view the way Monaco does and compare with the disk text, including 500 random
cases mixing LF and CRLF and missing final newlines.
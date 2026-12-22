# 0864. The time limit of a diagram, chart or other async block counts its own work

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22
- **Task:** folio-927.8
- **Builds on:** [ADR 0260](0260-async-block-seam-and-scoped-sanitization.md), [ADR 0290](0290-mermaid-runs-on-the-page-lazily-one-at-a-time.md),
  [ADR 0300](0300-charts-rendered-to-svg-in-a-worker-json-specs-only.md)

## Context

A block that did not finish within 10 s became an error box. Mermaid diagrams and charts are drawn one at a time, and the 10 s
started when the block was put on the page, so in a document with many of them the later ones failed only because they waited.
Blocks of a document that was closed or changed also stayed in the queue and delayed the new ones.

## Decision

**Two limits per block** (`AsyncBlockHost`):

| Limit | Value | Counts |
|---|---|---|
| Work (`timeoutMs`) | 10 s, as before | from the moment the block's own work starts |
| Wait (`waitMs`) | 5 min | from the mount until the block's turn |

`mount` gets a clock (`BlockClock`, `blockTurn.ts`). A renderer with a queue calls `queued()` and later `started()`. A renderer
that calls neither (math fonts, code, maps) works from the mount, as before. The two limits have different messages.

**Leaving the queue.** Each block has its own abort signal. It is aborted when the block reached a limit, when it is no longer in
the document at the next run, and when the content is cleared. A waiting diagram or chart that no block wants any more is taken
out of the queue. One that several blocks share (`SharedTurn`) stays while one of them wants it.

**A block that hangs:**

- *Chart:* the worker is ended after 6 s of computing, as before, or when the block reached its limit while the chart waited for
  data. The next chart gets a new worker.
- *Mermaid:* it runs on the page. After 10 s the diagram gives up its place. Mermaid itself also draws one diagram after the other
  and cannot be told to stop, so the next ones are drawn only when the late one ends. When two overdue diagrams have still not
  ended, the ones behind them are refused at once with a message that says why; this is not cached, and drawing goes on when one
  of them ends. Synchronous work inside Mermaid that never ends would still stop the page; nothing on the page can interrupt it.

**What bounds those who wait for all blocks:**

| Who | Bound |
|---|---|
| Render-complete signal and `render.completed` of the preview | every block ends within `waitMs + timeoutMs`: 5 min 10 s |
| Export to HTML and PDF, print | blocks not started 100 s after the export was asked for become error boxes, so the last one ends by 110 s; the host waits 120 s |
| Copy as Rich Text pictures | one block at a time, 10 s of work; the page's own 15 s and the host's 10 s are unchanged |
| Folio.Snap | its own 60 s, unchanged |

**The signal now means all blocks.** A run waits for the pending blocks of earlier runs too. Before, a small edit reported the page
complete while diagrams of the earlier render were still being drawn.

## Consequences

- A document with many slow diagrams is complete later than before, with diagrams where it had error boxes.
- Task checkboxes do not wait: they work as soon as the text is shown, also while diagrams are still being drawn (folio-6e8).
- In an export whose Markdown render took nearly its whole limit, waiting blocks still get at least 5 s.
- A theme change while a diagram waits or is being drawn still leaves that diagram in the old colours until it is drawn again
  (as before; the wait can now be longer).

## Platforms

- **Logic:** web layer only (`src/render/`, `src/export/`).
- **Platform services:** none.
- **macOS:** same.
- **iOS companion:** same code.
- **Data and protocol:** no bridge change; nothing stored.
- **Web layer:** standard timers and `AbortSignal`.
- **Linux (later):** same.

## Alternatives considered

- **A longer single limit:** a hanging block would then hold everyone up for that long.
- **A limit that grows with the number of blocks:** the host does not know which blocks share a queue.
- **Calling Mermaid's internal render function, which has no queue:** it is marked as internal and deprecated.
- **No wait limit:** then nothing would bound the render-complete signal.

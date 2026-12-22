# 0862. A Markdown render has a time limit, and a document that hit it is tried again with care

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22
- **Task:** folio-927.6
- **Builds on:** [ADR 0213](0213-markdown-parse-in-a-worker.md), [ADR 0214](0214-live-preview-worker-coalescing-and-block-patching.md),
  [ADR 0215](0215-render-completed-render-state-and-preview-threshold.md)

## Context

The preview has one render in flight and folds every later edit into the next one (ADR 0214). It waited for the worker's answer
without a limit, so a render that never ended also held back every later version of the document, and everything that waits for
the render-complete signal. Only ending the worker stops a synchronous computation.

How long normal documents need (Node, development machine, 1 MiB of text): prose 2.6 s, code 2.3 s, a table 5.5 s, 70,000
formulas 10 s, one list nested eight deep 16 s. Lists grow faster than the text: 2 MiB of such a list took 57 s. In the page, 4.8 MiB
of ordinary Markdown takes 8 to 9 s ([PERFORMANCE.md](../PERFORMANCE.md)). A CI runner or a busy machine is several times slower.

## Decision

**The limit** (`renderLimit.ts`) is **30 s plus 60 s for each MiB** of text. It is meant for work that would not end, not for slow
work: about 9 times what the formula document needs, 100 times what a 64 KiB document needs. It grows with the text because
the preview's size limit is a setting. It is counted in five timers, so waking from sleep does not use it up. The export to
HTML, PDF and print has at most **90 s**, because the host waits 120 s for the page.

**The backend** (`workerBackend.ts`) sends one request at a time. At the limit it ends the worker, fails the request with
`RenderTimeoutError`, and starts a new worker for the next request. Messages of an ended worker are ignored. When another
document opens, or the document closes, a render still running for the old one gets 2 s more and is then ended.

**The preview** shows a notice in plain words and completes, with one block error. The text in the editor is not touched.

**When it tries again** (`Stalled` in `preview.ts`). The same text is not tried again. After a change:

- it waits until the text was left alone for 2 s, at most 10 s after the first change;
- from the second stopped render in a row it also pauses for as long as the render took, then twice, four times and so on, at
  most 10 minutes. A document that an agent rewrites all the time and that never renders therefore uses under a tenth of a core (with the 30 s limit)
  after the first few tries;
- switching to Raw and back tries at once;
- one render that ends, another document, or closing the document forgets all this.

**Everyone who waits gets an end:**

| Who | What happens |
|---|---|
| Render-complete signal, `render.completed`, Folio.Snap | complete with the notice, `blockErrors` 1 |
| The same, for a change made during a long pause (over 10 s) | complete at once; the notice says that the preview is paused |
| The same, for a change that is tried within 10 s | stays pending until that render ends |
| `render.report` (agents) | state `notice`, one problem of kind `render` |
| Export to HTML and PDF, print | refused with the reason; the next export runs |
| Copy as Rich Text pictures | the formula or diagram keeps its source text; each copy is a document of its own, so nothing of an earlier copy can stand in for it |
| Explorer preview pane | the same notice; the next file starts afresh |
| A version from local history | the same notice; it has its own worker |
| Outline, scroll sync, change marks, find | nothing to scroll or mark while the notice shows |

## Consequences

- One very large list document (several MiB of nested list) can need minutes and could reach the limit on a slow machine. It
  then says so, where before it kept the page waiting.
- For up to the limit (30 s for a small document) the preview still shows the old content before the notice appears.
- The CSV/TSV table worker has no such limit: its work grows in step with the text (ADR 0863).
- Tests use a stub worker and fake timers. That a browser really ends a busy worker is checked in Playwright (`preview.spec.ts`).

## Platforms

- **Logic:** web layer only (`src/render/`).
- **Platform services:** none.
- **macOS:** same; WKWebView has `Worker.terminate`.
- **iOS companion:** same code if it shows the preview. The system may suspend the page: that is why the limit is counted in steps.
- **Data and protocol:** no bridge change; nothing stored.
- **Web layer:** standard workers and timers.
- **Linux (later):** same.

## Alternatives considered

- **A short limit (a few seconds):** would hide slow but good documents on busy machines.
- **Checking the time inside the parser:** the time is spent inside libraries that offer no such check.
- **Never trying again until the document is reopened:** the preview would stay off after the mistake was mended.
- **Trying on every change:** a core in constant use while an agent writes.

## References

- SPEC 5.2, 5.10; ARCHITECTURE 7, 10.1.
- `Worker.terminate()`: https://developer.mozilla.org/en-US/docs/Web/API/Worker/terminate

# 0215. `render.completed`, the page render state with a preview, and the preview size threshold

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.14

## Context

ARCHITECTURE 10.1 defines the render-complete signal (`data-folio-render-state` and
`data-folio-render-seq` on `<html>`) that Folio.Snap, Playwright and the host wait on. Until now only
the editor contributed (`view.ready` per `doc.open` seq, ADR 0124). With a live preview, "complete"
must also mean the preview shows the newest text, and the host must know it without polling the DOM.
SPEC 5.10 asks for preview off with a notice above `largeFile.previewThresholdBytes`.

## Decision

**Event.** Bridge v1 gains `render.completed` (page to host, event, M2), defined in `protocol.ts`
and generated with BridgeGen (`pnpm run gen:bridge`), with a contract golden:
`{ docId, seq, version, durationMs, blockErrors }`. `seq` is the `doc.open` number (the same seq as
`view.ready`); `version` is the document version the preview shows; `durationMs` runs from the first
unrendered edit (or the open) to the patch; `blockErrors` is 1 when the render failed and the pane
shows an error notice (blocks with their own renderers will count individually later). It is sent
only while the preview is shown (Rendered or Split) and only when the preview reached the newest
(seq, version); intermediate results of a burst are not reported. It is sent again when the pane is
shown and already current, so a mode switch always gets an answer. A notice (non-Markdown file,
above the threshold) also completes. Additive change: v1 stays v1.

**Page render state.** `PageRenderTracker` (`renderState.ts`) combines the editor state (seq from
`doc.open`) and the preview's pending flag. The page is `complete` only when the editor finished the
seq and the preview is not pending; an edit in Split makes it `pending` with the same seq until the
preview caught up. In Raw the preview is never pending.

**Host.** `BridgeSession.IsRenderComplete` additionally needs the preview to be current when the
tab is not Raw: the last `render.completed` must carry the newest seq (`_opensSinceHello`) and Core's
version. A view-mode change re-evaluates the wait. A report for another docId is ignored; a report
with `blockErrors > 0` is logged.

**Threshold.** `EditorSettings` (the page's settings in `bridge.hello` and `settings.changed`)
gains an optional `previewThresholdBytes`, mapped from Core's `largeFile.previewThresholdBytes`
(default 5 MiB, minimum 64 KiB). The page compares the UTF-8 byte count of the editor text (not the
file's encoded size: a UTF-16 file is judged by its UTF-8 size) and above it shows "Live preview is
off" with the setting name; the editor works as usual. Until the host sends a value the page uses
Core's default. This is the minimal wiring: the status bar indication and a "render anyway" action
belong to the large-file task.

## Consequences

- Folio.Snap and tests that wait on render-complete in Rendered or Split mode now wait for the
  preview too, which is what a screenshot of the preview needs.
- An older host ignores the unknown event; an older page never sends it, so a host with this change
  would wait in Rendered mode for a page without a preview. Page and host ship together in Folio.exe.

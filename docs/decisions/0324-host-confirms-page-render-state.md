# 0324. The host confirms the page's render state before a capture

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.18

## Context

`automationWaitRendered` completed from bridge events (`view.ready`, `render.completed`). A theme change sends no
such event: the page redraws themed blocks (Mermaid, Vega, ADR 0293) and is `pending` meanwhile, but
`BridgeSession.IsRenderComplete` stays true. Folio.Snap sets the theme and then waits, so the dark shot of a Mermaid
document could be taken before the diagram was redrawn.

## Decision

`TabEditor.WaitForRenderCompleteAsync` first awaits the session as before, then reads
`document.documentElement.dataset.folioRenderState` with `ExecuteScriptAsync` until two consecutive reads say
`complete` (25 ms between reads, bounded by the caller's token; no page means nothing to wait for). Two reads,
because a `theme.changed` message may still be on its way to the page when the first read runs. No bridge message or
schema change.

## Consequences

The poll is a bounded condition poll, not a fixed sleep. **Unverified end to end:** the Playwright theme-switch tests
prove the page side (pending until the themed redraw is done); no Folio.Snap run of a Mermaid document through a
theme switch was compared before and after this change.

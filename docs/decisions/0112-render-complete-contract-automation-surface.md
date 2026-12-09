# 0112. Render-complete for automation: shell idle now, IAutomationSurface for web views

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 8.2 and ARCHITECTURE 10.1: Snap waits on render-complete signals
(`data-folio-render-state="complete"`, `view.ready` / `render.completed` for
the current `seq`), never fixed sleeps. When folio-72m.12 was built, no
WebView2 was hosted yet (WebView2 hosting and Monaco are parallel tasks), so
there was nothing on the web side to wait for.

## Decision

- The shell wait (`RenderWait.ShellRenderedAsync`): the window is loaded, the
  dispatcher has reached `ContextIdle`, then 2 `CompositionTarget.Rendering`
  ticks. All event driven.
- The plug-in contract is `IAutomationSurface` in `Folio.App.Wpf/Automation`:
  `Element`, `WaitForRenderCompleteAsync(ct)`, `CaptureAsync(ct)`. A web view
  host registers with `AutomationSurfaces.Register(window, surface)` and
  disposes the registration when it goes away. Only visible surfaces count.
- `automationWaitRendered` = shell wait, then every visible surface's
  `WaitForRenderCompleteAsync`, then the shell wait again; the reply carries
  `surfaceCount`. The surface's implementation must complete only when the
  page reports render-complete for its current `seq` (and fail on a render
  error), not on navigation completed.
- **Until a surface registers, "rendered" means: the WPF window has rendered
  and no WebView2 is hosted** (`surfaceCount: 0`). The m1 screenshots taken
  now show the "editor is not hosted yet" placeholder for that reason.

## Consequences

- The WebView2 hosting task (and later the preview task) must implement
  `IAutomationSurface` for each hosted web view and register it; Snap and the
  protocol do not change.
- A surface that never completes makes the wait time out (`timeout`), which
  Snap reports with the shot and step name.

## Alternatives considered

- **Poll the DOM attribute from the shell with ExecuteScriptAsync:** possible
  inside the surface implementation; the contract does not forbid it, but the
  bridge `render.completed` message is the preferred signal.
- **A fixed delay after load:** forbidden (SPEC 8.2).

## References

- SPEC 8.2; ARCHITECTURE 10.1; ADR 0028, 0110, 0111
- `src/Folio.App.Wpf/Automation/AutomationSurfaces.cs`, `RenderWait.cs`
- Beads: folio-72m.12, folio-7aq.18

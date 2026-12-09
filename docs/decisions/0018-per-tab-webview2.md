# 0018. One WebView2 per tab, created lazily, with a spare and suspension

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Each tab needs an editor page (Monaco, preview, diff). Either every tab gets its
own WebView2, or one pooled WebView2 per window swaps documents in and out.
Facts (Microsoft Learn, checked 2026-12-09):

- WebViews created from environments with the same user data folder share one
  browser process; renderer processes may be shared.
- `TrySuspendAsync` requires `IsVisible == false`, pauses script timers and
  animations, lets the OS reuse renderer memory, is best effort (may return
  `false`), and the WebView resumes automatically when visible. Some APIs (for
  example `Navigate`) auto-resume it.

## Decision

- One WebView2 per tab, all from the app environment (ADR 0020).
- Create a tab's WebView on **first activation**, not at session restore.
- Keep **one pre-warmed spare** WebView with `editor.html` loaded to hide
  creation latency.
- **Suspend hidden tabs** after a delay with `TrySuspendAsync`.
- folio-7aq.2 measures memory with 20 open tabs. If it is unacceptable, add
  hibernation in M8 (dispose long-hidden WebViews, rebuild from Core, losing
  undo history).

## Consequences

- Monaco undo history, selections and scroll survive tab switches for free;
  each page maps exactly one document folder and has one remote-content policy.
- A page crash affects one tab's page (the renderer may still be shared).
- Higher memory than a pool.
- Not verified: what happens to host-to-page messages (`doc.applyEdits` from a
  background auto-reload) while a page is suspended, given that timers pause.
  folio-7aq.2 tests this; if messages stall, background tabs let Core apply
  edits and resync on activation, or resume the page first.

## Alternatives considered

- **One pooled WebView2 per window:** lowest memory, but every switch must save
  and restore view state, undo needs all models in one page, folder mappings
  change per document (needing reloads), and one crash takes down all tabs.

## References

- SPEC 5.1, 5.2, 5.10 (large files, performance)
- ARCHITECTURE 5.1, 5.4, section 11 item 5; ADR 0014, 0019, 0020
- Beads: folio-7aq.2; M8 epic folio-8gx
- Process model: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-model
- TrySuspendAsync: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.trysuspendasync

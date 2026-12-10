# 0091. Messages to a suspended page: resume first, suspend again after a quiet period

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0018 suspends hidden tabs with `TrySuspendAsync` and left open what happens to host-to-page
messages (for example `doc.applyEdits` from a background auto-reload) while a page is suspended.
Microsoft Learn: suspension pauses script timers and the renderer, needs `IsVisible == false`, is
best effort, and "all WebView APIs can still be accessed"; some auto-resume.

Measured with the real control (`SuspensionTests.Raw_post_to_a_suspended_page_is_never_lost`,
runtime 158.0.4370.61): a message posted with `PostWebMessageAsJson` to a suspended page is **not
handled** while it stays suspended (no reply within 3 s, `IsSuspended` still true) and is **not
lost**: it is handled right after `Resume()`. `PostWebMessageAsJson` does not auto-resume.

The endpoint's request timers keep running while the page sleeps (`doc.applyEdits` 10 s,
`doc.flush` 5 s), so a held request would time out although it would be answered later.

## Decision

- `WebViewBridgeTransport` checks `IsSuspended` before every post and calls `Resume()` first.
- `EditorWebView.TrySuspendAsync()` records that the tab wants to sleep; after a message woke it,
  a timer (`ResuspendDelay`, default 5 s) suspends it again if it is still hidden.
  `EditorWebView.Resume()` (tab shown) cancels that.
- The shell decides when to call `TrySuspendAsync` (hidden for a while); not built here.

## Consequences

- Host-to-page messages are never delayed by suspension, so Core and the page never diverge and no
  timeout fires because of sleep (`Bridge_request_to_a_suspended_page_...`: answered in about 5 ms,
  suspended again about 0.4 s later with a 300 ms delay).
- An agent streaming edits into a background tab keeps it awake; it sleeps again 5 s after the last one.
- Memory, measured with 20 tabs of the current pre-Monaco page (`MemoryTests`): all visible
  782 MiB private in total (browser 63, GPU 258, 20 renderers 437, utility 22); after hiding and
  suspending 19 tabs immediately: 783 MiB. Suspension did not reduce private bytes within the
  measurement window; it stops CPU and lets Windows reuse renderer memory under pressure. If M8
  finds memory unacceptable with Monaco loaded, hibernation (ADR 0018) is the lever, not suspension.

**Amendment 2026-12-10:** the claim that WebView2 holds a message posted to a suspended page until it resumes is not
reliable: on CI (run 48613034583) one was handled while the page was still suspended. It is never lost either way, and
Folio never relies on either behaviour because the transport resumes first. `Raw_post_to_a_suspended_page_...` now
asserts only that the reply arrives, and logs which behaviour it saw.

## Alternatives considered

- **Queue on the host and flush on resume:** the page would stay stale while hidden and request
  timeouts would fire; it also needs a second ordering queue beside the endpoint's.
- **Let Core apply edits and resync on activation (ADR 0018 fallback):** more protocol work for the
  same result; kept as the M8 option if keeping pages awake costs too much.

## References

- ADR 0018 (open question answered here), 0045 (timeouts); ARCHITECTURE 5.4.
- Beads folio-7aq.2; M8 folio-8gx.
- TrySuspendAsync: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.trysuspendasync

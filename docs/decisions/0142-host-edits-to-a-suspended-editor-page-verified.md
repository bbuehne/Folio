# 0142. Host edits to a suspended editor page: verified with Monaco

- **Status:** Accepted
- **Date:** 2026-12-10
- **Task:** folio-72m.28

## Context

ADR 0091 decided how messages reach a suspended page:

- the transport resumes the page before every post;
- the page is suspended again after a quiet period.

ADR 0091 measured this with the pre-Monaco page.

ADR 0130 listed one point as not verified: what a *suspended Monaco page* does with a `doc.applyEdits`, for example when an agent rewrites a file whose tab is in the background.

## Decision

No change in behaviour. The answer is now covered by an in-process test against the real WebView2 and the real editor page:

`TabEditorTests.Host_edits_sent_to_a_suspended_page_are_applied_and_a_burst_reloads_from_Core_without_losing_edits`.

**One host edit while suspended.**

- The page applies the `doc.applyEdits` and echoes it.
- The session's version goes up by exactly one, so it was not reloaded.
- Page text equals Core.
- No "Reloading the editor" warning is logged.
- The page is suspended again after `ResuspendDelay` while still hidden.

**A burst of 20 host edits while suspended.**

- A change that overlaps an unanswered `doc.applyEdits` makes the session reopen the page from Core (ADR 0122, 0131). That is by design. The test accepts either path (applied edits or a reopen) and does not check which one ran.
- The page ends equal to Core.
- All 20 edits are in Core, in order.
- The tab stays dirty.
- Showing the tab afterwards resumes the same editor (not a new one), renders, and shows the text.

**What the test does not use.** It does not use render-complete while the page is hidden: `view.ready` waits for `requestAnimationFrame`, which does not run in a hidden page (ADR 0124). It waits on the session version and `doc.getText` instead.

## Consequences

- The ADR 0130 caveat about suspended pages is closed for host edits.
- **Still not covered:** a page suspended by the OS under memory pressure rather than by `TrySuspendAsync`. It is not reproducible in a test.

## References

- ADR 0091, 0122, 0124, 0130, 0131.

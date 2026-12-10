# 0513. Reopening the page from Core reads and folds the page's text first

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-ea2
- **Amends:** ADR 0510, ADR 0512 (the known gap), ADR 0131 (the reopen)

## Context

After folio-4mr no race path reopens the page, but faults still do: a `doc.applyEdits` answered with `bad_request` or
failing, a host echo or a user `doc.changed` whose base version is not Core's, an edit Core cannot apply, a page error that
left the page out of step. `ReopenFromCoreAsync` then sent `doc.open` with Core's text and dropped every `doc.changed` that
arrived meanwhile. A keystroke typed during that time, and the user edit that triggered a base-version fault, were lost.

## Decision

The reopen keeps every keystroke. No new bridge message (`doc.getText` already exists, ADR 0132).

1. **Read the page first.** `doc.getText` is sent before `doc.open`. Every `doc.changed` the page sent before its answer is
   handled first and as usual where it fits Core's version; one that does not fit is in the text read.
2. **Fold the page's text into Core as a user edit** (three-way, base = the text Core last knew the page had): what the page
   has beyond the base is the user's, what Core has beyond it is Folio's (for example a Core-first change the page refused).
   The user's part is moved past Folio's (`HostEditRebase`). If both changed the same text, **the editor's text wins** (it is
   what the user sees, ARCHITECTURE 4.3) and an error dialog says Folio's change to those lines was not applied.
3. **Edits on the old model while `doc.open` is on its way** are applied to Core against the text read (rebased like any
   user edit) and reach the new model through `Converge` once the page answered.
4. **No fold after a page error or for a read-only document.** A model change the page did not report (ADR 0120) is not
   user input, so Core's text is shown again, as before; keystrokes typed while the check and reopen run are still kept
   (steps 1 and 3).
5. **When a fold is impossible, say so.** If the page cannot answer `doc.getText`, or an edit on the old model does not fit,
   the reopen falls back to Core's text and an error dialog says typing may be missing. Nothing is dropped silently.
6. **Ordering fix in `BridgeEndpoint.RequestAsync`.** The steps above rely on the UI thread seeing a response in order with the
   page events around it. `RequestAsync` used to await the pending task with `ConfigureAwait(false)`, an extra thread-pool hop
   that let later events overtake the response. It now returns the pending task itself, so a UI-thread continuation is posted
   when the response is dispatched.

## Alternatives

- Replay the dropped `doc.changed` events instead of reading the text: they are only placeable if their base versions chain
  from Core's, which is exactly what fails in a fault. Reading the text covers every case the page can answer.
- Skip `doc.open` once the text is folded (the two sides then agree): fewer disruptions (undo stack, scroll), but a fault may
  mean the page's state is wrong in ways the text does not show. Kept the reopen; revisit if reopens are seen in practice.
- Core-authoritative on overlap: would discard what the user sees. Rejected for the same reason as in ADR 0510.

## Consequences

- A reopen costs one extra round trip (`doc.getText`, chunked for large text; about 1.5 to 2.4 s for 50 MB, ADR 0134).
- Edits on the old model and the new `doc.open` can share version numbers; they are told apart by order, which step 6 makes
  reliable.
- If `doc.open` itself fails, edits on the old model after that are still ignored with a Warning (unchanged; a reload or crash
  recovery sends a new `doc.open` from Core, which holds every edit it took).
- Tests: `BridgeSessionReopenRaceTests` (four causes x four timings, overlap, unreadable page, page error x three timings),
  existing `BridgeSessionHostEditRaceTests` and `BridgeSessionTests` unchanged. Not verified in the real WebView2 app or with
  Playwright: only against the scripted test page.

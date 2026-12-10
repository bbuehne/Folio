# 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7. Related: ADR 0014, 0122, 0131 (host edits), 0340 (monitor), 0350, 0351 (diff).

## Context

SPEC 5.4 asks an automatic reload to keep the scroll position, briefly highlight changed regions in the raw and rendered views and offer a "What changed" button
that opens the diff. ARCHITECTURE 4.4 designed the reload as `doc.applyEdits {reason:'reload', highlight:true}`. The task asked for the edit to be able to say
why and whether to highlight, "additive and optional", after checking what exists.

## What exists (checked in `protocol.ts` and the generated C#)

`DocApplyEditsPayload` already has `reason: 'reload' | 'revert' | 'eolChange' | 'acceptHunk'`, `highlight: boolean` and `keepScroll: boolean` (all required since
M1, ADR 0014). `EditorSession.applyEdits` already honoured `highlight` (a flat 1.5 s decoration) and `keepScroll`. The host (`BridgeSession.PushCoreChangeAsync`)
sent `reason` but always `highlight: false`. So the contract needed no change for the reload edit itself.

## Decision

- **`doc.applyEdits` is unchanged on the wire.** Making the booleans optional would only have turned the generated C# properties into `bool?` for the other agent
  (folio-e33.3) that already writes `Highlight = false`, for no gain. The semantics are now written down instead:
  - `highlight: true` marks the changed lines in the raw view and the matching blocks in the rendered view for 1.8 s (ADR 0353, 0355), whatever the reason.
  - `reason: 'reload'` with `highlight: true` additionally offers "What changed" (ADR 0356). A `revert` or `acceptHunk` is the user's own action; they know what changed.
  - `keepScroll: true` keeps the same text in view and the carets on their text (ADR 0357).
- **"What changed" is page-local.** The page already holds the text before the reload: `EditorSession.applyEdits` reads the model text just before it applies a
  `reload` edit with `highlight: true` (`ReloadInfo.previousText`) and hands it to `WhatChanged`. The diff is previous text (left) against the live model (right):
  no host round trip, no second copy of the old text kept by Core, and it is correct for exactly the reload the bar belongs to even when Core has moved on.
  Asking the host would need Core to keep the pre-reload text and a new request/response pair for a result the page can compute itself.
- **One additive optional field: `DiffStatePayload.kind?: 'disk' | 'reload'`** (`DiffKind`), absent meaning `disk`. The host's banner flow (folio-e33.5) opens a `disk` diff
  with `diff.open`; the page opens a `reload` diff by itself. The host listens to `diff.state` (`BridgeSession.IsDiffOpen`) and must not confuse the two, for example
  it must not clear a conflict banner because a "What changed" diff opened or closed. The page sends `kind` only when it is `reload`, so every existing `disk` message is byte-identical.
  Goldens: `valid/diff.state.event.reload.json`, `valid/diff.state.event.reload.closed.json`, `valid/doc.applyEdits.request.reload.json`; invalid: an unknown `kind`, an unknown `reason`.

## Consequences

- C# `DiffStatePayload` gained `Kind` (`DiffKind?`); `BridgeSession` ignores it so far (it only counts `diff.state` for `IsDiffOpen`). Whoever builds the banner (folio-e33.5) should read it.
- Revisit if the host ever needs to open "What changed" itself (a menu command): then add a `diff.open` variant or a `diff.openReload` request; the page method `DiffView.openReload` exists already.

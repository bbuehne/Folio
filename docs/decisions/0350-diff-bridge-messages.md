# 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.6 (the follow-ups folio-e33.5 and folio-e33.7 use it).

## Context

SPEC 5.4: "Show diff" opens the Monaco diff editor, disk against buffer, with per-hunk accept. ARCHITECTURE 4.4 planned `diff.open` (Core sends the disk
text to the page) and left the rest open: the reply, closing, whether the host needs to hear about the view, how large text travels, and how the message
relates to the version stream (`doc.applyEdits`, `doc.changed`, ARCHITECTURE 4.1).

## Decision

Three messages, all tagged M3 in `ProtocolMap` (`protocol.ts` is the source; the C# records are regenerated, never edited):

| Message | Direction | Payload | Result |
|---|---|---|---|
| `diff.open` | host to page, request, timeout 60 s | `{docId, diskText, diskLabel?}` | `{version}` (the page's model version), or error `not_found` |
| `diff.close` | host to page, event | `{docId}` | none; ignored when no diff is open |
| `diff.state` | page to host, event | `{docId, open, hunkCount, closeReason?}` | none |

- **Request, not event, for `diff.open`.** The host learns whether the page really has that document open (`not_found`) and the call is ordered behind the
  `doc.open` it follows. `diff.close` is an event: closing something that is not open is harmless.
- **Large text uses the existing transfer path.** `diskText` is an ordinary payload field; the endpoint chunks any envelope over 1 MiB (ADR 0024, 0045), exactly as
  for `doc.open` content. Nothing new was added. Tested end to end with 120,000 lines (Playwright, chunked by the fake host) and in the ViewModels tests
  (a scripted page that reassembles chunks).
- **`diskText` is "as Core decoded it", with whatever line terminators the file has.** The page's disk model splits on every terminator. The diff compares lines, so
  terminators do not take part (see Consequences).
- **No `baseVersion` on `diff.open`.** The diff is live against the page's model: it follows every later edit, so pinning it to a version would only
  produce `conflict` errors for typing that was already in flight. The reply returns the page's version so the host can see where the page was.
- **Accepting is not a bridge message.** An accept is a user-style model edit in the page and reaches Core as `doc.changed` with `origin: "user"` (and undo
  as `"undo"`), through the unchanged versioning (ADR 0014, 0015, 0122). `doc.applyEdits` with reason `acceptHunk` (reserved in M1) is *not* used: the host does
  not compute or apply hunks; the page's diff editor does, and one source of truth for edits avoids a second version-conflict path.
- **`diff.state` exists because the host needs it.** The view is closed by the page too (Close button, Escape, a new `doc.open`). Without the event the host's
  banner could not tell "the user is still looking at the diff" from "closed", and could not show "3 changes left". It is sent when the view opens (after the
  first diff computation), when the hunk count changes, and when it closes with a reason: `user`, `host` (`diff.close`) or `documentReplaced` (a new `doc.open`).
- **Versioning.** Additive: new message types keep `protocolVersion: 1` (protocol.ts header, ARCHITECTURE 6.3). `Milestone` gained `'M3'`. There is no minor
  version number in this protocol, so none was bumped. A page without the diff view answers `diff.open` with an error reply, as for any unknown request.
- **Host API (ViewModels only).** `BridgeSession.OpenDiffAsync(diskText, diskLabel?)`, `CloseDiff()`, `IsDiffOpen`, `DiffHunkCount` and the
  `DiffStateChanged` event. A new page load (hello) ends the diff in the session's state, because the reloaded page has none. If a `diff.state` arrives while
  `OpenDiffAsync` is still resuming, the event wins.
- **Not wired.** No command, banner or menu calls `OpenDiffAsync` in this task. The banner and the "Show diff" action belong to the change monitor
  (folio-e33.5) and "What changed" (folio-e33.7). Until they land, the diff view cannot be reached from the app; it is tested through the bridge only.

## Consequences

- The page reload case is covered only in the session state (a unit test); after a WebView reload the host must call `OpenDiffAsync` again if it still
  wants the view. A resync reopen (`doc.open` after a failed flush check) closes the view with reason `documentReplaced`.
- Line terminators are not compared. A file whose only change is LF to CRLF shows "No differences" in the view. The host's own change notice has to carry
  that case (a Core comparison, folio-e33.5); the diff view cannot show it.
- Contract goldens: `tests/bridge-contract/valid/diff.*.json` (five files), read by both the Vitest and the xUnit contract suites, including the coverage test that
  every catalogue message has one.
- Things to retest when this contract changes: `src/Folio.Web/tests/unit/bridge/*`, `tests/Folio.Core.Tests/Bridge/*` (goldens), `BridgeSessionDiffTests`,
  `diff.spec.ts`, and the app harness tests that load the generated registry.

## Alternatives considered

- **Core computes hunks and sends `doc.applyEdits` with `acceptHunk`.** Needs a C# line diff that agrees with what the user sees on screen, a second place for
  hunk boundaries and a conflict path whenever the user types. Rejected; the page already has Monaco's diff.
- **`diff.open` as an event.** Simpler, but a failure (document not in the page) would be silent.
- **A `baseVersion` check.** See above.
- **Leave `diff.state` out and let the host poll.** There is no poll message and the user can close the view without the host.

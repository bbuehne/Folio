# 0511. A confirmed Revert, Reopen or Reload discards only what the user saw

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-4mr

## Context

Revert, Reopen with Encoding and Reload after "Discard your changes" ask first. The user may keep typing while the dialog is
up (the editor keeps focus in some flows) or between the answer and the moment the host edit reaches the page. The brief:
keystrokes typed after the confirmation started must not be dropped.

## Decision

- **Snapshot rule:** the text Core holds when the confirmation returns is the only text the action may discard. The action
  is sent page first with that snapshot as its expected base (ADR 0510).
- If anything changed after that point (a keystroke reached Core first, or the page refused the edit with `conflict`), the
  action is **cancelled and nothing is discarded**. Revert and Reopen with Encoding show "\<action\> cancelled": the document
  changed after you chose it, your latest edits are kept, choose it again to discard them. An explicit Reload reports
  `BufferDirty`; the state machine shows the Diverged notice again with
  `DocumentChangeStateMachine.ExplicitReloadOvertakenDetail`.
- A keystroke made right after the page applied the action (after the echo) is an ordinary edit on the new text and is kept.
- Explicit actions wait for an idle session (no host edit in flight, page holds Core's text) for up to
  `BridgeSessionOptions.HostEditIdleTimeout` (5 s), then give up with "did not complete". Automatic reloads do not wait
  (`Busy`, retried by the state machine).

## Alternatives

- Rebase the keystroke onto the reverted text: rejected. The user asked to discard a known state; mixing in a later edit gives
  a text they never saw and cannot predict.
- Apply the action anyway and drop the late keystroke: the bug this task fixes.

## Consequences

Typing during a confirmation makes the action do nothing, visibly. That is the safe failure. Revisit if users find it
annoying (for example, disable the editor while the dialog is up).

# 0856. When Windows signs out, restarts or shuts down, unsaved text is written first or the user is asked

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-yzu.3
- **Builds on:** [ADR 0063](0063-tab-window-app-view-model-semantics.md), [ADR 0082](0082-hot-exit-setting-off.md), [ADR 0101](0101-exit-flow-with-hot-exit.md),
  [ADR 0800](0800-crash-handler-preserving-unsaved-buffers.md), [ADR 0854](0854-typing-the-page-has-not-handed-over.md)

## Context

Folio had no handling for the end of the Windows session. Its close prompt cancels the window's `Closing` and asks later, and WPF ignores
that when the app shuts down. So the last seconds of typing could be lost, and with hot exit off all unsaved text was lost without a word.

What the documentation says:

- WPF raises `Application.SessionEnding` once for the app, on its UI thread. Unless the handler cancels, WPF calls `Shutdown`.
- Windows sends `WM_QUERYENDSESSION` for a sign-out, a restart or shutdown, and also when an installer or Windows Update has to close the
  app. After about 5 s without an answer Windows offers to end the app.
- An app that answers "no" is listed on Windows' full-screen page with the reason it gave to `ShutdownBlockReasonCreate`. The user can go
  back, or shut down anyway. Microsoft's advice is to hold a shutdown only when there is a reason.

## Decision

Everything happens inside `SessionEnding` (`SessionEndHandler` in the shell, `SessionCoordinator.DecideSessionEnd` for the decision):

1. All pages are asked for their last edits, for at most 0.5 s.
2. The session of all windows is written with the unsaved text, blocking for at most 2.5 s. This is the time-boxed write of ADR 0800.
3. **Hot exit on and every unsaved text written:** Folio closes, with no question. The next start brings everything back and does not
   report a crash.
4. **Some unsaved text is not on disk** (hot exit off, a document over the size limit, a failed write): Folio answers "no" and gives a short
   reason, such as "2 documents have unsaved changes." The normal exit prompt opens behind Windows' page. Once it is answered and
   Folio closes, nothing holds the shutdown any more. If the user picks "Shut down anyway", the text is gone, as Windows' page says.
5. Before the last session was restored, or after a finished exit, nothing is written, so a good session is never replaced.

**Updates.** Folio's own update restart runs the normal exit flow first, so it already has the prompts and the write. If Windows ends the
session during that prompt, rules 1 to 4 apply. An installer or Windows Update that closes Folio takes the same path as a shutdown.

## Consequences

- With hot exit on (the default) a sign-out loses nothing and is never held up, unless writing fails.
- If another app stops the shutdown after Folio agreed, Folio is closed all the same. That is how WPF works; the next start restores it.
- When Windows forces the end (`ENDSESSION_CRITICAL`, or a power loss), nobody can hold it. With hot exit off the text is then lost:
  the setting says that unsaved text is not kept on disk (ADR 0082).
- **Manual check (owner):** see below. Tests cover the decision, the waiting and the bounds, not a real sign-out.

**The manual check.** With hot exit off in Settings, type into an untitled tab and sign out of Windows. The page "Folio" with "has unsaved
changes" must appear. Choose Cancel: Folio must show its Save prompt. Then turn hot exit on, type again, sign out at once and sign in: Folio
must open with the text and without the "closed unexpectedly" bar.

## Platforms

- **Logic:** ViewModels (`DecideSessionEnd`), Core for the write.
- **Platform services:** the end-of-session event and the block reason, in the shell (`SessionEndHandler`, `user32`).
- **macOS:** `applicationShouldTerminate` answers "now" or "later" and may wait for a prompt; the decision is the same.
- **iOS companion (iPhone, iPad):** no such event; text must be saved when the app goes to the background.
- **Data and protocol:** no change.
- **Web layer:** no change.
- **Linux (later):** the session manager's inhibit and "prepare for shutdown" signals.

## Alternatives considered

- **Always hold the shutdown and ask:** hot exit makes the question needless, and Windows' guidance is not to hold it.
- **Write the text also with hot exit off:** it would put text on disk that the user asked Folio not to keep there.
- **Handle `WM_QUERYENDSESSION` in every window:** WPF's own handler still shuts the app down, and several windows would decide separately.

## References

- SPEC 5.1; folio-yzu.3
- https://learn.microsoft.com/dotnet/api/system.windows.application.sessionending
- https://learn.microsoft.com/windows/win32/shutdown/wm-queryendsession
- https://learn.microsoft.com/windows/win32/shutdown/shutdown-changes-for-windows-vista
- https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-shutdownblockreasoncreate

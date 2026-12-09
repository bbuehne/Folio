# 0028. Folio.Snap drives the app over the instance pipe behind --automation

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 8.2: `tools/Folio.Snap` launches the app, opens fixtures in given view
modes and window sizes, **waits for render-complete signals from the web layer
(no fixed sleeps)**, captures PNGs and exits, in light and dark themes. Snap
needs a way to tell the app what to open and to learn when rendering is done.

## Decision

- Snap starts Folio with `--automation --data-dir <temp>`. Only in that mode
  does the primary's named pipe (ADR 0027) accept automation commands:
  `openFixture {path, viewMode, theme, windowSize}` and
  `waitRendered {docId, timeoutMs}`.
- `waitRendered` answers when the host has received `view.ready` (editor) or
  `render.completed` (preview) for the current render `seq` of every visible
  surface (ARCHITECTURE 10.1).
- The app also mirrors render state into a UI Automation property on the status
  bar's render-status element, so FlaUI tests can wait on it without the pipe.
- Snap then captures the window with UI Automation/FlaUI.

## Consequences

- No sleeps: screenshots are taken exactly when rendering finished.
- The automation commands exist in release builds but are reachable only when
  the app was started with `--automation`, and only by the same user at the
  same elevation (`CurrentUserOnly`). The `--data-dir` in the identity keeps
  automation instances apart from the user's.
- The page-side render tracker (seq counting) is shared with Playwright tests.

## Alternatives considered

- **Fixed sleeps:** forbidden by SPEC 8.2.
- **A separate automation pipe or HTTP port:** a second listener to secure.
- **UI Automation only:** cannot easily pass "open this fixture in split view at
  1280x800"; still used as the FlaUI wait signal.

## References

- SPEC 8.1, 8.2
- ARCHITECTURE 9, 10.1, section 11 item 16; ADR 0027
- Beads: folio-72m.12 (Folio.Snap v1), folio-72m.13 (FlaUI smoke tests), folio-7aq.18 (render-complete signal)
- PipeOptions.CurrentUserOnly: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions

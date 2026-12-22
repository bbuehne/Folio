# 0715. `screenshot` and `wait_for_close` tools deferred

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9: "screenshot and wait_for_close optional")

## Context

SPEC 5.9 lists `screenshot` (must never take focus) and `wait_for_close` as optional tools.

## Decision

Neither is built in this task.

- **`screenshot`.** Folio.Snap's capture (ADR 0111) restores, resizes and composes WebView2 captures; on the real profile
  that would change the user's window and could reveal content of other tabs. A safe design (capture only the visible
  page with `CapturePreviewAsync`, never resize or restore, return PNG as MCP image content, a size cap) needs its own
  tests and review of what leaves the machine through the agent.
- **`wait_for_close`.** `--wait` already offers this for editors. As an MCP tool it would hold a tool call open for
  minutes, which most MCP clients time out; it needs a progress-notification design.

Follow-up: Beads issue for both, discovered from folio-8mi.

## Consequences

The five display tools cover the SPEC's required set. An agent can poll `list_tabs` to see whether the user closed a tab.

## Amendment (owner answer q55, 2026-12-18; built in folio-2wu): `screenshot` with per-session consent

- **Status:** Accepted (revisit). `wait_for_close` stays deferred for the reason above.

### Decision

`folio mcp` offers a sixth tool, `screenshot`, under these rules (owner answer q55):

1. **What is captured.** Only the page of one Folio tab as it is shown: the tab's own WebView2 surfaces, each captured with
   `CoreWebView2.CapturePreviewAsync` (PNG): the editor page (source, rendered Markdown, or both in split view) and, for an HTML
   or LaTeX tab, its isolated HTML view or PDF view, put side by side where they are in the window (gaps mid grey). Never
   `PrintWindow`, never the screen, never other windows, menus, dialogs or other tabs. An HTML document's isolated view is
   captured as shown: it is the user's own document.
2. **Which tab.** `path` (an open file; it must be the selected tab of its window), or `window` (a window number from
   `list_tabs`: its selected tab), or neither (the selected tab of the most recently active window). Optional `view` only
   asserts what the tab shows; a mismatch fails with `not_visible`. The view is never switched.
3. **No window changes.** Nothing is restored, resized, focused or activated. A minimized or hidden window, a tab that is not
   the selected tab, or a tab whose page is not loaded fails with `not_visible` and a sentence saying what the user or the
   agent can do (`open` selects a tab; restoring a minimized window is left to the user).
4. **Per-session consent.** The first `screenshot` call of an MCP session asks the person. A session is one `folio mcp`
   process, which serves exactly one MCP client over stdio; it makes a random GUID session id (122 random bits, 32 hex characters) at start
   and sends it, with the client's name and version from `initialize`, in every `displayScreenshot` request. The primary keeps
   the answers in memory (`ScreenshotConsent`, Core):
   - The question is a non-activating bar in the most recently active window, built like the folio-ltg.13 connection prompt
     (ADR 0844 amendment): "Claude session *client* asks to see screenshots of Folio's pages", buttons **Allow screenshots for
     this session** and **Deny**, a UI Automation live region, the F6 window-banner region, the taskbar button flashed with
     `FlashWindowEx(FLASHW_TRAY | FLASHW_TIMERNOFG)` and the Inbox badge counting it.
   - Allow: this and later requests of the session are captured. Deny: refused now and later without asking again.
   - No answer within **60 seconds**: the call fails with `refused`; nothing is recorded, so the next call asks again.
   - Calls of one session while its question is open share that one question; other sessions queue behind it (at most 16
     waiting; more are refused at once). A caller that goes away (cancelled call, closed connection) stops waiting; when no
     caller of a question is left, the question leaves the bar.
   - Nothing is captured while a question is open: the capture runs only after `Allowed`, and the tab is resolved again then.
   - Answers are forgotten when Folio exits, and beyond 256 remembered sessions the oldest is forgotten (it asks again).
5. **Size cap.** At most 1568 pixels on the long side and 1,150,000 pixels in all (scaled down, aspect kept, never up), and a PNG
   of at most 700,000 bytes; a larger PNG is scaled down again (up to 4 times, not below 320 pixels on the long side, else the
   call fails). 700,000 bytes base64-encoded fits the 1 MiB pipe frame (ADR 0041) with the tab description, so the pipe
   protocol is unchanged apart from the new message pair. The endpoint refuses to send anything above the byte cap.
6. **Result.** MCP content `[text (JSON), image (image/png)]`; `structuredContent` `{tab, mime_type, width, height, scaled,
   captured_width, captured_height}`. Errors: `refused`, `not_visible`, `not_open`, plus the usual ones (ADR 0712).

Pipe: `displayScreenshot {path? | window?, viewMode?, session, client}` -> `displayScreenshotTaken {tab, png (base64), width,
height, capturedWidth, capturedHeight}`, new error codes `notVisible` and `refused`. An older primary answers `unknownType`
(`folio_too_old`). The request may take up to the answer time plus the command time (90 s).

### What leaves the machine, and why consent per session

The PNG goes to the MCP client (for Claude Code, the agent session), which normally sends it to its model provider as part of
the conversation. It can show anything in that page, including unsaved text, private documents, and remote images the user
allowed. The other tools return text the agent mostly already has (paths it opened, render errors of files it wrote); a picture
of a tab can show a document the agent never opened (any tab can be named by window). So the person decides, per session, at
the moment it matters: an "always allow" switch would outlive the session the person trusted, and asking per call would be
noise. Deny is sticky for the session so a looping agent cannot nag. A new connection asks again because a new process is a new
agent run the person has not seen.

Limits of the protection: the pipe admits only the current user at the same elevation (ADR 0041), so a program running as that
user could send its own session id and ask; it still meets the same question. A session id is not a secret against such a
program, and Folio does not treat it as one.

### Alternatives considered

- **A setting (always / never).** Rejected by the owner (q55): consent should follow the session.
- **Consent held in the `folio mcp` process.** Rejected: the primary is what captures, so it must enforce the answer; a client
  that skipped the check would otherwise capture freely.
- **Raising the pipe frame limit for screenshots.** Not needed: the byte cap fits the existing frame.
- **Window capture with `PrintWindow` (Folio.Snap's path).** Rejected: it can include other windows' popups and chrome, and Snap
  restores and resizes windows (the original reason for deferral).

### Platforms

- **Logic:** Core (`ScreenshotConsent`, `ScreenshotLimits`, protocol, tool schema and validation) and ViewModels
  (`ScreenshotPermissionPromptViewModel`, badge count, F6 region). The shell only captures pixels, composes, scales, encodes and
  draws the bar.
- **Platform services:** web-view capture (`CapturePreviewAsync` on Windows) behind the shell's `DisplayHost`; taskbar attention
  behind `ITaskbarAttention`; IPC as ADR 0041/0711.
- **macOS:** `WKWebView.takeSnapshot(with:completionHandler:)` per surface, the same consent bar, Dock bounce
  (`NSApp.requestUserAttention(.informationalRequest)`) for attention; a Unix socket instead of the pipe.
- **iOS companion (iPhone, iPad):** not applicable: there is no local MCP server on iOS.
- **Data and protocol:** nothing stored; the session id and client name are OS-neutral text; the PNG is standard. Versioned by
  the display capability (an old primary answers `unknownType`).
- **Web layer:** no change; captures happen from the host, not from page script.

### Not verified (folio-2wu)

The capture path (`DisplayHost.ScreenshotAsync`, real WebView2 surfaces, DPI placement of split views) and the bar in a real
window were not run in this task (no window, FlaUI or Snap runs on the owner's machine); they are covered by unit tests of the
parts and need a FlaUI/CI run and a manual check.

### Addendum 2026-12-21 (folio-yzu.5): the prompt says what the answer covers

The answer is per session, not per file: it covers every tab, also of files the session opens itself later. The bar, its
announcement and the user guide now say so. Asking again for files outside the open folders was considered: the `open` command does not
carry the session, so Folio cannot tell which session opened a tab. That needs a protocol change and is left as a possible next step.

**Platforms:** ViewModels text only; the same everywhere.

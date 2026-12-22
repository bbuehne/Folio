# 0865. A crashed page is loaded again a few times, then only when asked

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21

## Context

The editor, the HTML view and the PDF view are WebView2 pages in processes of their own. When such a process ended, Folio loaded
the page again at once, every time, with no limit and (in the HTML and PDF views) without a word. A document that ends its page's
process each time it is drawn would repeat that without end.

Facts from the WebView2 documentation: `ProcessFailed` is raised on every WebView2 that used the process; after
`RenderProcessExited` the app has to load the page again; after `BrowserProcessExited` every control is closed and has to be made
again; `RenderProcessUnresponsive` is repeated while the page does not answer and may resolve by itself; a frame's, the GPU's and
the utility processes' failures do not take the page away.

Core owns the text (ADR 0014), so a page that is gone costs no text that Core has received. But the bridge still counted the page as
present until a new one said hello: a Save in between asked the old page for its last edits and waited for the answer.

## Decision

- `PageRecovery` (ViewModels, no WPF, a test clock) decides. Each view has its own: at most **3 reloads within 5 minutes**; the next
  crash stops. Reloads older than 5 minutes no longer count, so a page that works for a while has its tries back.
- **Stopped:** in place of the page the view says what happened in plain words and offers **Try again**, which gives all tries back.
  In the HTML view Reload and Disable scripts do the same, since the user asks for them. A change of the file does not: an agent that
  writes every second must not end the process every second.
- **Hidden views are not loaded** and use no try. They load when shown next. So a tab that shared a renderer with the document at fault
  does not lose its tries to it, and a hidden page cannot repeat anything. Two views shown at the same time that share a renderer
  each count their own tries; that cannot be told apart.
- **A browser process that ends** counts the same way. Its view is made again by the same rule. If that fails, the view stops with the reason.
- **The text:** the end of the page goes through the bridge's message queue behind everything the page sent before it. Then the page
  counts as not there: requests to it end at once, and Save, Save As, Close, hot exit and edits by Folio work on Core's text. In the
  editor the state builds on "cannot open this document" (ADR 0854). An edit that cannot be placed is reported as before (ADR 0513).
- **Unchanged:** a page that does not answer, and failures of frames, GPU or utility processes, are only logged.
- A spare editor whose process ends is thrown away; the next tab makes its own.

## Consequences

- A document that cannot be shown costs four short attempts, then rests. Other tabs keep working.
- An edit still inside the page when its process ends (not yet sent to Folio) is lost, as before; the page sends each edit as it is made.
- The number of tries and the window are judgment calls, not measured.
- The notice at the first crashes (ADR 0800) is unchanged.

## Platforms

- **Logic:** `PageRecovery`, `BridgeSession` (ViewModels) and `BridgeEndpoint.NotePageGoneAsync` (Core). The shell reports the end of the page, loads it and draws the notice.
- **Platform services:** the web view's process events, in the WPF shell (`EditorWebView`, `HtmlPreviewView`, `PdfPreviewView`).
- **macOS:** same rule; WKWebView reports the end of its content process to its navigation delegate (to be checked when the port is built).
- **iOS companion (iPhone, iPad):** same rule for the pages it shows.
- **Data and protocol:** nothing stored, no change of the bridge's messages.
- **Web layer:** unchanged.
- **Linux (later):** nothing beyond the web view's own process events.

## Alternatives considered

- **A growing pause between endless reloads:** still never says that something is wrong, and flickers for ever.
- **One count for the whole app:** one bad document would use up the tries of the others.
- **Show the page without its preview:** the editor itself may be what fails, and it cannot be told from outside.

## References

- SPEC 5.10; ARCHITECTURE 4.3; ADR 0014, 0018, 0513, 0800, 0854, 0860; folio-927.9.
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-related-events

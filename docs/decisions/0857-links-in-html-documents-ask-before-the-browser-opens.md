# 0857. A link in an HTML document asks before it opens the browser or mail program

- **Status:** Accepted (owner decision q70, 2026-12-21: ask, with an "Always" option); the details below are Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-yzu.5
- **Amends:** [ADR 0403](0403-html-view-navigation-links-and-permissions.md), [ADR 0404](0404-html-view-remote-content-and-csp.md)

## Context

ADR 0403 sends a link of an HTML document to the browser after a user gesture, at most once a second. The document writes the
address, and the user did not see it before the browser opened. Blocking remote content (ADR 0404) is about requests of the page
and does not cover links. The user should see where a link goes and decide.

## Decision

- **Ask every time.** An `http`, `https` or `mailto` link of an HTML document opens only after the user answers a native Folio dialog.
  It shows the site large, the whole address in a read-only box that scrolls and can be selected, and the document's name.
- **What is shown is what is opened.** The address is plain ASCII: other characters are percent-encoded and a non-ASCII host is
  shown and opened in its `xn--` form. An address over 32,000 characters is refused (Windows cannot open it).
- **Buttons:** Open, "Always open links to <site>", Cancel. Cancel is the default, has the keyboard focus and is what Escape does.
  The other two have no access key and work only 0.7 seconds after the dialog appears, so a key or click meant for the page does nothing.
- **"Always" is one exact site**: scheme, host and port. `http` and `https` differ, subdomains differ, there are no wildcards. Stored in
  `html.openLinksWithoutAsking` (at most 200), shown, editable and removable in Settings > Privacy and security, with Reset.
- **Mail links** are asked about every time and have no Always. The dialog names every recipient and the other fields filled in.
- **A page cannot nag.** The gesture and one-per-second rules of ADR 0403 stay. One prompt is open at a time in the whole app; links
  that arrive meanwhile are dropped, and the second starts again at the answer. After a Cancel, further prompts from that document
  are dropped for **30 seconds**, and the view's notice says so. A site on the list is not affected by that pause.
- With no prompt available the link is refused.
- Links to a file of the same folder open in Folio as before, without a prompt. A query is refused, a
  fragment is dropped, and only the path of an existing file is used, so they stay on this computer.
- Markdown links are unchanged (ADR 0232): a rendered Markdown document runs no scripts of its own.

### Addendum: the PDF view of LaTeX documents (folio-1e7, owner decision q71, 2026-12-21)

Web and mail links in a LaTeX document's PDF follow the same rules: the same prompt, the same list of sites, and the same 30 quiet
seconds after a Cancel. `ExternalLinkFollower` (ViewModels) holds the rules for both views, so they cannot drift apart. The PDF view
says why a link did nothing in a row of its own above the PDF. Links to files and other schemes stay refused there.

## Consequences

- Reading an HTML document with many web links takes one more click per link, until its site is on the list.
- Links to a site on the "Always" list are not shown first. The user guide says to add only trusted sites.
- A click on a second link right after a Cancel does nothing for up to 30 seconds; the notice explains it.
- Still open, as recorded in ADR 0404: WebTransport, WebRTC and preconnect (folio-qd3).

## Platforms

- **Logic:** Core (`ExternalLink`, `ExternalLinkGate`) and ViewModels (`ExternalLinkFollower`, `ExternalLinkConsent`, the texts). The
  shell only draws the dialog.
- **Platform services:** `IExternalLinkPrompt` (WPF: `ShellDialog`) and `IExternalLauncher` (Windows: ShellExecute).
- **macOS:** same rules; a native sheet and `NSWorkspace.open`. The 32,000 limit is Windows', and is kept so all shells agree.
- **iOS companion (iPhone, iPad):** same prompt before `UIApplication.open` if the companion shows scripted HTML.
- **Data and protocol:** a list of strings in `settings.json`; no platform types.
- **Web layer:** not involved: the page never sees or draws the prompt.
- **Linux (later):** same, with `xdg-open`.

## Alternatives considered

- **Show the address in the status bar only:** easy to miss, and the user cannot decide there.
- **Refuse all web links:** safe, but documents with references become hard to use.
- **"Always" for a domain with its subdomains:** shared hosting gives different people subdomains of one domain.
- **A dialog drawn in the page:** the page could draw over it or answer it.

## References

- SPEC 5.6; ADR 0114, 0232, 0401, 0403, 0404; Beads folio-yzu.5.

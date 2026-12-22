# 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second

- **Status:** Accepted (revisit); amended 2026-12-21 by [ADR 0857](0857-links-in-html-documents-ask-before-the-browser-opens.md): a web or mail link opens only after the user agreed to its address
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6: external links go to the system browser; popups and downloads are blocked. A hostile page can also navigate
itself by script, meta refresh or form post, or open links in a loop.

## Decision

- Every top-level navigation other than the current document (fragments included) is **cancelled**
  (`UserContentPolicy.ClassifyNavigation`). A cancelled navigation is followed only when it is a user gesture
  (`IsUserInitiated`) and the `ExternalLinkGate` allows it, which is **at most one link per second**:
  - an http/https link with a host and no user name, or `mailto:`, goes to the system (`IExternalLauncher`);
  - a link to a file in the same folder (no query string) opens that file in Folio (`IDocumentLinkOpener`), after the
    same file-scope check as requests (ADR 0401);
  - anything else (`file:`, `javascript:`, `ms-settings:`, `data:`, Folio hosts, other folders) is refused.
- `target=_blank` and `window.open` never open a window (`NewWindowRequested` is handled). A clicked `target=_blank` link
  is followed like any other link.
- Frames may load `about:blank`/`about:srcdoc`, the document's own host, and remote pages only when remote content is allowed.
- The `Permissions-Policy` header turns off camera, microphone, geolocation, clipboard read, display capture, USB, serial,
  HID, Bluetooth, MIDI, payment, WebAuthn, wake lock, idle detection, local fonts and window management. Permission requests are denied too.

## Consequences

- Tested with a real WebView2 using trusted DevTools clicks: script navigations, `window.open`, form posts and meta
  refresh leave the view on its document and open nothing. Clicked links reach the recording launcher or opener, a second
  link inside one second is dropped, fragments scroll, and `ms-settings:`/`file:` links do nothing.
- A page cannot open anything without a gesture. A user who clicks two links quickly loses the second one.
- **Corrected 2026-12-21 (ADR 0857):** these two rules limit how often a link opens; they are not the user's agreement to its
  address. The link prompt is.

## Alternatives considered

- **Navigate inside the view:** the view would leave the document and the folder scope would no longer mean anything.
- **No rate limit:** a page could turn one click into many opened tabs through script-dispatched clicks marked as user gestures.

## References

- SPEC 5.6; ADR 0234 (Markdown links), ADR 0401.

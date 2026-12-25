# 0884. A WebKit bundle: its own bridge transport and app origin, fixed by the build

- **Status:** Accepted (revisit)
- **Date:** 2026-12-25
- **Task:** folio-kgc.8

## Context

The pages reach the host through `window.chrome.webview` and only on `https://app.folio.invalid` (ADR 0047). A WKWebView has
neither: messages go through a script message handler, and WebKit does not let an app serve `https` itself, so the pages come from
a scheme of Folio's own, `folio-app://app` (ADR 0850). Every trial on a Mac so far patched both by hand.

ADR 0850 is still proposed: MAUI, or AppKit with Folio's own WKWebView. Both show the pages in a WKWebView that Folio
configures, so this part does not wait for that choice.

## Decision

- **The build decides, not the page.** `FOLIO_WEB_HOST` is `webview2` (default) or `webkit`; any other value stops the build.
  `src/bridge/webHost.ts` holds the origin and transport of each. The editor page of a Windows bundle has no code for the
  WebKit channel or origin, and the other way round (the build stops if it does), so the check of the page stays one exact
  address and the top window.
- `pnpm run build:webkit` writes to `dist-webkit/`, so a WebKit build cannot end up in the Windows package.
- **Both ways an envelope is JSON text.** WebKit turns objects into Objective-C values, in which `true` and `1` are hard to tell
  apart; the host's codec wants the text anyway.
  - Page to host: `webkit.messageHandlers.folio.postMessage(json)`.
  - Host to page: `window.folioReceive(json)`, called with `callAsyncJavaScript` in the page's world and the text as an
    argument, never pasted into the script. The function exists only while the bridge listens. Text that is not JSON throws, so
    the shell's call fails.
- **The host names the sender.** `OriginValidator.FromWebKit(protocol, host, port, isMainFrame)` takes the fields of the message's
  `frameInfo` and gives the logical app origin for exactly `folio-app`, `app`, no port, main frame; else null. The shell passes
  the result to `BridgeEndpoint.ReceiveAsync`, whose own check (ADR 0047) is unchanged and refuses null.

## Consequences

- The Windows pages behave as before. The protocol is unchanged.
- A shell must register the handler `folio` only in the web view of the app pages, never in the one for a user's HTML.
- **Checked in a real WKWebView** (2026-12-25, macOS 27.2.1, a small AppKit program; the unit tests use a stand-in): the
  handshake, opening, editing and a reload work; 900 kB in one message and 1.7 MB in 13 parts come back identical; `frameInfo`
  gives `folio-app`, `app`, 0 and `isMainFrame`; frames, `folio-user://doc` and other hosts are refused. The rule of `FromWebKit`
  was applied in Swift there. **Not checked:** the .NET host on a Mac, Mac Catalyst, iOS, typing by a person.
- A shell must wait for the page's hello before it calls `folioReceive` (before that the call fails), and must answer
  `content.readData`, even with "not found", or the preview stays pending.
- A shell must allow navigation only to the exact app address. `frameInfo` does not tell `folio-app://app:0` or
  `folio-app://user@app` from it; both would still be Folio's own pages from Folio's own scheme handler.
- **Not covered:** the web addresses of a document's images (`doc-<hash>.folio.invalid`, also in the pages' content security
  policy) need a WebKit counterpart (ADR 0017, 0233); the LaTeX PDF view, the Explorer preview and the Copy as Rich Text
  page have channels of their own, for WebView2 only.

## Platforms

- **Logic:** the sender check in Folio.Core; the transport in the web layer.
- **Platform services:** none new. The Windows transport is unchanged.
- **macOS, iOS companion:** the shell serves `dist-webkit/` on `folio-app://app`, registers `folio`, and calls `folioReceive`.
- **Data and protocol:** the envelopes are the same on every system.
- **Web layer:** this is the transport adapter; nothing else in the page asks which web view it is in.
- **Linux (later):** WebKitGTK has the same kind of message handler. Whether this bundle fits has not been checked.

## Alternatives considered

- **Look for either channel at run time:** one bundle, but then the page accepts two origins and two channels everywhere.
- **The shell gives the page a fake `chrome.webview`:** no page change, but it hides which web view this is, and it needs a script
  in the page before the page's own.
- **Post objects:** natural in JavaScript, but the host then has to turn Objective-C values back into JSON.

## References

- ADR 0017, 0045, 0047, 0842, 0850; ARCHITECTURE 6.4.
- https://developer.apple.com/documentation/webkit/wkscriptmessage/body,
  https://developer.apple.com/documentation/webkit/wksecurityorigin,
  https://developer.apple.com/documentation/webkit/wkwebview/callasyncjavascript(_:arguments:in:in:completionhandler:)

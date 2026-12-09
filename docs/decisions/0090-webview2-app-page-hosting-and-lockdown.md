# 0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

folio-7aq.2 builds the WPF side of ARCHITECTURE 5.1-5.4 and 6.1/6.4. Facts checked against the
pinned SDK's XML docs and Microsoft Learn (2026-12-09), and by the tests in
`tests/Folio.App.Wpf.Tests`:

- `Microsoft.Web.WebView2` 1.0.4370.26 is the latest stable on nuget.org; its `LICENSE.txt` is
  BSD-3-Clause. Runtime on the dev machine: 158.0.4370.61.
- `AddWebResourceRequestedFilter(uri, context, requestSourceKinds)` is the non-deprecated overload;
  the 2-argument one misses cross-origin iframes.
- `WebResourceRequested` is not raised for virtual-host URLs; it is raised for a cancelled
  top-level navigation's document request too (seen in tests).
- `ProcessFailed`: `RenderProcessExited` gets an error page and needs `Reload`/navigate;
  `BrowserProcessExited` closes the WebView, which must be recreated; `RenderProcessUnresponsive`
  repeats while it lasts. Do not recover inside the handler (reentrancy).
- Chromium refuses page-initiated `file:` navigations and loads from an https page before
  `NavigationStarting` / `WebResourceRequested` (tests: the host filter never sees them).

## Decision

- **Environment:** `AppWebEnvironment` creates one `CoreWebView2Environment` on
  `AppPaths.WebView2AppDataDirectory`, lazily on the first `GetAsync()` or at
  `ApplicationIdle` via `PrewarmWhenIdle`. A failed creation is not cached; `Invalidate` drops an
  environment whose browser process died. Options: defaults plus `AreBrowserExtensionsEnabled = false`.
- **Per tab:** `EditorWebView` (a `Decorator` whose child is the WPF `WebView2`), one per tab.
  Before the first navigation: settings (script and web messages on; host objects, default
  script dialogs, status bar, zoom, pinch, swipe, autofill, password save and SmartScreen off;
  dev tools, default context menu and browser accelerator keys only in Debug), mapping
  `app.folio.invalid` -> `web\` with access `Deny` (ADR 0017), the `*` filter for all contexts and
  all source kinds answering 403 to anything not on the app origin, and a guard that cancels
  top-level and frame navigations off the app origin, popups, downloads, external schemes and
  permission requests. Then it navigates to `editor.html?build=<id>`.
- **Bridge transport:** `WebMessageReceived` is accepted only if the sender is this tab's current
  `CoreWebView2` and `args.Source` passes `OriginValidator`; `args.Source` goes unchanged to
  `BridgeEndpoint.ReceiveAsync` (which checks again). Host-to-page: the endpoint serializes and
  chunks on the caller's thread; each frame is posted with `PostWebMessageAsJson` in its own
  `Dispatcher.InvokeAsync` (Normal priority).
- **Document:** after every successful `bridge.hello` the host reads the document from Core
  (`EditorWebViewOptions.OpenDocument`) and sends `doc.open` from a thread-pool thread.
- **Recovery:** renderer exit -> navigate to the editor page again; browser exit -> dispose the
  control, invalidate the environment, create a new control in the same `EditorWebView`;
  either way the next hello re-sends Core's text. Unresponsive and other process kinds are
  reported (`Activity`) only.
- Opening http(s) links in the system browser is not built (only denied); it belongs to `link.open`.

## Consequences

- Nothing in this component can give the bridge to another origin: the guard keeps the page on the
  app origin, the pump drops other origins and senders (tested with a real foreign-origin page),
  and Core rejects them again.
- A process crash loses only page state not in Core (Monaco undo history, view state).
- folio-72m.8 integration: see `EditorWebView` remarks; `MainWindow` owns no WebView2 code.
- Every tab gets its own renderer process (20 tabs -> 20 renderers, measured); see ADR 0091.

## Alternatives considered

- **Reload via `CoreWebView2.Reload()` after a renderer crash:** equivalent, but navigating to the
  known URL also works when `Source` is the error page.
- **Auto-recreate on `RenderProcessUnresponsive`:** a 50 MB load can trip it; killing would lose work in flight.
- **Allow the document folder host now:** belongs to the preview work (`doc-<hash>.folio.invalid`, M2).

## References

- SPEC 3, 5.10; ARCHITECTURE 5.1-5.4, 6.1, 6.4, 7; ADR 0017, 0018, 0020, 0026, 0045, 0047.
- Beads folio-7aq.2; integration folio-72m.8; Monaco folio-7aq.3; user content folio-7kw.6.
- `src/Folio.App.Wpf/WebHost/`, `tests/Folio.App.Wpf.Tests/`.
- AddWebResourceRequestedFilter: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.addwebresourcerequestedfilter
- CoreWebView2ProcessFailedKind: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2processfailedkind
- Package: https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26

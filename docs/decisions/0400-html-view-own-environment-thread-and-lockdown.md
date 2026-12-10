# 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6 asks for a separate WebView2 environment and user data folder for HTML documents, no bridge, scripts on by
default. SPEC 3.4 says user HTML never gets the bridge. The app's pages share one environment and one WebView2 thread
(ADR 0135); a page that keeps its browser process busy delays every call on that thread.

## Decision

- **One shared user-content environment** (`UserContentWebEnvironment`), created on first use, never at startup. It has
  its own user data folder (`%LOCALAPPDATA%\Folio\Cache\WebView2\UserContent`, so `AppPaths.WebView2UserContentDataDirectory`),
  which means its own browser process, cookies, storage and cache, and its **own WebView2 thread**. A hung or hostile
  page never delays the app pages' thread. If the environment fails to create, nothing is cached and the next view tries again.
- **Lockdown** (`UserContentLockdown.ApplySettings`, the same in Debug and Release): `IsWebMessageEnabled=false`,
  `AreHostObjectsAllowed=false`, no injected scripts, `AreDevToolsEnabled=false`, `AreBrowserAcceleratorKeysEnabled=false`,
  default script dialogs off (`ScriptDialogOpening` never accepts), status bar, swipe navigation, autofill and password
  saving off. The context menu keeps only copy and editing items.
- **Handlers cancel everything else:** `NewWindowRequested` (no window ever opens), `DownloadStarting`, `PermissionRequested`
  (deny), basic auth, client certificates, certificate errors (cancel), `LaunchingExternalUriScheme`, screen capture.
- **Process failures:** if the renderer exits, the newest state is loaded again; if the browser process exits, the
  environment is dropped and the view is rebuilt.

## Consequences

- Measured in `HtmlPreviewTests` with a real WebView2: a busy-loop page leaves the UI thread and the tab's editor page
  answering, and the tab closes without hanging. A dialog loop shows nothing. Every permission is denied. No service worker registers.
- **Runtime behaviour that differs from the SDK docs** (seen on the installed runtime, 2026-12-10): `window.chrome.webview`
  still exists in user pages, and with `IsWebMessageEnabled=false` its `postMessage` does **not** throw. No message reaches
  `WebMessageReceived`, and the test checks exactly that. The host's `PostWebMessageAsString` also does not throw. Folio
  never calls it on a user view, and no test depends on it. Host objects are refused ("Access is denied").
- A second browser process costs memory once an HTML tab is rendered. It is never started for Markdown-only sessions.

## Alternatives considered

- **A second profile in the app environment:** still the app's browser process and thread, so a busy page could stall it.
- **One environment per HTML tab:** more isolation between documents, but one browser process per tab. The per-folder
  origin (ADR 0401) already separates storage between folders.

## References

- SPEC 3.4, 5.6; ARCHITECTURE 5.1; ADR 0135 (WebView2 threads).
- https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder
- https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2settings.iswebmessageenabled

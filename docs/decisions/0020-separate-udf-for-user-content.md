# 0020. Separate WebView2 user data folder (not a profile) for user content

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 5.6 says the HTML rendered view uses "a separate, isolated WebView2 with
no host bridge, its own user data folder, and the document's folder as its
only local file scope". WebView2 also supports multiple profiles under one user
data folder. Facts (Microsoft Learn): one browser process per user data folder;
two environments on the same folder with different options fail to create
WebViews; Microsoft recommends a custom user data folder for WPF apps, created
via `CoreWebView2Environment.CreateAsync(..., userDataFolder, options)`.

## Decision

Two environments, two user data folders:

| | App environment | User-content environment |
|---|---|---|
| Folder | `%LOCALAPPDATA%\Folio\Cache\WebView2\App` | `%LOCALAPPDATA%\Folio\Cache\WebView2\UserContent` |
| Bridge | yes, origin-checked | none: `IsWebMessageEnabled = false`, no host objects, no injected scripts |
| Used for | editor pages (Monaco, preview, diff) | user HTML (SPEC 5.6), LaTeX PDF view (M4) |

Status is "Accepted" because SPEC 5.6 fixes the separate folder; the profile
option is recorded only to show it was considered.

## Consequences

- User content runs in its own browser process: a stronger boundary than a
  profile, and nothing (cookies, storage, cache) is shared with app pages.
- Two browser processes when both kinds of document are open; more memory.
- folio-7kw.6 must prove that `window.chrome.webview.postMessage` from a user
  page has no host-side effect.

## Alternatives considered

- **Second profile under the app's user data folder:** shares the browser
  process; does not meet SPEC 5.6's "its own user data folder".

## References

- SPEC 3.4, 5.6
- ARCHITECTURE 5.1, 5.5, section 11 item 7; ADR 0017, 0026
- Beads: folio-7kw.6, folio-7aq.2
- Process model: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-model
- User data folder: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder
- Multiple profiles: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/multi-profile-support
- IsWebMessageEnabled: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2settings.iswebmessageenabled

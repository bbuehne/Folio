# 0850. macOS and iOS shell: .NET MAUI with Folio's own WKWebView handler, gated on an input-method check

- **Status:** Accepted for the macOS desktop app (owner, 2026-12-26), with a known limit: Chinese, Japanese and Korean input methods
  are not supported in the editor. The iOS part stays proposed (folio-kgc.1)
- **Date:** 2026-12-20
- **Task:** folio-ltg.5 (ADR 0842: macOS desktop and an iOS companion)

## Context

ADR 0842 needs a shell for the macOS desktop app and, later, the iOS companion. Three .NET shells were tried on one Mac with the
smallest proof of each Windows guarantee: host `src/Folio.Web` (Monaco, IME, the preview of `fixtures/markdown/kitchen-sink.md`),
a host/page bridge with an origin check (ADR 0047), a native control bound to an existing ViewModel, an isolated user-HTML view
(ADR 0090, 0400, 0404), printing and a paginated PDF (ADR 0611), and, for MAUI and Uno, the same project on iOS.

**Setup (all per-user, in one deleted folder).** macOS 27.2.1 arm64, Xcode 27.2 (27B52), iOS Simulator 27.2 (iPhone 18 Pro).
.NET SDK 10.0.405 with workload set 10.0.405.1 (Microsoft.iOS / Microsoft.MacCatalyst 27.2.10029, the packs for Xcode 27.2).
Folio main 47a17c3; Folio.Core and Folio.ViewModels built unchanged (warnings as errors). `pnpm@12.18.0` built Folio.Web; the
spike made `APP_ORIGIN` a build-time value (not committed). Fixture copied by hash (sha256 `5b8d81be...7585`), never modified.
At the time Folio pinned SDK 10.0.302: the 3xx band only reaches workload set 10.303.1, whose packs need Xcode 26.6, so an Apple build
needs the 4xx band (or Xcode 26.6). *(2026-12-22: Folio is on 10.0.405 since ADR 0004's change, so this is settled.)*

| Item | MAUI 10.0.110 (Mac Catalyst + iOS) | Avalonia 12.2.2 + Avalonia.Controls.WebView 12.1.2 | Uno.Sdk 7.0.22 (Uno.WinUI 7.0.65, Skia) |
|---|---|---|---|
| 1. Host Folio.Web | **Pass.** Own handler, own `WKWebViewConfiguration`, `WKURLSchemeHandler` serves `folio-app://app` (secure context, `crypto.subtle`). Monaco, full preview (22 headings, table, 10 code blocks, 3 KaTeX, 7 SVG) | **Fails as shipped**: only `file://` (no scheme handler, Avalonia issue #57); WebKit refuses ES-module scripts on `file://`. **Pass** after setting WebKit's undocumented `allowFileAccessFromFileURLs` through the native handle | **Fails** on macOS and iOS: `SetVirtualHostNameToFolderMapping` becomes `file://`; modules refused (`load failed: editor-*.js` and every chunk); no access to the configuration |
| Typing, IME | A person typing fast on the hardware keyboard: a whole 69-character sentence arrived, nothing lost. Paced synthetic keys, Return, arrows, Backspace and the Option-E, E dead key work. **Synthetic bursts lose keys**: 22 keys sent at once kept 1; at 50 ms per key 13 of 14 arrived; TextEdit and Avalonia lost none with the same input (cause not found) | All keys, the burst and the dead key arrive (AppKit `WKWebView`) | Not reached (page does not run) |
| 2. Bridge + origin | **Pass.** `WKScriptMessage.frameInfo` gives `securityOrigin` and `isMainFrame`; a page on `folio-user://doc` sending `bridge.hello` was rejected; 26 messages accepted | Works through a shim shipped inside the page (no document-start script API). `WebMessageReceived` carries the body only: no origin, no frame. Every view gets the handler | Works through the in-page shim. Event args carry only `WebMessageAsJson`; every view has `unoWebView`. `PostWebMessage*` is not implemented (host to page via `ExecuteScriptAsync`) |
| 3. ViewModel binding | **Pass**: `DocumentTabViewModel.Title` and `IsDirty` bound to native labels; `IsDirty: True` after typing (Mac and iOS) | **Pass**: `ReflectionBinding`; label shows `IsDirty: True` | Bindings show the initial values; change not shown (no edits reached the host) |
| 4. User-HTML isolation | **Pass.** Own scheme `folio-user://doc`, no message handler, CSP `sandbox allow-scripts` as a response header, non-persistent store, `WKContentRuleList` blocking `^https?://`: a `no-cors` fetch and a real remote image are blocked (checked on Mac; the iOS run used the earlier, weaker network probes); popups refused; top navigation cancelled | **Weak.** `loadHTMLString` with an https base: same handler as the app view, `localStorage` writable, cookies kept, CSP only as a meta tag (no `sandbox`), no request filter (`no-cors` fetch reached the network, image loaded). Navigation guard works | **Weak.** Origin `null`, no `localStorage`, but the `unoWebView` channel is present, the store is persistent, and there is no request filter (fetch reached the network, image loaded). Popup and navigation guards work |
| 5. Print / PDF | `createPDF`: one tall page. `UIPrintPageRenderer` over a locked-down print view (JavaScript off, app scheme) of the rendered preview: **7 A4 pages**, Mac and iOS. Interactive print panel not exercised | `PrintToPdfStreamAsync`: one page. Silent paginated PDF **not achieved**: `NSPrintOperation` ignored `NSPrintJobSavingURL` and showed a Save panel; synchronous `runOperation` deadlocked. `ShowPrintUI` is a print panel | `PrintAsync`, `PrintToPdfAsync`, `ShowPrintUI`: `NotImplementedException` on Skia. On iOS the native `WKWebView` can be found through UIKit and used directly |
| 6. Same project on iOS | **Pass**: identical results on the simulator (layout cramped) | Not in scope | Builds and runs on the simulator; same failures as macOS |
| Licenses (nuspec of every package restored, beyond Folio's own) | 14 packages, all MIT | MIT, plus ANGLE natives (BSD-3, Windows only) | Apache-2.0/MIT, but the desktop output includes GtkSharp and friends (**LGPL-2.0**), Uno.Fonts.Roboto ships **OFL-1.1** fonts, and the implicit `Uno.Sdk.Extras` build package is under a **no-distribution EULA** |

Other observations: in the Catalyst build all three web content processes ended together after about 18 idle minutes
(nothing in the system log; the disk was 97% full), leaving blank views that took no input until the app was restarted: a shell
must reload on `webViewWebContentProcessDidTerminate`, the WebKit counterpart of WebView2's `ProcessFailed`. Avalonia.Native would not start while the screen was locked (`not able to start the RenderTimer. Native
error code is: -6661`); Avalonia cannot hide a native web view with `Opacity` (the "hidden" print view drew over the window);
Uno's Debug build tries to reach a development server (`RemoteControlClient: Failed to connect`).

**Follow-up on 2026-12-24** (folio-kgc.1): a small MAUI Mac Catalyst app with Folio's own `WKWebView` handler (one web view, Folio
main 79659c7) next to a plain Catalyst `UITextView`, U.S. input source, driven by a UI automation tool with two ways to send keys.

| Input | Plain `UITextView` | Monaco in `WKWebView` |
|---|---|---|
| 22 letters as inserted text | All 22 | The first letter; then the last one repeated about every 84 ms until Return was pressed. Letters inserted during the repeat were lost |
| Key presses about 40 ms apart, 10 different letters | Not run | 9 of 10. The missing one was `a`, pressed after the inserted text above |
| Key presses about 40 ms apart, 20 times `x` | Not run | All 20 |
| 5 letters as inserted text, then Return, then `a` three times and `s` | Not run | First letter, then the last one repeated until Return; then `aas` (the first `a` lost) |

- So the loss is in the Catalyst web view, not in Catalyst text input as such. The spike's Avalonia run (AppKit `WKWebView`) lost
  nothing.
- **Likely cause, inferred from the pattern; the events themselves were not inspected:** the tool sends inserted text with key
  code 0, which is also the `A` key, and the Catalyst web view takes events with the same key code as one key held down. That
  explains the single letter, the repeat and the lost `a`. A keyboard gives every key its own code. WebKit's source (`main`, read
  2026-12-25) takes the repeat flag from UIKit and makes no repeats itself in this path, so the cause is probably in UIKit, whose
  source is closed. The spike's run at 50 ms per key (13 of 14) was not repeated.
- UI automation of this shell must send key presses, not inserted text. **Open risk:** programs that insert text the same way
  (text expanders, dictation, remote control) may fail in the editor. None was tried.
- **Idle:** with the app open and idle for 40 minutes, no content process ended and the view stayed usable. The loss seen in the
  spike (three web views, nearly full disk) was not reproduced and stays unexplained; the reload rule below stands.
- **Input methods, from WebKit's source only (no input method was tried):** a keydown that an input method used always gets key
  code 229, but `isComposing` is read from the page when the event is made, so it can already be false for the Return that accepts
  a word. Folio.Web's find bar, log filter and "Escape clears the change marks" now check both (`editor/composing.ts`).

**Not verified.** A real IME (Japanese, Chinese, Korean input sources were not switched on: only dead-key composition); typing on
iOS; programs that insert text into the Catalyst web view; the interactive print panels; signing, notarization, the App
Sandbox (the Catalyst app ran unsandboxed and ad-hoc signed) and App Store review of a private WebKit preference; Release, trimmed
or AOT builds, startup time and memory; Mac Catalyst desktop conventions (menus, multiple windows, file panels, FSEvents);
Avalonia with Folio's own `WKWebView` in a `NativeControlHost`; Uno with a loopback server or a classic-script bundle; license
texts of native assets inside packages (ICU data, Skia) beyond the nuspec.

## Decision

Decided by the owner on 2026-12-26 for the Mac. The input-method half of the gate below **failed**: with a Japanese input source the
first word typed in the Catalyst web view arrived wrong. The owner accepted that as a limit instead of taking the fallback, because
Folio is made for text that needs no input method. Accents from dead keys work (see "The first version").

- **Shell: .NET MAUI, one project for `net10.0-maccatalyst` and `net10.0-ios`, with Folio's own `WKWebView` handler** (not
  MAUI's `WebView`): Folio creates the `WKWebViewConfiguration`, so it owns the scheme handlers, script message handler,
  content worlds, content rule lists and data stores. MAUI is the only candidate that met items 1 to 6 with public APIs only.
- **Gate before accepting:** typing with one CJK input source in the Catalyst build (fast typing on the hardware keyboard
  passed). The lost synthetic bursts were compared with a plain Mac Catalyst `UITextView` on 2026-12-24 (see the follow-up
  above): key presses arrive, inserted text does not. If real input loses keys and the cause is Mac Catalyst, take the fallback
  instead: an AppKit desktop shell (Avalonia 12 hosting Folio's own `WKWebView` through `NativeControlHost`, to be verified) with
  MAUI for the iOS companion, sharing the WebKit host code and Folio.ViewModels.
- **Not Uno 7**: its WebView cannot host Folio.Web from the package on either Apple head, exposes no origin, has no print API on
  Skia, and brings LGPL-2.0 assemblies and an EULA build package into a macOS build.

## The first version (2026-12-26)

`src/Folio.App.Maui` opens, edits, shows and saves documents. Building and running it: `docs/BUILDING_MAC.md`. What Mac Catalyst
needed beyond the plan above, each found by using the app:

- **Pictures of a document** come from the scheme `folio-doc://`; Core and the bridge keep the `https` address, and the page changes it
  only where it sets or reads an image source (`bridge/documentAddress.ts`). The Windows bundle has neither the scheme nor the code.
- **Copy:** WebKit drops the `text/plain` a page sets in its `copy` event in a Catalyst app. The shell adds it (`WebHost/CopiedText.cs`).
- **The window in use:** scenes of all visible windows stay active on a Mac, so MAUI's `Window.Activated` does not follow the user from
  one window to another, and a menu command would act on the wrong document. The shell listens to AppKit's key-window notification.
- **Quit** from the Dock, a logout or a restart closes every window before the app ends. The shell answers that Apple event itself, as
  Quit in the menu does. `terminate:` is called from a timer: from a block of the main queue the process waits for itself until
  macOS kills it.
- **The close button and the file panels** go through AppKit with public API by the Objective-C runtime: Catalyst's document picker
  gives no path to a new file, and UIKit cannot ask before a window closes.
- **Window restoration** of the Mac is off; Folio restores its own session.
- **Keys typed while a page opens its document** (0.6 to 0.8 s in a Debug build, folio-kgc.26) go to an invisible `UITextView` in the
  tab's web view (`WebHost/EarlyKeys.cs`), because the page would drop them. When the document is open the page enters them as typing
  (`editor.edit` with `type`, ADR 0851); the text view keeps the keyboard until nothing is left, so the order stays. The text belongs
  to its tab, also when that tab is hidden meanwhile. WebKit takes keys for a text field only when it gets the focus while the page
  has the keyboard, else every later key is lost: so `type` leaves the focus alone, and the shell takes the focus from the page's field
  before it gives a page the keyboard. Not kept: arrow keys and shortcuts inside the editor pressed in that time, and
  text for a document that turns out to be read-only, and a Backspace in the moment the letters before it are
  being handed over. Closing the tab or quitting in that time does not save the text.
  The handover follows `BridgeSession.DocumentOpened`, so it also comes when only the session's own retry opened the document (ADR 0854).
  When the document cannot be opened, the text view gives the keyboard up, and the window says why in place of the page. "Try Again"
  is offered only for a page that crashed (ADR 0865), as on Windows; then the keys kept so far are handed over. After a page refused the
  document, the few letters typed before that are lost.
  Tested with real key presses at about 5 a second. Not tested: faster typing, where a key could be lost in the few milliseconds
  between the handover and the start of WebKit's text input, and Cmd+V while the page opens.

After it came the rendered view of HTML files (ADR 0820), the folder sidebar and Go to File (ADR 0886), Local History (ADR 0890), the
Settings window (ADR 0891), export and printing (ADR 0892), the command palette (ADR 0893), the PDF view of LaTeX files (ADR 0894) and the user guide (ADR 0895).
Not in it yet: an installer, signing, updates. Not tried: dictation, inserting from the emoji picker (the picker opens), an Intel Mac, a macOS older than 27.

**Known limit:** a key pressed while the page does not respond is lost when its tab is then moved to another window with the mouse
(seen with the page process stopped on purpose). Likely cause, not proven: Mac Catalyst inserts a letter only after the page has
answered the key press, so there is no edit yet to hand over. Letters the page has taken are handed over (ADR 0141).

## Consequences

- The web layer gains a WebKit transport next to the WebView2 one (`window.webkit.messageHandlers.<name>`, host to page by
  `evaluateJavaScript`), and `APP_ORIGIN` becomes a per-platform value: WebKit cannot register `http`/`https` with
  `WKURLSchemeHandler`, so the app origin is a custom scheme (`folio-app://app`). The host maps the WebKit origin to the logical
  one before `OriginValidator` (ADR 0047), using `frameInfo.securityOrigin` and `isMainFrame`.
- ADR 0017's virtual host names need WebKit counterparts (`folio-app:`, `folio-user:` schemes); ADR 0090's `*` request filter
  becomes a `WKContentRuleList` plus scheme handlers, which cannot inspect or answer `http(s)` requests (no 403 body, only block).
- ADR 0611 maps to a locked-down print view paginated by `UIPrintPageRenderer` (proven) or `UIPrintInteractionController`.
- The Apple build needs SDK 10.0.4xx (workload set pinned per Xcode); Folio's `global.json` pins 10.0.405 (ADR 0004).
- Every web view reloads when its content process ends (seen in the spike after 18 idle minutes), as the WebView2 shell does
  on `ProcessFailed`.
- Follow-up tasks: the IME gate; the WebKit bridge transport; the print path; Catalyst desktop conventions.

## Platforms

- **Logic:** unchanged: Folio.Core and Folio.ViewModels run as they are; the shell only creates views and wires.
- **Platform services:** web hosting (scheme handlers, message handler, rule lists) behind the existing bridge transport seam;
  printing behind `IDocumentPrinter`; the Windows implementations stay WebView2.
- **macOS:** Mac Catalyst app (UIKit on Mac), `src/Folio.App.Maui`.
- **iOS companion (iPhone, iPad):** the same MAUI project; the spike rendered the document on an iPhone simulator.
- **Data and protocol:** bridge protocol unchanged; only the transport and the app origin string differ per platform.
- **Web layer:** works in WKWebView over a custom scheme with no Folio.Web change beyond the transport and `APP_ORIGIN`
  (shown with an in-page shim); ES modules require a non-`file:` origin.
- **Linux (later):** not covered by MAUI; a Linux shell would be a separate decision (WebKitGTK).

## Alternatives considered

- **Avalonia with its WebView control:** good AppKit text input and MVVM, but no scheme handler, no message origin, no
  document-start scripts and a handler in every view; hosting needs a private WebKit preference. Kept as the fallback with
  Folio's own `WKWebView` instead of the control.
- **Uno Platform 7:** see the Decision.
- **Native Swift shells:** not in this spike's scope (the .NET ViewModels would need a bridge or a port).

## References

- folio-ltg.5; ADR 0017, 0047, 0090, 0400, 0404, 0611, 0613, 0842; `docs/design/platform-ports.md`.
- MAUI handler customization: https://learn.microsoft.com/dotnet/maui/user-interface/handlers/customize
- WebKit: https://developer.apple.com/documentation/webkit/wkurlschemehandler,
  https://developer.apple.com/documentation/webkit/wkscriptmessage/frameinfo,
  https://developer.apple.com/documentation/webkit/wkcontentruleliststore,
  https://developer.apple.com/documentation/uikit/uiprintpagerenderer
- WebKit source: `Source/WebKit/UIProcess/ios/WKContentViewInteraction.mm`, `Source/WebCore/platform/ios/WebEvent.mm`,
  `Source/WebCore/page/EventHandler.cpp`, `Source/WebCore/dom/KeyboardEvent.cpp` (https://github.com/WebKit/WebKit).
- Avalonia WebView, no custom scheme: https://github.com/AvaloniaUI/Avalonia.Controls.WebView/issues/57 (open on 2026-12-20);
  `MaciosWebViewAdapter.cs` at 12.1.2.
- Uno 7.0.65: https://github.com/unoplatform/uno/blob/7.0.65/doc/articles/controls/WebView.md;
  `src/Uno.UI/Generated/3.0.0.0/Microsoft.Web.WebView2.Core/CoreWebView2.cs` (`[Uno.NotImplemented("__SKIA__")]`),
  `src/Uno.UI/UI/Xaml/Controls/WebView/Core/CoreWebView2WebMessageReceivedEventArgs.cs`,
  `src/Uno.UI.Runtime.AppleUIKit/UI/Xaml/Controls/WebView/Native/iOSmacOS/UnoWKWebView.iOS.cs`.
- Workload set contents: NuGet package `Microsoft.NET.Workloads.10.0.400` 10.405.1.

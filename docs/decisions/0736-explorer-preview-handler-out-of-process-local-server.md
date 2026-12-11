# 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

SPEC 5.9 asks for an Explorer preview handler for `.md`: a separate project, out of process, which must never crash Explorer.
If it is unstable, Folio ships without it and records why. Beads folio-4x5.4. ADR 0706 already constrains it:

- The server exe lives in `current\` and is registered by that path.
- The updater may kill it; Explorer must survive that.
- It holds no locks on documents.

What the documentation says. Microsoft Learn was read on 2026-12-11 through a web-fetch agent; GitHub pages were read for
architecture only, and no code was copied.

- **Hosting models** (<https://learn.microsoft.com/en-us/windows/win32/shell/preview-handlers>):
  - Preview handlers always run out of process.
  - The preferred model is an in-process server hosted by `Prevhost.exe`.
  - The other model is a "local Component Object Model (COM) server", described as "not recommended for several reasons"
    (the reasons are not given).
  - A managed handler is told to use a dedicated Prevhost instance (an AppID with `DllSurrogate = Prevhost.exe`).
  - <https://learn.microsoft.com/en-us/windows/win32/shell/building-preview-handlers> still assumes local servers exist: the
    message pump calls TranslateAccelerator "whether prevhost.exe or a custom local server".
  - No page says which `CLSCTX` Explorer uses, or whether a `LocalServer32` registration is honoured.
- **Registration** (<https://learn.microsoft.com/en-us/windows/win32/shell/how-to-register-a-preview-handler>):
  - The handler is named by `shellex\{8895b1c6-b41f-4c1c-a562-0d564250836f}` = CLSID under the file type. The example uses
    the ProgID.
  - The class key holds `DisplayName` (the example also has an AppID and `InprocServer32`).
  - `Software\Microsoft\Windows\CurrentVersion\PreviewHandlers` (HKLM or HKCU) lists handlers "as an optimization". It is
    documented as per user on Windows 7; current Windows is not mentioned.
  - `DisableLowILProcessIsolation` is "not recommended" and concerns prevhost only.
- **Interfaces** (building page;
  <https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ipreviewhandler>,
  <https://learn.microsoft.com/en-us/windows/win32/api/propsys/nn-propsys-iinitializewithstream>,
  <https://learn.microsoft.com/en-us/windows/desktop/api/Propsys/nn-propsys-iinitializewithfile>):
  - Initialization is `IInitializeWithStream` ("strongly preferred"), `IInitializeWithFile` or `IInitializeWithItem`. "Do
    not load the data in Initialize."
  - The call order is Initialize, `SetWindow`, `DoPreview` (create the child window and render), `SetRect` (resize), then
    `Unload` (release the stream; re-initialize before the next `DoPreview`).
  - Also required: `IObjectWithSite` and `IOleWindow` (`GetWindow` returns the window or `E_FAIL`).
  - `IPreviewHandlerVisuals` is optional.
  - `TranslateAccelerator` should forward to the frame, or return `S_FALSE`.
- **PowerToys** (MIT; <https://github.com/microsoft/PowerToys/tree/main/src/modules/previewpane>, `MarkdownPreviewHandler`'s
  `Program.cs` and `MarkdownPreviewHandlerControl.cs`):
  - A native C++ DLL is the registered handler, loaded in prevhost.
  - It starts a .NET WinForms + WebView2 exe and passes it the parent window and the rectangle.
  - That exe sets its current directory to its own folder, because the directory inherited from Explorer can break
    WebView2's sandboxed children.
  - It uses its own WebView2 user data folder and `--block-new-web-contents`.
- **WebView2 user data folder** (<https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder>):
  - Specify a custom user data folder.
  - One WebView2 session per folder at a time.
  - Each extra folder costs a browser process.
- **.NET local servers** (<https://github.com/dotnet/samples/tree/main/core/extensions/OutOfProcCOM>): a .NET exe can be a
  COM local server (`CoRegisterClassObject`). The sample uses built-in COM interop, not source-generated COM.

## Decision

**A .NET 10 exe, `Folio.PreviewHandler.exe`, registered as a COM local server (`LocalServer32`).** It sits beside
`Folio.exe` in `current\` and implements the documented interfaces itself. No Folio code is ever loaded into Explorer or
prevhost.

- **Project.** `src/Folio.PreviewHandler`:
  - `net10.0-windows` WinExe.
  - It references `Folio.Core` and the WebView2 Core API only: no WPF, no WinForms, no ViewModels, no Velopack. The
    architecture test enforces this.
- **COM.**
  - Uses source-generated COM: `[GeneratedComInterface]` and `[GeneratedComClass]`, with `StrategyBasedComWrappers`.
  - The class object is registered with `CoRegisterClassObject(CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE | REGCLS_SUSPENDED)`
    and `CoResumeClassObjects`.
  - Interfaces implemented: `IPreviewHandler`, `IInitializeWithStream`, `IInitializeWithFile`, `IObjectWithSite`,
    `IOleWindow` and `IPreviewHandlerVisuals`.
  - Every entry point catches every exception and returns an HRESULT:
    - `E_UNEXPECTED` when the call comes out of order.
    - `HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED)` for a second Initialize.
    - `E_FAIL` with no window.
  - `TranslateAccelerator` returns `S_FALSE`.
  - The process exits after 60 s with no live handler object.
- **Threads.** One STA owns the COM objects and the windows. It runs a Win32 message loop with a `SynchronizationContext`
  that posts to a message-only window. The STA never waits:
  - The stream is marshalled to an MTA thread and read there, with a time box.
  - A file path is read on the thread pool.
  - Settings and WebView2 creation are awaited, not blocked on.

  This matters because the preview window is a child of Explorer's window, which ties the two threads' input together.
- **Rendering.**
  - A plain Win32 child window (`FolioPreviewHandlerHost`) holds a WebView2 Core controller.
  - The user data folder is `<Local>\Cache\WebView2\ExplorerPreview` (Folio's own, not the app's).
  - It shows the new web page `explorer-preview.html`, which reuses the editor's `LivePreview` (render worker, sanitizer,
    themes, math, Mermaid, Vega, maps and code highlighting) in rendered mode only.
  - Page lockdown is the same as for app pages:
    - The app folder is mapped as `app.folio.invalid`, with access Deny.
    - A request filter answers 403 to everything except that host and the document folder's own files (Core
      `DocumentFolderFiles`).
    - No remote content.
    - Navigation, new windows, downloads and permissions are refused.
  - The page has no bridge, only `show` and `rendered` messages.
  - Rendering is time-boxed. If the page or WebView2 fails or times out, the window draws a plain GDI message instead.
- **Content.**
  - Decoding is the same as for an open file (`DocumentCodec`).
  - Files over `largeFile.previewThresholdBytes` get a notice. With a stream, the size check comes from `IStream::Stat`
    before reading.
  - Binary content, and missing or locked files, also get a notice.
  - Files are opened read-only with share `ReadWrite | Delete` and are never written.
  - With a stream there is no folder, so relative images do not load. With a path they load from the document folder.
- **Theme.** Order of precedence: Windows high contrast, then Folio's `theme` setting, then Windows' app mode
  (`AppsUseLightTheme`). Settings are read without writing (`SettingsStore` is read only).
- **Registration (Core `ExplorerPreviewRegistration`, through `ShellIntegration`, ADR 0723/0724).**
  - Opt-in setting `shell.explorerPreview`, default off.
  - What is written:
    - `HKCU\Software\Classes\CLSID\{7AC1DBD7-76AA-48FB-9CFD-C90B0A6ED294}` holds the name, `DisplayName` and `LocalServer32`
      = the quoted `current\Folio.PreviewHandler.exe`.
    - `.md` and `.markdown` get `ShellEx\{8895B1C6-...}` = that CLSID.
    - The CLSID is listed under the per-user `PreviewHandlers` key.
  - No `InprocServer32`, no AppID, no `DisableLowILProcessIsolation`, nothing under HKLM.
  - An extension whose per-user value already names another handler is left alone and reported as blocked.
  - Turning the setting off, or uninstalling, removes only values naming Folio's CLSID, then the keys that are left empty.
  - The installed app's follower and the install, update and uninstall hooks apply it. Settings > File Explorer has the
    checkbox.
- **Packaging.**
  - `Pack-Folio.ps1` publishes the handler self-contained into its own folder and merges it into the app's publish folder.
  - Overlapping files must be identical. The one exception is `WindowsBase.dll` (a facade in the handler, WPF's real
    assembly in the app), where the app's copy is kept.
  - The handler's runtime packs are checked like the app's.
- **Never in tests.** Tests never register anything on the real profile and never touch Explorer:
  - Registration tests use the in-memory registry or `HKCU\Software\Folio.Tests\<guid>`.
  - Handler tests start the exe with a fresh CLSID. COM finds the running class object without the registry. The tests
    drive it through COM's own proxies from an STA, with an off-screen, non-activating test window as the pane.

## Consequences

- Folio's preview looks like Folio's rendered view. It is as safe as the editor's preview: sanitized, no scripts from the
  file, no remote content.
- The first preview starts a process and a WebView2 browser, which takes a second or two. The process stays for 60 s
  after the last preview.
- **Unverified until the owner tries it** (RELEASING.md 8.1 steps). If any of these fails, the handler is broken in
  Explorer even though every test passes:
  - **Activation.** That Explorer activates a `LocalServer32` preview handler at all. The docs say a local server is "not
    recommended", not that it is unsupported. That prevhost-hosted handlers need `DllSurrogate` suggests Explorer asks for a
    local server, but this is an inference.
  - **Handler lookup.** That a per-user `.md\ShellEx` value is found when the user's default app (`UserChoice` ProgID) has a
    handler of its own. The docs' example registers under the ProgID.
  - **Per-user list.** That the per-user `PreviewHandlers` list matters on current Windows.
  - **Display.** DPI and focus behaviour of a WebView2 window parented to Explorer's window from another process.
- Updates: the updater kills the server (ADR 0706), and the next preview starts the new one. A test kills the server
  mid-preview and checks that the pane's thread survives and that a new server previews again.
- Keyboard accelerators are not forwarded to the frame (`TranslateAccelerator` returns `S_FALSE`). Keys reach Explorer
  only when focus is in Explorer.

## Alternatives considered

- **Managed in-process DLL in a dedicated prevhost (`DllSurrogate`).**
  - This is the documented managed path.
  - It loads the .NET runtime and WebView2 into a surrogate shared with nothing else, but a crash or hang there is in a
    Windows process Folio does not own.
  - The updater cannot replace a DLL that prevhost holds.
  - .NET in-process COM servers need a comhost and `InprocServer32` registration.
  - Rejected for now, given ADR 0706.
- **PowerToys' design: a native DLL in prevhost that starts a .NET exe.**
  - This is the fallback if Explorer refuses a local server.
  - A small NativeAOT or C++ shim would be the registered `InprocServer32` (in prevhost). It would start or reuse
    `Folio.PreviewHandler.exe` and hand over the window and rectangle.
  - The rendering, threading, content and lockdown code in this project would stay as it is.
  - It costs a native component in prevhost (the code most likely to hurt Explorer) and a second registration. To be
    recorded in a new ADR if needed.
- **Render to a bitmap or plain text, with no WebView2.** This would not use Folio's renderer, and math, diagrams and maps
  would be lost. Rejected.
- **Registering under the ProgID `Folio.Markdown` too.** That only helps when Folio is the default app. Left out until the
  owner's test shows that the extension key is not enough.

## References

- SPEC 5.9; ADR 0706, 0720, 0723, 0724, 0090 to 0092 (WebView2 hosting, app page lockdown); Beads folio-4x5.4
- <https://learn.microsoft.com/en-us/windows/win32/shell/preview-handlers>
- <https://learn.microsoft.com/en-us/windows/win32/shell/building-preview-handlers>
- <https://learn.microsoft.com/en-us/windows/win32/shell/how-to-register-a-preview-handler>
- <https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ipreviewhandler>
- <https://learn.microsoft.com/en-us/windows/win32/api/propsys/nn-propsys-iinitializewithstream>
- <https://learn.microsoft.com/en-us/windows/desktop/api/Propsys/nn-propsys-iinitializewithfile>
- <https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder>
- <https://github.com/microsoft/PowerToys/tree/main/src/modules/previewpane> (MIT; architecture only)
- <https://github.com/dotnet/samples/tree/main/core/extensions/OutOfProcCOM>

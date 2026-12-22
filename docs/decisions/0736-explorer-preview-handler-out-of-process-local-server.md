# 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Amended:** 2026-12-11, folio-4x5.18 (Low integrity: writable state in LocalLow; see Amendment 1)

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
  - The user data folder is the handler's own, not the app's. It was `<Local>\Cache\WebView2\ExplorerPreview`; since the
    amendment below it is `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler\WebView2`.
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
  (`AppsUseLightTheme`). Settings are read without writing (`SettingsStore` is read only). **Superseded by amendment 2:**
  Folio's `theme` setting no longer affects the preview.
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

## Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity

### What the owner measured with 0.0.8

- Explorer does activate the `LocalServer32` handler: svchost (DcomLaunch) started `Folio.PreviewHandler.exe -Embedding`.
  Explorer stayed stable.
- The pane showed the fallback text "Folio's preview needs the Microsoft Edge WebView2 Runtime, which could not be
  started", although the runtime was installed.
- The handler's token had integrity RID 0x1000 (Low), not an AppContainer. prevhost.exe was Low too. COM started the
  local server with the token of its Low activator.
- No `preview-handler-*.log` existed. A Low process cannot write `%LOCALAPPDATA%\Folio`, which holds the log folder and the
  WebView2 user data folder `Cache\WebView2\ExplorerPreview`.

### Sources

- **Low processes and LocalLow.** A Low process may write only objects labelled Low. The folder for that is
  `%USERPROFILE%\AppData\LocalLow` (FOLDERID_LocalAppDataLow,
  `{A520A1A4-1780-4FF6-BD18-167343C5AF16}`). Sources:
  - "Designing Applications to Run at a Low Integrity Level":
    <https://learn.microsoft.com/en-us/previous-versions/dotnet/articles/bb625960(v=msdn.10)>
  - KNOWNFOLDERID: <https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid>
  - Checked on this machine with icacls: LocalLow carries `Mandatory Label\Low Mandatory Level:(OI)(CI)(NW)`;
    `%LOCALAPPDATA%` has no label, so it counts as Medium.
- **Reading is allowed.** The default mandatory policy is no-write-up only, and an object with no label counts as Medium.
  So a Low process can read `%APPDATA%\Folio\settings.json` if the DACL allows it. Source:
  <https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control>
- **WebView2 at Low.**
  - The docs require only that the user data folder be readable and writable:
    <https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder>
  - In WebView2Feedback #198 a Microsoft engineer says the user data folder "also needs to be LowIL". The SmartScreen
    crash discussed there has since been fixed, so no browser argument is needed:
    <https://github.com/MicrosoftEdge/WebView2Feedback/issues/198>
  - In #1675 a shell preview handler got `E_UNEXPECTED` until its user data folder moved under LocalLow:
    <https://github.com/MicrosoftEdge/WebView2Feedback/issues/1675>
  - Known risks: #1969 (iframe navigations fail at Low; Folio's preview refuses frames anyway) and #3134 (a runtime
    regression, 109.0.1518.55, briefly broke Low hosts, PowerToys included).
- **PowerToys (MIT, architecture only).**
  - Its Markdown, Monaco and SVG preview handlers run their .NET exe at Low.
  - They put the WebView2 user data folder at `%USERPROFILE%\AppData\LocalLow\Microsoft\PowerToys\<Name>Preview-Temp` and
    their logs under `AppData\LocalLow\Microsoft\PowerToys`.
  - They pass no sandbox or feature flags, only `--block-new-web-contents`.
  - See `src/modules/previewpane/MarkdownPreviewHandler/MarkdownPreviewHandlerControl.cs` and
    `src/common/ManagedCommon/Logger.cs`.
- **Low token for tests.** The documented recipe is `OpenProcessToken`, `DuplicateTokenEx`,
  `SetTokenInformation(TokenIntegrityLevel)`, then `CreateProcessAsUser` (bb625960 above). The Low SID is `S-1-16-4096`;
  the article's sample string is wrong. A lowered copy of the caller's own token needs no extra privilege:
  <https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessasuserw>
- **COM across integrity levels:**
  <https://learn.microsoft.com/en-us/windows/win32/com/the-com-elevation-moniker> (section "CoCreateInstance and Integrity
  Levels").

### Decision

- **Writable state goes to LocalLow, always.** Core `AppPaths.LowIntegrityRoot` is `SHGetKnownFolderPath(
  FOLDERID_LocalAppDataLow)\Folio`. If that call fails, it falls back to the `LocalLow` sibling of `%LOCALAPPDATA%`. Below it:
  - `PreviewHandler\Logs`: `preview-handler-*.log`;
  - `PreviewHandler\WebView2`: the user data folder.
- **The same path at every integrity level.** The handler uses these paths whatever its integrity level. The level is
  read from its token and written to the first log line only.
  - One place to look, whichever way Explorer, a test or a future shim started it.
  - A Medium process can write LocalLow too, so nothing is lost.
  - The alternative (LocalLow only when Low) gave two log places and two WebView2 profiles for no gain.
- **Tests redirect it.** With `--data-dir`/`FOLIO_DATA_DIR`, the root is `<dir>\locallow`. Tests never write the real
  LocalLow.
- **Settings are only read, from the normal root.** `SettingsStore`'s constructor only reads. If the read fails, defaults
  apply (unchanged). Verified at Low by a test: the dark theme in a Medium-labelled settings file is applied. (Since
  amendment 2 the test proves the read with `largeFile.previewThresholdBytes` instead, as the theme is no longer read.)
- **Integrity is never raised.** No AppID `RunAs`, no elevation, no browser flags. `--block-new-web-contents` is not
  added, because new windows are already refused in `NewWindowRequested`.
- **The fallback message says what failed.** Only `WebView2RuntimeNotFoundException` says the runtime is not installed.
  Access denied, a COM error (with its HRESULT) and a timeout each say so. Every message ends with "Details are in the log
  in `<LocalLow>\Folio\PreviewHandler\Logs`". The message is also logged.
- **Cleanup.**
  - The Velopack before-uninstall hook deletes `PreviewHandler` (5 s budget after the cache's 10 s), then the `Folio`
    folder in LocalLow if that left it empty (`UninstallCleanup.DeletePreviewHandlerData`). The handler's own log goes
    too: it concerns only the handler being removed. The app's logs stay, as before.
  - When `shell.explorerPreview` is applied as off, the running app's follower deletes the folder in one attempt, but
    only when no `Folio.PreviewHandler.exe` is running; a live WebView2 profile is never deleted half-way. Otherwise it
    waits for the next application (next start, next settings change) or the uninstall.
  - The old `Cache\WebView2\ExplorerPreview`, if 0.0.8 ever created it, goes with `Cache` on uninstall.

### What the Low tests found (the original tests ran only at Medium)

- **The test's Medium COM client cannot reach the Low server.** COM does not give a Medium client the class object a Low
  process registered: `CoCreateInstance` returns `REGDB_E_CLASSNOTREG` (0x80040154), measured. In Explorer the activator
  is prevhost, which is Low, so the tests reproduce that instead:
  - the test process calls `CoInitializeSecurity` with `EOAC_DYNAMIC_CLOAKING`;
  - its COM thread impersonates a Low copy of its token;
  - activation and calls then carry the Low token, and the Low server answers.
- **A Low process cannot create a child of a Medium window.** `CreateWindowEx` for `FolioPreviewHandlerHost` with the
  test's Medium WPF pane as parent fails with `ERROR_ACCESS_DENIED`, measured.
  - In Explorer the owner saw Folio's own fallback text, which only that child window paints. So prevhost evidently gives
    the handler a window a Low process may parent to. That is inferred, not documented.
  - The Low tests therefore use a Low pane: `tests/Folio.PreviewHandler.TestPane`, a tiny Win32 window started at Low.
- **Measured at Low.** The handler renders with WebView2 158.0.4370.61 and the default environment options. The user data
  folder, logs and nothing else are written, all under `<dir>\locallow`.
- **The 0.0.8 failure, reproduced.** A WebView2 folder labelled Medium makes controller creation fail with
  `0x800700AA` (resource in use). The new message names that error and the log folder.

### Still unverified

- Real Explorer with the fixed handler (RELEASING.md 8.4).
- Whether prevhost's parent window behaves like the test's Low pane for DPI, focus and resizing.

## Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme

### Owner decision (q17)

With 0.0.9 (owner test t11) the preview pane was dark inside a light Explorer (Folio's `theme` setting overrode Windows'
mode), which "looks weird". The preview must follow Windows, like the Explorer window it sits in.

### Decision

- **Theme order:** Windows high contrast, then Windows' app mode (`HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\
  Personalize`, value `AppsUseLightTheme`, read only). If the value cannot be read, the preview is light.
- **Folio's `theme` setting is not an input** to `PreviewTheme` any more. Folio's own windows are unchanged: they still
  follow the setting.
- The handler still reads settings (read only) for everything else, today `largeFile.previewThresholdBytes`.
- **Test hook.** `FOLIO_TEST_APPS_USE_LIGHT_THEME` = `1` (light) or `0` (dark) stands in for Windows' app mode. It is
  honoured only when the data directory is overridden (`--data-dir`/`FOLIO_DATA_DIR`), like the other `FOLIO_TEST_*`
  hooks; any other value is ignored. High contrast still wins over it. Tests never read the owner's real mode and never
  change it.
  - The test helper passes it to the Medium launch through `ProcessStartInfo.Environment`, and to the Low launch through
    an explicit Unicode environment block given to `CreateProcessAsUser` (before, the Low process simply inherited the
    test's environment). A unit test checks the block.

### Tests changed

- Unit: the theme theory drops the setting column. New: the setting parses as Dark/Light/System, yet no `PreviewTheme`
  method takes a `ThemeMode` or `FolioSettings`; the hook is honoured only with an overridden data dir and only for `0`/`1`.
- Process: light and dark rendering (and the screenshots) are driven by the hook. New: `{ "theme": "dark" }` with Windows
  light renders light, and `{ "theme": "light" }` with Windows dark renders dark.
- Low integrity: dark comes from the hook through the environment block. The proof that the Medium-labelled settings file
  is readable at Low is now a 64 KiB `largeFile.previewThresholdBytes`: a 200 KB document gets the too-large notice, which
  the 5 MB default would not give.

### Still unverified

- Real Explorer (RELEASING.md 8.4 step 3). The preview reads the mode when a file is previewed; a pane already showing
  does not change when Windows' mode changes until another file is selected.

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

## Amendment (2026-12-21, folio-927.10): a preview whose pane is gone is ended

The idle exit counted a preview as live until Explorer called `Unload`. When Explorer or its preview host ended with a preview
open, that call never came and the process stayed for good. The idle check now ends previews whose window or pane window no longer
exists. COM releases the handler objects of a client that ended, so the usual idle exit follows. That last step was not tried
with a real Explorer.

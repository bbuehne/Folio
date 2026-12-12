# Graph Report - Folio  (2026-12-12)

## Corpus Check
- 1316 files · ~1,160,126 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 19026 nodes · 44082 edges · 887 communities (841 shown, 46 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 4120 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `145503a0`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Folio for AI agents: `folio mcp`
- SnapIntegrationTests
- compilerOptions
- Folio.Core.Tests.csproj
- .Compute
- generate-large.mjs
- devDependencies
- Folio: standing rules for agents
- ReferenceRulesTests
- 0009. Installer and updates: Velopack
- Execution plan
- SessionStoreKillPointTests
- agent-sim
- Beads
- NNNN. Title in plain words
- 0001. Record decisions as ADRs in docs/decisions
- 0002. Repository: GitHub bbuehne/Folio, private, MIT license
- 0003. Bridge, WebView2 hosting and Monaco move into M1
- 0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease)
- 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)
- 0006. Keep the fixture corpus byte-exact in git and in editors
- 0010. Velopack packId must not be "Folio"; uninstall clears only the cache
- keyboard.ts
- markdownIsolation.test.ts
- README.md
- AGENTS.md
- playwright.config.ts
- bridge
- markdown/README.md
- render/README.md
- views/README.md
- vitest.config.ts
- largefile/README.md
- ExternalChangeService
- 0011. pnpm as the package manager for Folio.Web
- 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI
- 0013. Tectonic: download a pinned release on first use, verify SHA-256
- 0014. Core owns the authoritative document; Monaco is the in-page linearization point
- 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save
- 0016. Files that do not round-trip open read-only
- 0018. One WebView2 per tab, created lazily, with a spare and suspension
- 0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core
- 0020. Separate WebView2 user data folder (not a profile) for user content
- EditorKeyboard
- 0022. Vega relative data files are read through the bridge, not CORS
- 0023. Bridge protocol: TypeScript types are the source; C# records are generated
- 0024. Bridge messages capped at 1 MiB; larger payloads are chunked
- 0025. Core owns keybindings; the page forwards app shortcuts
- 0026. Persistence: settings roaming, state and caches local, one override for tests
- 0027. Single-instance identity includes user, data dir and elevation
- 0028. Folio.Snap drives the app over the instance pipe behind --automation
- 0029. Layering is enforced by target frameworks and a reflection test
- 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range
- 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback
- bridge/protocol.ts
- .RunAsync
- Folio.Setup
- .NewIdentity
- monacoAdapter.ts
- .StartAsync
- CommandLineParserTests
- DisplayTab
- BridgeEndpoint
- InstanceServerTests
- CSharpEmitter
- TabEditor
- client.ts
- .CreateStore
- SessionCoordinator
- AtomicWriter
- FindInFilesRun
- session.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeRecords.g.cs
- EditorWebView
- .TryNormalize
- BridgeSession
- SettingsSchema
- toHast.ts
- .Create
- .OpenDocumentAsync
- SessionStore
- SnapStepTests
- preview.ts
- .LoadAsync
- DocumentTabControl
- FolioActivationWatcher
- EncodingAndLineEndingTests
- properties
- Folio.Core.Documents
- DocumentCodecTests
- .The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes
- SettingsViewModel
- Window
- CrashHandler
- RecentStore
- TabEditorTests
- mermaidPolicy.ts
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- exporter.test.ts
- DocumentDataFilesTests
- .SaveAsync
- SettingsWindow
- .Advance
- client.test.ts
- BridgeMessages
- ExternalChangeViewModel
- AppViewModel
- CommandPaletteWindow
- Folio.Core.Watching
- docId
- WebViewBridgeTransport
- richCopy.test.ts
- .Add
- JumpListTests
- .Resolve
- DocumentEncoding
- PlacementRect
- CommandTests
- SnapRunner
- dependencies
- .GetValue
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- TestEnvironment
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- PrintJobChoicesTests
- IpcMessages.cs
- harness.ts
- JumpListService
- Pipeline
- blockPolicy.ts
- AutosaveService
- decisions/README.md
- SettingsStore
- .OpenAndTabsAsync
- ChangeMonitorEngine
- .WriteSettings
- transport.ts
- .FetchTextAsync
- properties
- ContentZoomTests
- FolioLoggingTests
- FindInFilesViewModelTests
- UiStallSampler
- SettingsNavigationTests
- highlight.ts
- ForegroundWatcher
- asyncBlocks.ts
- SessionRestoreTests
- EngineHarness
- .NewDocument
- UserStyleStoreTests
- .RunMs
- .CaptureComposed
- EditorKeyboardTests
- LivePreview
- Folio.App.Wpf.WebHost
- .CaptureFrame
- vega.test.ts
- .ReadFrameAsync
- QuickOpenWindow
- Window
- SpareWebViewMeasurementTests
- AutomationHost
- WorkspaceViewModel
- properties
- renderer.ts
- PreviewHandlerUnitTests
- LowIntegrity
- TransferRef
- DiffView
- CommandRegistry
- BridgeSessionContentTests
- ExportResources
- EditorHelpersTests
- PasteImageTests
- PreviewWebView
- markdown/table.ts
- MainWindow
- .ComputeEdits
- NativeMethods
- ForwardedShortcut
- ReplaceRenameCollisionTests
- HtmlDocumentExportTests
- FolioSettings
- .SaveNew
- RecordingLoggerFactory
- .RenderPdfAsync
- properties
- .BuildAsync
- WhatChanged
- .Harness
- NativeStack
- .OpenDirtyReadOnlyAsync
- .Extract
- ShellIntegrationFollower
- FileChangeMonitor
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- CurrentUserPipe
- FolioApp
- BootstrapperTests
- .ResolveAllowedAsync
- ExternalChangeServiceTests
- DocFlushResult
- .FlushAsync
- BridgeSessionHostEditRaceTests
- required
- .Create
- Folio.UiTests
- .Serialize
- BannerScene
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- WindowViewModel
- Selection
- TextEdit
- UserControl
- FindInFilesEngineTests
- processor.ts
- gen-bridge.ts
- mermaidConfig.ts
- .Args
- properties
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- .EmbedAsync
- GlobPattern
- HostEditRebaseTests
- Program
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- WorkspaceTreeView
- WindowsRegistryAccess
- WorkspaceViewModelTests
- Folio.ViewModels.QuickOpen
- FolioMcpTools
- .Normalize
- SetupArgumentsTests
- OutlinePanel
- SelfSaveSuppressor
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- .FetchAsync
- reload.spec.ts
- Window
- .Run
- properties
- .StartAsync
- 0007. Ignore graphify-out/ except GRAPH_REPORT.md
- 0008. Markdown pipeline: unified / remark / rehype, not markdown-it
- 0017. Virtual host names under .invalid, with minimal access kinds
- 0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4
- 0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases
- 0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model
- 0040. Command-line grammar and exit codes
- 0042. Instance identity also includes the logon session; mutex scoped by options
- 0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery
- 0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed
- 0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree
- 0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8)
- 0049. doc.changed carries Monaco's change list: old ranges, one batch
- .StartAsync
- 0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file
- 0052. Settings live reload: directory watcher, debounce, hash guard
- 0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit
- 0059. Recent path identity: normalized, case-insensitive, no disk access
- 0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins
- 0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry
- 0062. View model base types: CommunityToolkit.Mvvm 8.4.2
- 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last
- 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore
- 0082. Turning hot exit off keeps existing buffers until the next clean exit
- 0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core
- 0091. Messages to a suspended page: resume first, suspend again after a quiet period
- 0101. Exit with hot exit: prompt only for unprotected tabs; the last window closing is exit
- 0102. Window placement in the WPF shell: DIPs from WPF, work areas per monitor DPI
- 0103. Session snapshots are built on the UI thread and coalesced per dispatcher turn
- 0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable
- 0112. Render-complete for automation: shell idle now, IAutomationSurface for web views
- 0120. The Monaco model is a view of Core's lines: mixed EOL, versions and non-edit events
- 0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker
- 0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host"
- 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys
- 0124. Editor page: render-complete signal, themes, settings and read-only
- 0140. Tab drag: reorder, tear off, move between windows
- 0141. A moved tab's old editor hands over its last edits before it is disposed
- 0165. Command palette in the WPF shell
- Native
- AutosaveStatusTests
- WorkspaceFileOperationsTests
- .Resolve
- NativeMethods
- IAsyncDisposable
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- PreviewHandlerObject
- 0200. LaTeX is out of the initial release
- DisplayHost
- ContentPolicy
- QuickOpenViewModelTests
- ResourceDictionary
- Folio.Snap
- BridgeSessionReopenRaceTests
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- UserCssLayer
- HtmlExportTests
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- Monaco
- PreviewHandlerProcessTests
- WorkspaceTreeLister
- .HasVisibleChild
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- .GetFileInformationByHandle
- tokenizeAbbrDefinition
- .EnumerateCore
- Folio.UiTests
- TestWorkspace
- .Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects
- DefaultViewModeTests
- Folio.Core.Bridge.Protocol
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- IDisposable
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- WorkspaceFileIndex
- BridgeSessionDiffTests
- e2e/preview.spec.ts
- QuietStartFocusTests
- HtmlViewKeys
- ScrollSync
- WorkspaceFileEnumeratorTests
- WebViewHostWindow
- properties
- .CreateKeyBindings
- package.json
- Folio.ViewModels.Shell
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- .Parse
- .Normalize
- .Snapshot
- UserControl
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- TextSearcher
- 0217. Bidirectional scroll sync and preview scroll preservation
- FindInFilesViewModel
- EditorKeyRouterTests
- UserContentTests
- QuickOpenViewModel
- helpers.ts
- FolioMcpToolsTests
- TestUiThread
- FuzzyMatcherTests
- FileChangeMonitorTests
- ChromeCheckTests
- properties
- .From
- .StartWatching
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- IFileSystemAccess
- NativeMethods
- .Dispose
- Folio.Core.Preview
- AutomationPolicyTests
- FakeDisplay
- JsonConverter
- scripts
- IWorkspaceShell
- NativeTests
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .ReadAllBytes
- HtmlPreviewView
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- csv/table.ts
- SettingCardAutomationPeer
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- vite.config.ts
- PaneWindow
- FolderWatchTests
- index.ts
- IClipboard
- TextDocument
- StaLoop
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- AppPaths
- .Register
- CopyRichTextTests
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- markdownHelpers.ts
- RemoteAddressGuard
- Folio.Core.Paths
- UiaDriver
- diff.spec.ts
- HtmlPreviewTests
- BridgeTestPage
- UiLatencyProbe
- IWorkspaceFileSystem
- DefaultAppViewModelTests
- HtmlPreviewSessionTests
- Performance
- ActivationChokePointTests
- .Create
- csv/README.md
- BridgeReceiveMemoryTests
- CrashDiagnosticsTests
- HtmlDocumentExportTests
- QuietStart
- .StartAsync
- HtmlExportFileTests
- BackgroundPrimaryLaunchTests
- RecentStoreOptions
- outlinePanel.ts
- PdfExportFileTests
- .Parse
- CommandPaletteTests
- HandlerClient
- SettingCard
- RichClipboardTests
- IFileOperation
- FakeFileSystem
- Task
- .ReadTextAsync
- IShellItem
- mdast-util-definition-list
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- DocumentChangeStateMachineTests
- .RewriteAsync
- snapshots.spec.ts
- NavigationGuard
- IDefaultAppsLauncher
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- PreviewSession
- mermaidElk.ts
- mermaidKatex.ts
- Window
- ExportCss
- PreserveSig
- navigate.ts
- EditorHostContext
- micromark-util-resolve-all
- UserContentScriptsTests
- .Run
- unified
- DisplayProtocolTests
- topojson-client
- WelcomeViewModel
- outline/extract.ts
- InstallLayoutTests
- 2. Proposed design
- LoopbackHttpServer
- IRegistryAccess
- rtf.ts
- vega-interpreter
- topojson-client.d.ts
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- UpdateCoordinator
- EditorHarness
- SchemaReader
- .A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture
- .IsLight
- DisplayEndpoint
- .ConnectAsync
- ShellRecycleBin
- InMemoryRegistry
- .ConnectAsync
- .WriteAllBytes
- vega
- BrowserFreezer
- IAutomationHandler
- SessionJson
- ShellActivation
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism
- 0324. The host confirms the page's render state before a capture
- NativeClipboard
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- 0342. Polling fallback and poll-only network and WSL paths
- FileAssociations
- AutosaveStatusViewModel
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- ProcessIntegrity
- themes.spec.ts
- .WithServerAsync
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- DefaultAppViewModel
- LauncherProcessTests
- RequestBlocker
- .Check
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- RecoveryBanner
- 0340. File change monitor: watcher, coalescer, probe, events
- .Register
- IDialogService
- GcPauseRecorder
- TestOutputLogger
- .A_first_run_shows_the_Welcome_with_every_change_off_and_Done_saves_the_choices
- 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows
- VelopackUpdateService
- InstanceIdentityTests
- SnapCommandStepTests
- .FitTo
- BackgroundPrimaryProcess
- WindowsTextScale
- .WriteSettings
- IUiDispatcher
- patch.ts
- .ParseArgs
- Breadcrumb
- PrintExportTests
- TextBlock
- UninstallCleanupTests
- ShellRecycleBinTests
- WelcomeInstallInfo
- DisplaySettingsTests
- IExternalLauncher
- 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second
- 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate
- ResourceDictionary
- RecordingTransport
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view
- Task
- .HostFor
- 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does
- FakeUpdateService
- 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle
- 0532. view.reveal selects a range: optional endLine and endColumn
- syntaxMathText.ts
- LauncherCommandLine
- UpdateFeed
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- HandlerServer
- Folio.PreviewHandler.Interop
- DefaultViewMode
- FakeTimeProvider
- 0513. Reopening the page from Core reads and folds the page's text first
- PreviewServices
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- UpdatePolicyTests
- 0521. Workspace file operations never overwrite
- 0522. Delete moves to the Recycle Bin only, through IFileOperation
- 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice
- ResetPageButton
- 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script
- 0534. View > Toggle Outline: a host command and the view.toggleOutline event
- FakeShell
- .Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file
- AutomationCaptureTests
- WindowsShellChangeNotifier
- CommandPaletteViewModel
- EditorViewState
- .Update
- ForeignPipeTests
- LinkOpenOutcome
- Build Spec: Folio, a Windows document viewer/editor
- FakeReporter
- nint
- 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP
- ShellKeyMap
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- .Main
- DisplayScale
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- mdast-util-from-markdown
- FindInFilesMatchViewModel
- IEditorPageLink
- property-information
- remark-frontmatter
- KnownFolders
- ChromeGuardTests
- .MakeNonActivating
- Folio.Core.Settings
- unist-util-visit
- DocumentFolderFilesTests
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- 0611. Print the export document in a hidden, locked-down WebView2
- src/main.ts
- required
- Reset
- 0540. Quick Open scoring: subsequence match, best alignment, filename over folder
- 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel
- DocumentObserver
- M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)
- Self-contained HTML export (folio-u6y.2)
- 6. Bridge v1 protocol
- Progress
- DefaultAppBannerTests
- .Post
- Host
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0321. Playwright snapshot tests over the fixtures
- 0390. Raw HTML with an author background and no colour gets a contrasting text colour
- 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view
- .render
- DialogService
- M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)
- 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme
- Decision
- WaitTracker
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- styleContrast.ts
- 0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- Folio.slnx
- 0216. Interim preview link and image policy until sanitization and remote content land
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size
- editorRoundTrip.test.ts
- 0523. Live tree updates: one folder watch per workspace, routed by root
- 0508. The folders Find in Files skips stay a constant for now (no settings key)
- 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB
- PageList
- Releasing Folio
- 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text
- UserControl
- .Post
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- .SeedAsync
- .RunAsync
- Explorer preview pane (folio-4x5.4)
- 0182. Prune the recent list after first paint, on the thread pool
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- Folio user guide
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- 0804. HTML files above the preview limit open in the raw view
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- DisplayProtocol
- 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- Folio
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- PrintSettingsTests
- htmlDocumentExport.spec.ts
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- Folio.PreviewHandler.Tests.Infrastructure
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- 0332. The map scope allowlist
- 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- WindowsAssociationQuery
- 0712. MCP tool schemas and error shapes
- DefaultAppBanner
- Background primary never takes focus (folio-cat)
- Print and PDF of HTML documents (folio-hgo)
- definitions
- M8 Hardening  (status: in progress; sections below are per task)
- .Decode
- Program
- 0720. Per-user file associations and "Open with Folio": registered, never made the default
- 0721. Associations and the PATH entry point into `current\`, Velopack's stable location
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- 0510. Host edits converge on the page and rebase past a racing keystroke
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures
- TestApp
- 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1
- UpdateAvailability
- 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH
- 0801. Performance budgets for v1 and how they are measured
- 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings
- ReleaseConfigurationTests
- Folio.Snap.csproj
- Folio.ViewModels.csproj
- 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks
- 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper
- 0702. Update checks: on request, opt-in at startup, never in test or automation runs
- 0703. Updates are applied only after the exit flow; never at startup, never a forced restart
- 0704. Releases are unsigned for now; how code signing plugs in
- 0705. Releases: manual workflow, draft first, SemVer from the workflow input
- 0706. The updater and the future preview handler
- Folio.Core.csproj
- compose_art.py
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- 0723. Registry writes go through a seam; tests never reach the real hive
- 0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary
- M7 Windows integration and installer  (status: gate passed, tag m7, 2026-12-11; sections below the gate entry are per task)
- FakeWindowManager
- 0808. Settings window: pages, search, Changed filter and reset to default
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- Export to PDF and Print (folio-u6y.1)
- .PdfFillColours
- render
- 0323. Snapshots neutralize charts with relative data (temporary)
- Folio.UiTests.csproj
- File associations (folio-4x5.2)
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)
- 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped
- LargeDocumentTests
- 5. Features (v1)
- 0714. Display commands never take the foreground
- Folio.App.Wpf.csproj
- 0292. What a document may configure in Mermaid
- 0132. Every save first flushes the page and checks the LF hash
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting
- ChoiceGroupPanel
- NarrowSearchBox
- 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page
- 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes
- Velopack packaging (folio-4x5.1)
- 0512. Inventory of host edits and how each meets a racing keystroke
- mdast-util-to-hast
- Folio.PreviewHandler.Tests.csproj
- Find in Files UI stall (folio-00c)
- IpcException
- 0355. Changed lines from the applied ranges; rendered blocks marked by source-line intersection after the render of that version
- 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user
- Fixture
- Gesture
- IShellItem
- UserContentFiles
- plates/README.md
- Form
- .Ten_thousand_matches_stream_into_the_shown_panel_without_blocking_the_UI_thread
- 0221. Line-ending conversion and the page's model EOL
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- .Map
- .Picture
- 0360. The change banner and the tab marker
- Pre-install confirm screen (folio-4x5.13)
- Description
- 0542. Quick Open without a folder: recent files and Open Folder
- 0543. Quick Open command, shortcut and window
- UserControl
- Header
- 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page
- 0713. Render report: a `render.report` bridge request read from the preview DOM
- katex
- RegionAutomationPeer
- Knob
- Root
- vfile
- github-slugger
- PART_ContentHost
- Folio.Setup.Tests
- .Format
- 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted
- 0235. Content policy bridge messages and the page's typed `request()`
- IFolioDisplay
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- 0379. Folio.Snap rejects a capture that has no WPF chrome
- folio on PATH (folio-4x5.3)
- ContentScroll
- FakeQuery
- NavColumn
- hast-util-from-html
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request
- .Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts
- Fixture
- First-run Welcome and opt-in PATH (folio-4x5.12)
- Workspace folder tree (folio-y2u.1)
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- .QueryScheduling
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0322. Snapshot baselines are compared in CI with a tolerance
- UserContentLockdown
- WindowCapture
- PathPolicy
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- CommandPaletteFilter
- SuspensionTests
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- BridgeGenTests
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- 0320. Render-complete waits for the images of the render
- 0341. Self-save suppression: registration before the write, no time window after it
- ThemeCustomCssPayload
- 0283. Task toggle tests: what is covered where
- 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates
- 0805. The HTML view's live reload pauses above the preview limit
- .ShellRenderedAsync
- 0807. Large preview patches run in time slices; a first render shows its top while the rest is built
- .Create
- .IsInMenu
- WelcomeWindow
- BridgeEnums.g.cs
- Type
- Utf8JsonReader
- Utf8JsonWriter
- 0253. Table view: scroll sync by source line, off while sorted
- 0281. A task toggle is one Monaco edit, verified against the buffer
- 0612. Print and PDF scope: Markdown only for 1.0 work so far
- DiffKind
- EolKind
- ErrorSource
- Surface
- ViewMode
- AutomationProtocol
- 4. Document model and ownership
- enum
- .Configure
- JsonSerializerOptions
- DiffCloseReason
- LogLevel
- Milestone
- PageKind
- RenderReportState
- .TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched
- M3 External change detection  (status: gate passed, tag m3, 2026-12-10)
- Copy rendered selection as rich text (folio-u6y.3)
- ImageAssets
- IpcProtocol
- FakeSurface
- .Index
- Make Folio the default (folio-4x5.14)
- DelegateCommand
- BannerPeer
- BridgeException
- CountingTransport
- ConnectedPair
- .The_limit_is_formatted_like_the_markdown_preview_notice
- mdast-util-math
- micromark-util-character
- micromark-util-symbol
- remark-gfm
- shiki

## God Nodes (most connected - your core abstractions)
1. `Window` - 243 edges
2. `DocumentTabViewModel` - 168 edges
3. `BridgeSession` - 130 edges
4. `AppViewModel` - 116 edges
5. `TextDocument` - 114 edges
6. `Folio.Core.Documents` - 99 edges
7. `HtmlPreviewView` - 98 edges
8. `Folio.ViewModels.Shell` - 85 edges
9. `Folio.Core.Settings` - 84 edges
10. `LivePreview` - 83 edges

## Surprising Connections (you probably didn't know these)
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `FakeSurface` --implements--> `IAutomationSurface`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/AutomationCaptureTests.cs → src/Folio.App.Wpf/Automation/AutomationSurfaces.cs
- `FakeFolderChangeSource` --references--> `Root`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/WorkspaceViewModelTests.cs → src/Folio.App.Wpf/Settings/SettingsWindow.xaml
- `FakeDialogs` --references--> `Title`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/TestSupport.cs → src/Folio.App.Wpf/Themes/SettingsControls.xaml
- `TestEnvironment` --references--> `AppWebEnvironment`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/Infrastructure/WebHostHarness.cs → src/Folio.App.Wpf/WebHost/AppWebEnvironment.cs

## Import Cycles
- None detected.

## Communities (887 total, 46 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.08
Nodes (24): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+16 more)

### Community 2 - "Folio for AI agents: `folio mcp`"
Cohesion: 0.12
Nodes (13): 0710. Built-in MCP server: `folio mcp` on stdio, official C# SDK, logic in Core, Consequences, Context, Decision, 0715. `screenshot` and `wait_for_close` tools deferred, Consequences, Context, Decision (+5 more)

### Community 3 - "SnapIntegrationTests"
Cohesion: 0.08
Nodes (21): ExitCode, ImageStats, CancellationToken, Dictionary, Fact, JsonElement, McpClient, Task (+13 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 5 - "Folio.Core.Tests.csproj"
Cohesion: 0.18
Nodes (8): Microsoft.Extensions.TimeProvider.Testing, net10.0, Microsoft.NET.Sdk, net10.0, xunit.v3.mtp-v2, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk

### Community 6 - ".Compute"
Cohesion: 0.17
Nodes (10): Folio.Core.Tests, CancellationToken, ReadOnlySpan, Stream, Task, ContentHash, Fact, string (+2 more)

### Community 7 - "generate-large.mjs"
Cohesion: 0.13
Nodes (18): assertOutsideFixtures(), EXT, FIXTURES_DIR, generate(), HERE, isInside(), KINDS, main() (+10 more)

### Community 8 - "devDependencies"
Cohesion: 0.06
Nodes (35): ajv, eslint, @eslint/js, globals, happy-dom, jsdom, micromark-util-types, @playwright/test (+27 more)

### Community 9 - "Folio: standing rules for agents"
Cohesion: 0.12
Nodes (16): Agent Context Profiles, Beads (bd 1.2.2), Beads Issue Tracker, Build and test, Commits, File preservation (SPEC 5.3, 9.9), Folio: standing rules for agents, Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes) (+8 more)

### Community 10 - "ReferenceRulesTests"
Cohesion: 0.20
Nodes (6): Assembly, Folio.Architecture.Tests, ArchitectureRules, Fact, string, ReferenceRulesTests

### Community 11 - "0009. Installer and updates: Velopack"
Cohesion: 0.29
Nodes (6): 0009. Installer and updates: Velopack, Alternatives considered, Consequences, Context, Decision, References

### Community 12 - "Execution plan"
Cohesion: 0.22
Nodes (8): 1. Beads layout, 2. Graphify, 3. Who does what (subagent model policy), 4. Parallelism, 5. Subagent brief template, 6. Gates, 7. Known risks to watch, Execution plan

### Community 13 - "SessionStoreKillPointTests"
Cohesion: 0.11
Nodes (24): AsyncLocal, Expect, Scenario, SessionRestoreResult, CancellationToken, Dictionary, Fact, InlineData (+16 more)

### Community 14 - "agent-sim"
Cohesion: 0.22
Nodes (8): agent-sim, Content mutations (`--mutation`), Output, Safety, Save patterns (`--pattern`), Tests, Timing, Windows behaviour (observed, Windows 11, Node 24)

### Community 15 - "Beads"
Cohesion: 0.29
Nodes (6): Beads, Core CLI Workflow, First Step, Preferred Route, Rules, What Belongs In Beads

### Community 16 - "NNNN. Title in plain words"
Cohesion: 0.29
Nodes (6): Alternatives considered, Consequences, Context, Decision, NNNN. Title in plain words, References

### Community 17 - "0001. Record decisions as ADRs in docs/decisions"
Cohesion: 0.29
Nodes (6): 0001. Record decisions as ADRs in docs/decisions, Alternatives considered, Consequences, Context, Decision, References

### Community 18 - "0002. Repository: GitHub bbuehne/Folio, private, MIT license"
Cohesion: 0.29
Nodes (6): 0002. Repository: GitHub bbuehne/Folio, private, MIT license, Alternatives considered, Consequences, Context, Decision, References

### Community 19 - "0003. Bridge, WebView2 hosting and Monaco move into M1"
Cohesion: 0.29
Nodes (6): 0003. Bridge, WebView2 hosting and Monaco move into M1, Alternatives considered, Consequences, Context, Decision, References

### Community 20 - "0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease)"
Cohesion: 0.29
Nodes (6): 0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease), Alternatives considered, Consequences, Context, Decision, References

### Community 21 - "0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)"
Cohesion: 0.29
Nodes (6): 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet), Alternatives considered, Consequences, Context, Decision, References

### Community 22 - "0006. Keep the fixture corpus byte-exact in git and in editors"
Cohesion: 0.29
Nodes (6): 0006. Keep the fixture corpus byte-exact in git and in editors, Alternatives considered, Consequences, Context, Decision, References

### Community 23 - "0010. Velopack packId must not be "Folio"; uninstall clears only the cache"
Cohesion: 0.29
Nodes (6): 0010. Velopack packId must not be "Folio"; uninstall clears only the cache, Alternatives considered, Consequences, Context, Decision, References

### Community 24 - "keyboard.ts"
Cohesion: 0.11
Nodes (23): ForwardedShortcut, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike, MODIFIER_CODES (+15 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "README.md"
Cohesion: 0.20
Nodes (4): Artwork, Development and test only (not shipped), License rule, Third-Party Notices

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "ExternalChangeService"
Cohesion: 0.14
Nodes (11): ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func, HashSet, ILogger (+3 more)

### Community 38 - "0011. pnpm as the package manager for Folio.Web"
Cohesion: 0.29
Nodes (6): 0011. pnpm as the package manager for Folio.Web, Alternatives considered, Consequences, Context, Decision, References

### Community 39 - "0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI"
Cohesion: 0.29
Nodes (6): 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI, Alternatives considered, Consequences, Context, Decision, References

### Community 40 - "0013. Tectonic: download a pinned release on first use, verify SHA-256"
Cohesion: 0.29
Nodes (6): 0013. Tectonic: download a pinned release on first use, verify SHA-256, Alternatives considered, Consequences, Context, Decision, References

### Community 41 - "0014. Core owns the authoritative document; Monaco is the in-page linearization point"
Cohesion: 0.29
Nodes (6): 0014. Core owns the authoritative document; Monaco is the in-page linearization point, Alternatives considered, Consequences, Context, Decision, References

### Community 42 - "0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save"
Cohesion: 0.29
Nodes (6): 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save, Alternatives considered, Consequences, Context, Decision, References

### Community 43 - "0016. Files that do not round-trip open read-only"
Cohesion: 0.29
Nodes (6): 0016. Files that do not round-trip open read-only, Alternatives considered, Consequences, Context, Decision, References

### Community 44 - "0018. One WebView2 per tab, created lazily, with a spare and suspension"
Cohesion: 0.14
Nodes (13): 0018. One WebView2 per tab, created lazily, with a spare and suspension, Alternatives considered, Amendment 2026-12-09 (folio-6oh): creation no longer waits on the UI thread, Amendment 2026-12-10 (folio-72m.27): the spare is measured and built, Consequences, Context, Decision, Decision (+5 more)

### Community 45 - "0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core"
Cohesion: 0.25
Nodes (7): 0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core, Alternatives considered, Amendment 2026-12-10 (folio-72m.10, Gate M1): recreate was chosen, reparenting was not tried, Consequences, Context, Decision, References

### Community 46 - "0020. Separate WebView2 user data folder (not a profile) for user content"
Cohesion: 0.29
Nodes (6): 0020. Separate WebView2 user data folder (not a profile) for user content, Alternatives considered, Consequences, Context, Decision, References

### Community 47 - "EditorKeyboard"
Cohesion: 0.10
Nodes (11): ItemCollection, bool, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, KeyEventArgs, MenuItem (+3 more)

### Community 48 - "0022. Vega relative data files are read through the bridge, not CORS"
Cohesion: 0.29
Nodes (6): 0022. Vega relative data files are read through the bridge, not CORS, Alternatives considered, Consequences, Context, Decision, References

### Community 49 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 50 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 51 - "0025. Core owns keybindings; the page forwards app shortcuts"
Cohesion: 0.29
Nodes (6): 0025. Core owns keybindings; the page forwards app shortcuts, Alternatives considered, Consequences, Context, Decision, References

### Community 52 - "0026. Persistence: settings roaming, state and caches local, one override for tests"
Cohesion: 0.29
Nodes (6): 0026. Persistence: settings roaming, state and caches local, one override for tests, Alternatives considered, Consequences, Context, Decision, References

### Community 53 - "0027. Single-instance identity includes user, data dir and elevation"
Cohesion: 0.29
Nodes (6): 0027. Single-instance identity includes user, data dir and elevation, Alternatives considered, Consequences, Context, Decision, References

### Community 54 - "0028. Folio.Snap drives the app over the instance pipe behind --automation"
Cohesion: 0.29
Nodes (6): 0028. Folio.Snap drives the app over the instance pipe behind --automation, Alternatives considered, Consequences, Context, Decision, References

### Community 55 - "0029. Layering is enforced by target frameworks and a reflection test"
Cohesion: 0.29
Nodes (6): 0029. Layering is enforced by target frameworks and a reflection test, Alternatives considered, Consequences, Context, Decision, References

### Community 56 - "0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range"
Cohesion: 0.29
Nodes (6): 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range, Alternatives considered, Consequences, Context, Decision, References

### Community 57 - "0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback"
Cohesion: 0.25
Nodes (7): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Amendment 2026-12-10 (folio-53e), Consequences, Context, Decision, References

### Community 58 - "bridge/protocol.ts"
Cohesion: 0.03
Nodes (79): ADR-0024, ADR-0244, ADR-0407, ApplyEditsReason, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload, ContentPolicyPayload (+71 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (9): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+1 more)

### Community 60 - "Folio.Setup"
Cohesion: 0.08
Nodes (15): Folio.Setup, Answer, IConfirmation, IReporter, ISetupRunner, bool, IReadOnlyList, STAThread (+7 more)

### Community 61 - ".NewIdentity"
Cohesion: 0.06
Nodes (27): ConnectedPair, GenericAce, MandatoryLabel, PipeSecurity, CancellationToken, Func, NamedPipeClientStream, NamedPipeServerStream (+19 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (41): ADR-0124, MonacoContentChange, EolKind, Selection, TextEdit, TextRange, ThemeInfo, ThemeMode (+33 more)

### Community 63 - ".StartAsync"
Cohesion: 0.08
Nodes (27): HungProcess, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim, TaskCompletionSource (+19 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.11
Nodes (5): Fact, InlineData, string, Theory, CommandLineParserTests

### Community 65 - "DisplayTab"
Cohesion: 0.20
Nodes (13): CancellationToken, IReadOnlyList, JsonTypeInfo, Task, TimeSpan, DisplayClient, DisplayTab, CancellationToken (+5 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (35): IncomingPayload, PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel (+27 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (24): InProcessPrimary, Payload, ValueTask, CancellationToken, Fact, Task, ConnectOrStartPrimaryTests, InProcessPrimary (+16 more)

### Community 68 - "CSharpEmitter"
Cohesion: 0.14
Nodes (15): Folio.BridgeGen, HashSet, IReadOnlyDictionary, IReadOnlyList, string, StringBuilder, CSharpEmitter, ConstantDef (+7 more)

### Community 69 - "TabEditor"
Cohesion: 0.04
Nodes (46): Adopted, ColumnDefinition, Created, Grid, SpareEditor, EditorHostPanel, bool, Dictionary (+38 more)

### Community 70 - "client.ts"
Cohesion: 0.04
Nodes (69): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+61 more)

### Community 71 - ".CreateStore"
Cohesion: 0.21
Nodes (9): Session, Buffer, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+1 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.05
Nodes (32): Document, Dispatcher, ILogger, string, Task, TimeSpan, ShellSession, RecoveredBuffer (+24 more)

### Community 73 - "AtomicWriter"
Cohesion: 0.21
Nodes (11): CancellationToken, Exception, FileStream, int, List, ReadOnlySpan, AtomicWriter, DocumentSaveException (+3 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (27): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, List, Lock (+19 more)

### Community 75 - "session.ts"
Cohesion: 0.04
Nodes (54): ADR-0050, ADR-0122, ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocFlushResult, DocGetTextResult (+46 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.05
Nodes (35): DateOnly, FileInfo, ILoggerProvider, LoggerFactory, ILoggerFactory, IReadOnlyList, LogLevel, Task (+27 more)

### Community 77 - "editing.ts"
Cohesion: 0.11
Nodes (31): Anchor, assemble(), carries(), comparePos(), DraftEdit, endOfText(), Group, isPasteableUrl() (+23 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.15
Nodes (11): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+3 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.16
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.10
Nodes (14): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+6 more)

### Community 81 - "BridgeRecords.g.cs"
Cohesion: 0.05
Nodes (39): PageMessagesBefore, Policy, IReadOnlyList, BridgeTextEdits, IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, ContentPolicy (+31 more)

### Community 82 - "EditorWebView"
Cohesion: 0.04
Nodes (44): Decorator, Uri, CoreWebView2Environment, Dispatcher, Func, Lock, string, Task (+36 more)

### Community 83 - ".TryNormalize"
Cohesion: 0.22
Nodes (7): char, HashSet, DisplayPaths, Fact, InlineData, Theory, DisplayPathsTests

### Community 84 - "BridgeSession"
Cohesion: 0.04
Nodes (48): CorePush, EditorActionEventArgs, OutlineToggleEventArgs, Page, PageEdit, ClipboardPasteImagePayload, ClipboardPasteImageResult, ContentRequestRemotePayload (+40 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (21): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+13 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.11
Nodes (12): CancellationToken, Task, OpenDocumentResult, Fact, Task, DisplayOpenActivationTests, DocumentTabViewModel, Fact (+4 more)

### Community 89 - "SessionStore"
Cohesion: 0.06
Nodes (46): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, Action, bool, CancellationToken, ConditionalWeakTable (+38 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.12
Nodes (11): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair (+3 more)

### Community 91 - "preview.ts"
Cohesion: 0.03
Nodes (89): RenderCompletedPayload, RenderReportProblem, TaskToggleOutcome, TaskToggleRequest, AsyncBlockCounts, DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled() (+81 more)

### Community 92 - ".LoadAsync"
Cohesion: 0.07
Nodes (24): EncodingFitReport, Task, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests (+16 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.05
Nodes (41): Adorner, DpiScale, DrawingContext, MouseEventArgs, bool, DependencyObject, DependencyProperty, double (+33 more)

### Community 94 - "FolioActivationWatcher"
Cohesion: 0.09
Nodes (20): GuiThreadInfo, LastInputInfo, bool, DateTime, Dictionary, HashSet, int, LibraryImport (+12 more)

### Community 95 - "EncodingAndLineEndingTests"
Cohesion: 0.15
Nodes (9): Id, Label, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task (+1 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "Folio.Core.Documents"
Cohesion: 0.08
Nodes (8): Folio.Core.Tests.Session, Folio.ViewModels.Tests, Folio.ViewModels.Session, Folio.ViewModels.Autosave, Folio.Core.Session, Folio.ViewModels.Documents, Folio.Core.Documents, OpenStatus

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (7): ReadOnlyMemory, EncodedDocument, Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 99 - ".The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes"
Cohesion: 0.45
Nodes (5): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests

### Community 100 - "SettingsViewModel"
Cohesion: 0.05
Nodes (38): NumericParse, ObservableObject, bool, Dictionary, Func, IAsyncRelayCommand, int, IReadOnlyList (+30 more)

### Community 101 - "Window"
Cohesion: 0.01
Nodes (225): AllowRemoteContent, AskToMakeDefault, AutoReloadWhenClean, AutosaveDelayError, AutosaveDelayText, AutosaveEnabled, CanOpenSettingsFolder, CanOpenStylesheet (+217 more)

### Community 102 - "CrashHandler"
Cohesion: 0.07
Nodes (21): DispatcherUnhandledExceptionEventArgs, DateTimeOffset, Exception, Func, ILogger, int, string, TimeSpan (+13 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (18): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+10 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.15
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Fact, IEnumerable, ITestOutputHelper, string (+7 more)

### Community 105 - "mermaidPolicy.ts"
Cohesion: 0.04
Nodes (60): scopedStyleText(), dedupeGanttAxisTicks(), ADR-0391, Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID (+52 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.13
Nodes (13): ChoiceOption, ChoiceRequest, ConfirmRequest, OpenFileRequest, UnsavedChangesChoice, UnsavedDocument, IReadOnlyList, Task (+5 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.15
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.04
Nodes (41): ReadOnlySpan, WordCounter, DocumentTabViewModel, bool, CancellationToken, Column, Exception, Func (+33 more)

### Community 109 - "exporter.test.ts"
Cohesion: 0.06
Nodes (49): ExportHtmlResult, blobToDataUrl(), buildStylesheet(), escapeStyleText(), ExportStyles, externalUrls(), inlineFonts(), isDataUrl() (+41 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.16
Nodes (10): CancellationToken, Task, DocumentFile, SaveResult, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform (+2 more)

### Community 112 - "SettingsWindow"
Cohesion: 0.07
Nodes (18): double, SettingsLayout, DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TextBox (+10 more)

### Community 113 - ".Advance"
Cohesion: 0.22
Nodes (11): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+3 more)

### Community 114 - "client.test.ts"
Cohesion: 0.06
Nodes (38): DiagnosticLevel, fromMonacoChanges(), MonacoRange, ADR-0049, TransferChunk, TransferRef, isHigh(), isLow() (+30 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.04
Nodes (55): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+47 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.09
Nodes (17): RelayCommand, ExternalChangeActions, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand (+9 more)

### Community 117 - "AppViewModel"
Cohesion: 0.03
Nodes (59): AutomationHost, DisplayHost, SettingsWindowInfo, CommandPaletteWindowPresenter, bool, CancellationToken, DispatcherTimer, ILogger (+51 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.08
Nodes (24): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+16 more)

### Community 119 - "Folio.Core.Watching"
Cohesion: 0.06
Nodes (16): Folio.Core.Tests.Changes, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Search, Folio.ViewModels.Workspace, Folio.Core.Tests.Documents, Folio.Core.Workspace, Folio.Core.Changes (+8 more)

### Community 120 - "docId"
Cohesion: 0.05
Nodes (43): docId, headingIndex, line, state, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewRevealPreviewPayload (+35 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.11
Nodes (19): Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func (+11 more)

### Community 122 - "richCopy.test.ts"
Cohesion: 0.03
Nodes (97): ClipboardRichSelectionResult, ContentPolicy, ExportImage, RichClipboardImage, CleanedSelection, cleanSelection(), CODE_FONT_CLASSES, codeTokenStyle() (+89 more)

### Community 123 - ".Add"
Cohesion: 0.10
Nodes (20): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+12 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.08
Nodes (25): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+17 more)

### Community 127 - "PlacementRect"
Cohesion: 0.08
Nodes (24): Left, MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect (+16 more)

### Community 128 - "CommandTests"
Cohesion: 0.14
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.16
Nodes (16): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+8 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (33): dompurify, gemoji, hast-util-sanitize, hast-util-to-html, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-extension-math (+25 more)

### Community 131 - ".GetValue"
Cohesion: 0.27
Nodes (3): Fact, string, FileAssociationsTests

### Community 132 - "SpareEditorTests"
Cohesion: 0.19
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.06
Nodes (25): PreviewHeadingRevealEventArgs, Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, bool (+17 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "TestEnvironment"
Cohesion: 0.08
Nodes (11): Fact, Task, EditorWebViewTests, TestEnvironment, Fact, int, Task, MemoryTests (+3 more)

### Community 136 - "NativeMethods"
Cohesion: 0.15
Nodes (12): int, LibraryImport, long, MarshalAs, nint, uint, NativeMethods, NativePoint (+4 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.16
Nodes (7): Fact, JsonNode, JsonTypeInfo, MemberData, Theory, TheoryData, BridgeContractTests

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.13
Nodes (19): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, List, string, TimeProvider (+11 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - "IpcMessages.cs"
Cohesion: 0.06
Nodes (41): AutomationId, CommandId, AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, Timeout (+33 more)

### Community 142 - "harness.ts"
Cohesion: 0.01
Nodes (136): ADR-0017, ADR-0090, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload, DocOpenPayload, HelloResult (+128 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "Pipeline"
Cohesion: 0.17
Nodes (9): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, List, TimeSpan, ChangePipelineTests (+1 more)

### Community 145 - "blockPolicy.ts"
Cohesion: 0.03
Nodes (84): RFC-7946, BLOCK_KINDS, CODE_PROPERTIES, codeDeclaration(), MATH_COLOR_PROPERTIES, MATH_KEYWORD_PROPERTIES, MATH_LENGTH_PROPERTIES, mathDeclaration() (+76 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (83): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision, 0222. Status bar: word count, render status and clickable items (+75 more)

### Community 148 - "SettingsStore"
Cohesion: 0.12
Nodes (18): FileRead, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList, JsonObject (+10 more)

### Community 149 - ".OpenAndTabsAsync"
Cohesion: 0.07
Nodes (33): Folio.Perf, DateTimeOffset, IReadOnlyDictionary, IReadOnlyList, List, Process, Regex, string (+25 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (26): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+18 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.11
Nodes (9): Fact, SettingsResetTests, Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir, Fact (+1 more)

### Community 152 - "transport.ts"
Cohesion: 0.15
Nodes (9): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, WebView2Transport (+1 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.10
Nodes (18): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, RemoteDataFetcher (+10 more)

### Community 154 - "properties"
Cohesion: 0.08
Nodes (28): description, type, properties, properties, description, $ref, type, $ref (+20 more)

### Community 155 - "ContentZoomTests"
Cohesion: 0.17
Nodes (4): DocumentTabViewModel, Fact, Task, ContentZoomTests

### Community 156 - "FolioLoggingTests"
Cohesion: 0.23
Nodes (5): LogPrivacy, Fact, string, Task, FolioLoggingTests

### Community 157 - "FindInFilesViewModelTests"
Cohesion: 0.18
Nodes (11): CountingDispatcher, FakeHost, CancellationToken, DocumentTabViewModel, Fact, Func, Task, TimeProvider (+3 more)

### Community 158 - "UiStallSampler"
Cohesion: 0.11
Nodes (17): Stall, bool, byte, Dictionary, DllImport, double, Func, int (+9 more)

### Community 159 - "SettingsNavigationTests"
Cohesion: 0.16
Nodes (6): Fact, Func, InlineData, Task, Theory, SettingsNavigationTests

### Community 160 - "highlight.ts"
Cohesion: 0.03
Nodes (7): ADR-0265, ALIASES, HIGHLIGHT_MAX_LINE, LANGUAGES, Loader, THEMES, ADR-0264

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "asyncBlocks.ts"
Cohesion: 0.04
Nodes (59): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+51 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.24
Nodes (8): Seed, AutomationElement, CancellationToken, Fact, Task, Window, Seed, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (20): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+12 more)

### Community 165 - ".NewDocument"
Cohesion: 0.08
Nodes (12): Expect, Fact, InlineData, Task, Theory, AppViewModelTests, CancellationToken, Fact (+4 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - ".RunMs"
Cohesion: 0.14
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - ".CaptureComposed"
Cohesion: 0.11
Nodes (17): BitmapSource, Image, List, Surface, Window, BitmapSource, bool, CancellationToken (+9 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.26
Nodes (5): Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - "LivePreview"
Cohesion: 0.08
Nodes (13): show(), connectHost(), revealLinkFragment(), LivePreview, Anchor, buildScrollMap(), interpolate(), lineForY() (+5 more)

### Community 171 - "Folio.App.Wpf.WebHost"
Cohesion: 0.08
Nodes (9): Folio.App.Wpf.Tests, Folio.ViewModels.Search, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure (+1 more)

### Community 172 - ".CaptureFrame"
Cohesion: 0.20
Nodes (10): NativePoint, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint (+2 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (88): ADR-0301, vegaBlocks, createDataReader(), DataReader, purifyInPlace(), purifyScope(), ChartBackend, elementsNamed() (+80 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.07
Nodes (25): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+17 more)

### Community 176 - "Window"
Cohesion: 0.03
Nodes (84): App.DefaultApp, App.RecoveryNotice, App.Theme, Children, CloseTab, DataContext.CloseTab, DataContext.Window.AutosaveStatus, DataContext.Window.ShowsWorkspaceTree (+76 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.17
Nodes (13): Private, Sample, Action, Count, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.24
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.08
Nodes (25): Entries, Error, bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel (+17 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "renderer.ts"
Cohesion: 0.04
Nodes (58): ADR-0216, BLOCK_ATTRIBUTE, KATEX_CLASSES, attributeOf(), Block, blockKey(), convert(), cyrb53() (+50 more)

### Community 182 - "PreviewHandlerUnitTests"
Cohesion: 0.14
Nodes (7): string, PreviewTheme, Fact, InlineData, long, Theory, PreviewHandlerUnitTests

### Community 183 - "LowIntegrity"
Cohesion: 0.13
Nodes (13): DllImport, int, IReadOnlyDictionary, IReadOnlyList, nint, Process, string, uint (+5 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "DiffView"
Cohesion: 0.07
Nodes (29): ADR-0354, DiffCloseReason, DiffKind, DiffOpenPayload, DiffOpenResult, DiffStatePayload, hunkAtLine(), hunkCaption() (+21 more)

### Community 186 - "CommandRegistry"
Cohesion: 0.07
Nodes (25): FolioCommand, CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult (+17 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.15
Nodes (13): RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, List, Path, RecordingLauncher (+5 more)

### Community 188 - "ExportResources"
Cohesion: 0.08
Nodes (32): Charset, IDocument, IElement, INode, CancellationToken, Css, Dictionary, HashSet (+24 more)

### Community 189 - "EditorHelpersTests"
Cohesion: 0.16
Nodes (9): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Fact, InlineData, Theory (+1 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "PreviewWebView"
Cohesion: 0.09
Nodes (16): CoreWebView2WebResourceResponse, B, G, R, bool, CancellationToken, Color, CoreWebView2Controller (+8 more)

### Community 192 - "markdown/table.ts"
Cohesion: 0.16
Nodes (27): SelectionLike, Alignment, alignmentOf(), cellSpans(), delimiterCell(), displayWidth(), findTable(), formatRows() (+19 more)

### Community 193 - "MainWindow"
Cohesion: 0.09
Nodes (12): CancelEventArgs, GridLength, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, RoutedEventArgs (+4 more)

### Community 194 - ".ComputeEdits"
Cohesion: 0.12
Nodes (14): A, Hunk, B, Dictionary, int, IReadOnlyList, List, Hunk (+6 more)

### Community 195 - "NativeMethods"
Cohesion: 0.14
Nodes (16): char, int, IReadOnlyList, LibraryImport, MarshalAs, nint, uint, UnmanagedCallersOnly (+8 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - "ReplaceRenameCollisionTests"
Cohesion: 0.18
Nodes (13): Blocked, Elapsed, Ops, Renames, Action, CancellationToken, InlineData, int (+5 more)

### Community 198 - "HtmlDocumentExportTests"
Cohesion: 0.19
Nodes (11): byte, CancellationToken, Fact, Func, IHtmlDocument, InlineData, List, string (+3 more)

### Community 199 - "FolioSettings"
Cohesion: 0.10
Nodes (28): double, int, long, AutosaveSettings, DisplaySettings, EditorSettings, FileAssociationSettings, FolioSettings (+20 more)

### Community 200 - ".SaveNew"
Cohesion: 0.26
Nodes (7): DateTimeOffset, ReadOnlySpan, SavedAsset, byte, DateTimeOffset, Fact, ImageAssetsTests

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - ".RenderPdfAsync"
Cohesion: 0.14
Nodes (16): CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, SemaphoreSlim, Task, TimeSpan, WebViewDocumentPrinter (+8 more)

### Community 203 - "properties"
Cohesion: 0.07
Nodes (29): edits, highlight, keepScroll, reason, $ref, items, DocApplyEditsPayload, description (+21 more)

### Community 204 - ".BuildAsync"
Cohesion: 0.09
Nodes (21): ImageSource, Bytes, CancellationToken, Dictionary, End, GeneratedRegex, int, long (+13 more)

### Community 205 - "WhatChanged"
Cohesion: 0.11
Nodes (8): HostChangeListener, ReloadInfo, ADR-0352, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup, ADR-0352

### Community 206 - ".Harness"
Cohesion: 0.13
Nodes (12): Run, Action, Func, LaunchFailure, Action, Fact, InlineData, List (+4 more)

### Community 207 - "NativeStack"
Cohesion: 0.21
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 208 - ".OpenDirtyReadOnlyAsync"
Cohesion: 0.41
Nodes (5): DocumentTabViewModel, Fact, Task, WindowViewModel, ReadOnlySaveTests

### Community 209 - ".Extract"
Cohesion: 0.12
Nodes (15): Exception, DocumentEncodingException, FileStream, Stream, string, EmbeddedPayload, ExtractedSetup, IPayloadSource (+7 more)

### Community 210 - "ShellIntegrationFollower"
Cohesion: 0.12
Nodes (11): ILogger, ShellIntegrationStartup, Action, bool, Func, ILogger, object, ShellIntegrationFollower (+3 more)

### Community 211 - "FileChangeMonitor"
Cohesion: 0.09
Nodes (25): Input, CancellationTokenSource, Channel, ChannelReader, Exception, Func, int, ITimer (+17 more)

### Community 212 - "WindowCapture"
Cohesion: 0.12
Nodes (14): TimeSpan, Window, Bitmap, Window, AutomationElement, Bitmap, int, LibraryImport (+6 more)

### Community 213 - "JitMethodMap"
Cohesion: 0.13
Nodes (10): EventListener, ModuleInitializer, bool, EventKeywords, EventSource, EventWrittenEventArgs, int, List (+2 more)

### Community 214 - "ThemeInfo"
Cohesion: 0.11
Nodes (20): accent, mode, reducedMotion, description, type, ThemeInfo, ViewSetModePayload, $ref (+12 more)

### Community 215 - "enum"
Cohesion: 0.13
Nodes (15): bad_request, cancelled, conflict, forbidden, internal, not_found, timeout, too_large (+7 more)

### Community 216 - ".StartAsync"
Cohesion: 0.22
Nodes (9): CancellationToken, ILogger, Task, RecentPruner, Fact, RecentExistenceCheck, string, Task (+1 more)

### Community 217 - "CurrentUserPipe"
Cohesion: 0.08
Nodes (28): SafeAccessTokenHandle, SecurityAttributes, ServerProcess, int, IntPtr, LibraryImport, MarshalAs, SafePipeHandle (+20 more)

### Community 218 - "FolioApp"
Cohesion: 0.08
Nodes (19): CheckBox, ControlType, AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan (+11 more)

### Community 219 - "BootstrapperTests"
Cohesion: 0.12
Nodes (15): FakeConfirmation, FakeReporter, FakeRunner, Answer, ConfirmScreen, Fact, InlineData, IPayloadSource (+7 more)

### Community 220 - ".ResolveAllowedAsync"
Cohesion: 0.15
Nodes (13): SocketsHttpConnectionContext, CancellationToken, Stream, Task, ValueTask, CancellationToken, Fact, Func (+5 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - ".FlushAsync"
Cohesion: 0.12
Nodes (12): Task, SessionFlushResult, SessionSnapshot, bool, CancellationToken, Func, object, Task (+4 more)

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.23
Nodes (12): FakeChangeSource, bool, DocumentTabViewModel, Fact, FakeDialogs, FakeTimeProvider, Func, string (+4 more)

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - ".Create"
Cohesion: 0.12
Nodes (12): int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact, InlineData, MemberData (+4 more)

### Community 227 - "Folio.UiTests"
Cohesion: 0.03
Nodes (33): Folio.UiTests, TimeSpan, CopyRichTextTests, EditorTests, CancellationToken, Window, EncodingStatusTests, string (+25 more)

### Community 228 - ".Serialize"
Cohesion: 0.07
Nodes (23): int, JsonElement, JsonSerializerOptions, JsonTypeInfo, ReadOnlySpan, Type, UTF8Encoding, Utf8JsonReader (+15 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (17): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+9 more)

### Community 230 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 231 - "WindowViewModel"
Cohesion: 0.04
Nodes (32): Placement, Dispatcher, IReadOnlyList, Point, Size, Vector, ITabDropShell, TabDropHandler (+24 more)

### Community 232 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 233 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 234 - "UserControl"
Cohesion: 0.13
Nodes (14): CloseCommand, Offers, ShowChangesLabel, KeepMineCommand, KeepOpenAsUnsavedCommand, Notice, ReloadCommand, ShowChangesCommand (+6 more)

### Community 235 - "FindInFilesEngineTests"
Cohesion: 0.24
Nodes (9): Files, Summary, Fact, InlineData, List, Task, Theory, TimeSpan (+1 more)

### Community 236 - "processor.ts"
Cohesion: 0.05
Nodes (55): ADR-0210, AbbrDefinition, BlockContentMap, ConstructNameMap, Mark, mdast, mdast-util-to-markdown, micromark-util-types (+47 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.03
Nodes (69): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+61 more)

### Community 239 - ".Args"
Cohesion: 0.07
Nodes (43): Fact, Fact, DefaultViewModeTests, Fact, Fact, Task, Fact, Fact (+35 more)

### Community 240 - "properties"
Cohesion: 0.06
Nodes (34): column, endColumn, endLine, startColumn, startLine, $ref, Position, TextRange (+26 more)

### Community 241 - "0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome"
Cohesion: 0.18
Nodes (10): 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome, Alternatives considered, Amendment (2026-12-10, folio-6rf): the client checks the server process's user and elevation, Amendment (2026-12-10, folio-72m.33): pipe security by user SID, not `PipeOptions.CurrentUserOnly`, Amendment (2026-12-10, folio-72m.34): a foreign pipe or mutex ends the launch with exit 3, Amendment (2026-12-12, folio-sp0): an elevated Folio's pipe carries a High integrity label the client requires, Consequences, Context (+2 more)

### Community 242 - "0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host"
Cohesion: 0.20
Nodes (9): 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host, Alternatives considered, Amendment 2026-12-09 (folio-6oh): WebView2 creation waits are off the UI thread, Amendment 2026-12-09: what the UI-wait measurement measures (folio-72m.23), Amendment 2026-12-10: the probe and the transport took the dispatcher lock (folio-72m.29), Consequences, Context, Decision (+1 more)

### Community 243 - "0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority"
Cohesion: 0.20
Nodes (9): 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority, Consequences, Context, Decision, Findings, Measurements, Not verified, and open points, Options evaluated (+1 more)

### Community 244 - "CultureInfo"
Cohesion: 0.19
Nodes (10): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter, CultureInfo (+2 more)

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - ".EmbedAsync"
Cohesion: 0.12
Nodes (21): DataUrl, Bytes, CancellationToken, GeneratedRegex, IReadOnlyList, long, Problem, Regex (+13 more)

### Community 247 - "GlobPattern"
Cohesion: 0.10
Nodes (14): Regex, string, StringBuilder, TimeSpan, GlobPattern, IEnumerable, int, IReadOnlyList (+6 more)

### Community 248 - "HostEditRebaseTests"
Cohesion: 0.13
Nodes (12): Random, Column, IReadOnlyList, Line, HostEditRebase, Column, End, Fact (+4 more)

### Community 249 - "Program"
Cohesion: 0.13
Nodes (15): Folio.PreviewHandler.TestPane, Msg, char, DllImport, int, nint, Process, STAThread (+7 more)

### Community 250 - "0130. Tab editors: one panel per window, created on first show, capped at 8 live"
Cohesion: 0.22
Nodes (8): 0130. Tab editors: one panel per window, created on first show, capped at 8 live, Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread, Amendment 2026-12-10 (folio-72m.10, folio-72m.28), Amendment 2026-12-10 (folio-72m.27): the spare is built, Consequences and unverified points, Context, Decision, Measurements

### Community 251 - "0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client"
Cohesion: 0.20
Nodes (9): 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client, Alternatives considered, Amendment (2026-12-10, folio-72m.33): the started primary's token, Amendment (2026-12-11, folio-cat): `folio mcp`'s background primary starts quietly, Consequences, Context, Decision, Not verified (+1 more)

### Community 252 - "WorkspaceTreeView"
Cohesion: 0.05
Nodes (29): IInvokeProvider, INotifyPropertyChanged, ItemAutomationPeer, PatternInterface, AutomationPeer, DependencyObject, DependencyProperty, ICommand (+21 more)

### Community 253 - "WindowsRegistryAccess"
Cohesion: 0.15
Nodes (8): RegistryKey, string, WindowsRegistryAccess, ExplorerPreviewRegistrationRegistryTests, Fact, List, string, WindowsRegistryAccessTests

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.22
Nodes (10): CancellationToken, CancellationToken, Fact, IEnumerable, List, string, Task, WindowViewModel (+2 more)

### Community 255 - "Folio.ViewModels.QuickOpen"
Cohesion: 0.18
Nodes (8): Folio.App.Wpf.QuickOpen, Folio.ViewModels.QuickOpen, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText, TextSegment

### Community 256 - "FolioMcpTools"
Cohesion: 0.16
Nodes (19): IDictionary, JsonWriterOptions, McpServerOptions, Action, CallToolResult, CancellationToken, Exception, Func (+11 more)

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "SetupArgumentsTests"
Cohesion: 0.12
Nodes (12): IReadOnlyList, StringBuilder, SetupCommandLine, IReadOnlyList, string, ParseResult, SetupArguments, Fact (+4 more)

### Community 259 - "OutlinePanel"
Cohesion: 0.20
Nodes (3): ObservedDocument, combineObservers(), OutlinePanel

### Community 260 - "SelfSaveSuppressor"
Cohesion: 0.08
Nodes (21): DiskHashAtRegistration, Entry, Action, DateTimeOffset, Dictionary, int, IReadOnlyList, Lock (+13 more)

### Community 261 - "0063. Tab, window and app view model semantics"
Cohesion: 0.25
Nodes (7): 0063. Tab, window and app view model semantics, Alternatives considered, Amendment 2026-12-09 (folio-72m.19), Consequences, Context, Decision, References

### Community 262 - "0064. Command registry and gesture strings"
Cohesion: 0.25
Nodes (7): 0064. Command registry and gesture strings, Alternatives considered, Amendment 2026-12-09 (folio-72m.21): Alt+F4, Consequences, Context, Decision, References

### Community 263 - "0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line"
Cohesion: 0.25
Nodes (7): 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line, Alternatives considered, Amendment (folio-72m.24): wording of the restore notice, Consequences, Context, Decision, References

### Community 264 - "0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override"
Cohesion: 0.25
Nodes (7): 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override, Alternatives considered, Amendment (folio-72m.24): two dialog commands, Consequences, Context, Decision, References

### Community 265 - "0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot"
Cohesion: 0.25
Nodes (7): 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Amendment (folio-72m.24): restore-notice shots, Consequences, Context, Decision, References

### Community 266 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.20
Nodes (9): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Amendment (2026-12-11, folio-8gx.7): one choke point for activation, Amendment (2026-12-11, folio-cat), Consequences, Context, Decision, References (+1 more)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - ".FetchAsync"
Cohesion: 0.08
Nodes (27): HttpRequestMessage, Lazy, RemoteContentProxies, CancellationToken, Exception, HashSet, HttpClient, HttpResponseMessage (+19 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.13
Nodes (15): ANIMATED, BASE, docOpen(), emit(), lineOf(), modelText(), open(), openScrolled() (+7 more)

### Community 270 - "Window"
Cohesion: 0.06
Nodes (35): AddToPath, CommandFolder, DoneCommand, HtmlChoice.Description, HtmlChoice.HasTag, HtmlChoice.Label, HtmlChoice.TagText, InstallFolder (+27 more)

### Community 271 - ".Run"
Cohesion: 0.15
Nodes (10): IReadOnlyList, Bootstrapper, int, ConfirmScreen, SetupOptions, ConfirmScreen, Fact, InlineData (+2 more)

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - ".StartAsync"
Cohesion: 0.26
Nodes (9): Live, CancellationToken, Fact, Func, IDisposable, Task, TimeSpan, ChangePipelineIntegrationTests (+1 more)

### Community 274 - "0007. Ignore graphify-out/ except GRAPH_REPORT.md"
Cohesion: 0.29
Nodes (6): 0007. Ignore graphify-out/ except GRAPH_REPORT.md, Alternatives considered, Consequences, Context, Decision, References

### Community 275 - "0008. Markdown pipeline: unified / remark / rehype, not markdown-it"
Cohesion: 0.29
Nodes (6): 0008. Markdown pipeline: unified / remark / rehype, not markdown-it, Alternatives considered, Consequences, Context, Decision, References

### Community 276 - "0017. Virtual host names under .invalid, with minimal access kinds"
Cohesion: 0.29
Nodes (6): 0017. Virtual host names under .invalid, with minimal access kinds, Alternatives considered, Consequences, Context, Decision, References

### Community 277 - "0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4"
Cohesion: 0.29
Nodes (6): 0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4, Alternatives considered, Consequences, Context, Decision, References

### Community 278 - "0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases"
Cohesion: 0.29
Nodes (6): 0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases, Alternatives considered, Consequences, Context, Decision, References

### Community 279 - "0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model"
Cohesion: 0.29
Nodes (6): 0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model, Alternatives considered, Consequences, Context, Decision, References

### Community 280 - "0040. Command-line grammar and exit codes"
Cohesion: 0.29
Nodes (6): 0040. Command-line grammar and exit codes, Alternatives considered, Consequences, Context, Decision, References

### Community 281 - "0042. Instance identity also includes the logon session; mutex scoped by options"
Cohesion: 0.29
Nodes (6): 0042. Instance identity also includes the logon session; mutex scoped by options, Alternatives considered, Consequences, Context, Decision, References

### Community 282 - "0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery"
Cohesion: 0.29
Nodes (6): 0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery, Alternatives considered, Consequences, Context, Decision, References

### Community 283 - "0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed"
Cohesion: 0.29
Nodes (6): 0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed, Alternatives considered, Consequences, Context, Decision, References

### Community 284 - "0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree"
Cohesion: 0.29
Nodes (6): 0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree, Alternatives considered, Consequences, Context, Decision, References

### Community 285 - "0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8)"
Cohesion: 0.29
Nodes (6): 0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8), Alternatives considered, Consequences, Context, Decision, References

### Community 286 - "0049. doc.changed carries Monaco's change list: old ranges, one batch"
Cohesion: 0.29
Nodes (6): 0049. doc.changed carries Monaco's change list: old ranges, one batch, Alternatives considered, Consequences, Context, Decision, References

### Community 287 - ".StartAsync"
Cohesion: 0.13
Nodes (19): Monitor, FileChange, FileChangeKind, FileContentSnapshot, FolderEntryChange, FolderEntryChangeKind, Temp, TimeSpan (+11 more)

### Community 288 - "0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file"
Cohesion: 0.29
Nodes (6): 0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file, Alternatives considered, Consequences, Context, Decision, References

### Community 289 - "0052. Settings live reload: directory watcher, debounce, hash guard"
Cohesion: 0.29
Nodes (6): 0052. Settings live reload: directory watcher, debounce, hash guard, Alternatives considered, Consequences, Context, Decision, References

### Community 290 - "0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit"
Cohesion: 0.29
Nodes (6): 0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit, Alternatives considered, Consequences, Context, Decision, References

### Community 291 - "0059. Recent path identity: normalized, case-insensitive, no disk access"
Cohesion: 0.29
Nodes (6): 0059. Recent path identity: normalized, case-insensitive, no disk access, Alternatives considered, Consequences, Context, Decision, References

### Community 292 - "0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins"
Cohesion: 0.29
Nodes (6): 0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins, Alternatives considered, Consequences, Context, Decision, References

### Community 293 - "0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry"
Cohesion: 0.29
Nodes (6): 0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry, Alternatives considered, Consequences, Context, Decision, References

### Community 294 - "0062. View model base types: CommunityToolkit.Mvvm 8.4.2"
Cohesion: 0.29
Nodes (6): 0062. View model base types: CommunityToolkit.Mvvm 8.4.2, Alternatives considered, Consequences, Context, Decision, References

### Community 295 - "0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last"
Cohesion: 0.29
Nodes (6): 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last, Alternatives considered, Consequences, Context, Decision, References

### Community 296 - "0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore"
Cohesion: 0.29
Nodes (6): 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore, Alternatives considered, Consequences, Context, Decision, References

### Community 297 - "0082. Turning hot exit off keeps existing buffers until the next clean exit"
Cohesion: 0.29
Nodes (6): 0082. Turning hot exit off keeps existing buffers until the next clean exit, Alternatives considered, Consequences, Context, Decision, References

### Community 298 - "0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core"
Cohesion: 0.29
Nodes (6): 0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core, Alternatives considered, Consequences, Context, Decision, References

### Community 299 - "0091. Messages to a suspended page: resume first, suspend again after a quiet period"
Cohesion: 0.29
Nodes (6): 0091. Messages to a suspended page: resume first, suspend again after a quiet period, Alternatives considered, Consequences, Context, Decision, References

### Community 300 - "0101. Exit with hot exit: prompt only for unprotected tabs; the last window closing is exit"
Cohesion: 0.29
Nodes (6): 0101. Exit with hot exit: prompt only for unprotected tabs; the last window closing is exit, Alternatives considered, Consequences, Context, Decision, References

### Community 301 - "0102. Window placement in the WPF shell: DIPs from WPF, work areas per monitor DPI"
Cohesion: 0.29
Nodes (6): 0102. Window placement in the WPF shell: DIPs from WPF, work areas per monitor DPI, Alternatives considered, Consequences, Context, Decision, References

### Community 302 - "0103. Session snapshots are built on the UI thread and coalesced per dispatcher turn"
Cohesion: 0.29
Nodes (6): 0103. Session snapshots are built on the UI thread and coalesced per dispatcher turn, Alternatives considered, Consequences, Context, Decision, References

### Community 303 - "0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable"
Cohesion: 0.29
Nodes (6): 0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable, Alternatives considered, Consequences, Context, Decision, References

### Community 304 - "0112. Render-complete for automation: shell idle now, IAutomationSurface for web views"
Cohesion: 0.29
Nodes (6): 0112. Render-complete for automation: shell idle now, IAutomationSurface for web views, Alternatives considered, Consequences, Context, Decision, References

### Community 305 - "0120. The Monaco model is a view of Core's lines: mixed EOL, versions and non-edit events"
Cohesion: 0.29
Nodes (6): 0120. The Monaco model is a view of Core's lines: mixed EOL, versions and non-edit events, Alternatives considered, Consequences, Context, Decision, References

### Community 306 - "0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker"
Cohesion: 0.29
Nodes (6): 0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker, Alternatives considered, Consequences, Context, Decision, References

### Community 307 - "0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host""
Cohesion: 0.29
Nodes (6): 0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host", Alternatives considered, Consequences, Context, Decision, References

### Community 308 - "0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys"
Cohesion: 0.29
Nodes (6): 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys, Alternatives considered, Consequences, Context, Decision, References

### Community 309 - "0124. Editor page: render-complete signal, themes, settings and read-only"
Cohesion: 0.29
Nodes (6): 0124. Editor page: render-complete signal, themes, settings and read-only, Amendment (folio-72m.26): one `view.state` when a document has opened, Consequences, Context, Decision, References

### Community 310 - "0140. Tab drag: reorder, tear off, move between windows"
Cohesion: 0.29
Nodes (6): 0140. Tab drag: reorder, tear off, move between windows, Consequences, Context, Decision, References, Testing (ADR 0072: no real input)

### Community 311 - "0141. A moved tab's old editor hands over its last edits before it is disposed"
Cohesion: 0.29
Nodes (6): 0141. A moved tab's old editor hands over its last edits before it is disposed, Consequences, Context, Decision, References, Tests

### Community 312 - "0165. Command palette in the WPF shell"
Cohesion: 0.29
Nodes (6): 0165. Command palette in the WPF shell, Alternatives considered, Consequences, Context, Decision, References

### Community 313 - "Native"
Cohesion: 0.16
Nodes (11): ProcessEntry32, char, Dictionary, int, LibraryImport, List, MarshalAs, nint (+3 more)

### Community 314 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.15
Nodes (7): HashSet, WorkspaceFileOperations, IReadOnlyList, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.20
Nodes (8): Folio.Core.Tests.Paths, Fact, Func, InlineData, SpecialFolder, string, Theory, AppPathsTests

### Community 317 - "NativeMethods"
Cohesion: 0.09
Nodes (7): PaintStruct, Guid, LibraryImport, MarshalAs, short, NativeMethods, ILogger

### Community 318 - "IAsyncDisposable"
Cohesion: 0.23
Nodes (11): IAsyncDisposable, ValueTask, Shell, DocumentTabViewModel, Fact, FakeDialogs, Func, string (+3 more)

### Community 319 - "0131. BridgeSession: how Core and the editor page stay in step"
Cohesion: 0.33
Nodes (5): 0131. BridgeSession: how Core and the editor page stay in step, Amendment (folio-72m.24, folio-72m.26): the view state round trip, Consequences, Context, Decision

### Community 320 - "0142. Host edits to a suspended editor page: verified with Monaco"
Cohesion: 0.33
Nodes (5): 0142. Host edits to a suspended editor page: verified with Monaco, Consequences, Context, Decision, References

### Community 321 - "0180. The Windows read-only attribute is file state, shown from the first paint"
Cohesion: 0.33
Nodes (5): 0180. The Windows read-only attribute is file state, shown from the first paint, Consequences, Context, Decision, References

### Community 322 - "0181. A folder on the command line says folders open in a later version"
Cohesion: 0.18
Nodes (9): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References, 0525. Opening a folder: the window's workspace, or a new window, Context, Decision (+1 more)

### Community 323 - "PreviewHandlerObject"
Cohesion: 0.06
Nodes (16): Guid, int, PreserveSig, HResult, IClassFactory, IInitializeWithFile, IInitializeWithStream, IObjectWithSite (+8 more)

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - "DisplayHost"
Cohesion: 0.11
Nodes (19): CancellationToken, Dispatcher, Func, IEnumerable, ILogger, IReadOnlyList, MainWindow, Shell (+11 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - "QuickOpenViewModelTests"
Cohesion: 0.22
Nodes (9): Model, Opened, Task, Fact, Func, List, string, Task (+1 more)

### Community 328 - "ResourceDictionary"
Cohesion: 0.13
Nodes (21): AutomationId, IsDimmed, IsSeparated, MatchCountText, Row.IsChild, Row.IsVisible, Row.TagGlyph, Row.TagText (+13 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.20
Nodes (9): A simulated install (`simulatedInstallRoot`, ADR 0731), Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Folio.Snap, Manifest (version 1), Run, Safety, Settings and afterLoad steps (external-change shots, ADR 0376) (+1 more)

### Community 330 - "BridgeSessionReopenRaceTests"
Cohesion: 0.18
Nodes (14): Cause, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string, Task (+6 more)

### Community 331 - "GitIgnoreFile"
Cohesion: 0.12
Nodes (11): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, Fact, MemberData (+3 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.16
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - "UserCssLayer"
Cohesion: 0.14
Nodes (5): ADR-0271, ADR-0272, UserCssLayer, FakeSheet, ThrowingSheet

### Community 335 - "HtmlExportTests"
Cohesion: 0.27
Nodes (9): byte, DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir (+1 more)

### Community 336 - "0160. Autosave: quiet delay, same save path, never over disk changes"
Cohesion: 0.50
Nodes (3): 0160. Autosave: quiet delay, same save path, never over disk changes, Consequences, Decision

### Community 337 - "0161. The settings window applies changes immediately"
Cohesion: 0.50
Nodes (3): 0161. The settings window applies changes immediately, Consequences, Decision

### Community 338 - "0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside"
Cohesion: 0.50
Nodes (3): 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside, Consequences, Decision

### Community 339 - "0164. Settings window tests and screenshots"
Cohesion: 0.50
Nodes (3): 0164. Settings window tests and screenshots, Consequences, Decision

### Community 340 - "Monaco"
Cohesion: 0.07
Nodes (25): ADR-0281, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage (+17 more)

### Community 341 - "PreviewHandlerProcessTests"
Cohesion: 0.21
Nodes (9): Action, Func, TimeSpan, BitmapSource, Color, DllImport, Fact, TimeSpan (+1 more)

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.14
Nodes (15): FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList, Lock, FolderRules (+7 more)

### Community 343 - ".HasVisibleChild"
Cohesion: 0.11
Nodes (23): IReadOnlyList, JsonElement, List, Lock, Process, string, TimeSpan, AgentSim (+15 more)

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - ".GetFileInformationByHandle"
Cohesion: 0.16
Nodes (11): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+3 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - ".EnumerateCore"
Cohesion: 0.11
Nodes (14): CancellationToken, IEnumerable, int, IReadOnlyList, long, Prefix, Rules, WorkspaceDefaults (+6 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "TestWorkspace"
Cohesion: 0.15
Nodes (15): AutomationElement, CancellationToken, Dictionary, DllImport, Fact, int, MarshalAs, nint (+7 more)

### Community 350 - ".Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects"
Cohesion: 0.13
Nodes (11): PngServer, CoreWebView2Settings, CancellationTokenSource, Fact, int, IPAddress, string, Task (+3 more)

### Community 351 - "DefaultViewModeTests"
Cohesion: 0.23
Nodes (6): DocumentTabViewModel, Fact, InlineData, Task, Theory, DefaultViewModeTests

### Community 352 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.07
Nodes (21): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long, BridgeVersion (+13 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "IDisposable"
Cohesion: 0.07
Nodes (26): Exclude, Handle, IDisposable, ChangeEvent, ChannelReader, Func, IDisposable, IFileChangeSource (+18 more)

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - "WorkspaceFileIndex"
Cohesion: 0.11
Nodes (21): bool, CancellationToken, CancellationTokenSource, DateTime, HashSet, int, IReadOnlyList, List (+13 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.29
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, List, Task, TempDir, BridgeSessionDiffTests

### Community 360 - "e2e/preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 361 - "QuietStartFocusTests"
Cohesion: 0.08
Nodes (23): StdioClientTransport, IReadOnlyList, Process, TimeSpan, ProcessResult, CancellationToken, DllImport, Fact (+15 more)

### Community 362 - "HtmlViewKeys"
Cohesion: 0.25
Nodes (7): FrozenDictionary, HashSet, int, Key, ModifierKeys, HtmlKeyDecision, HtmlViewKeys

### Community 363 - "ScrollSync"
Cohesion: 0.10
Nodes (8): EditorScrollSurface, Expectation, ScrollSurface, ScrollSync, ScrollSyncOptions, Side, ADR-0217, FakeSurface

### Community 364 - "WorkspaceFileEnumeratorTests"
Cohesion: 0.18
Nodes (8): Action, ConcurrentQueue, IEnumerable, IReadOnlyCollection, CountingFileSystem, Fact, List, WorkspaceFileEnumeratorTests

### Community 365 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 366 - "properties"
Cohesion: 0.10
Nodes (22): altVersionId, baseVersion, changes, origin, description, $ref, description, type (+14 more)

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.12
Nodes (14): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+6 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "Folio.ViewModels.Shell"
Cohesion: 0.10
Nodes (8): Folio.App.Wpf.Services, Folio.ViewModels.Settings, Folio.ViewModels.Display, Folio.App.Wpf.Settings, Folio.App.Wpf.CommandPalette, Folio.App.Wpf.Display, Folio.App.Wpf.Dialogs, Folio.ViewModels.Shell

### Community 370 - "0021. Remote content in user HTML: blocked by default, one-click allow per document"
Cohesion: 0.29
Nodes (6): 0021. Remote content in user HTML: blocked by default, one-click allow per document, Alternatives considered, Consequences, Context, Decision, References

### Community 371 - "0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not"
Cohesion: 0.25
Nodes (7): 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not, Alternatives considered, Amendment (2026-12-10, folio-7aq.6), Consequences, Context, Decision, References

### Community 372 - "0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off"
Cohesion: 0.29
Nodes (6): 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off, Alternatives considered, Consequences, Context, Decision, References

### Community 373 - "0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam"
Cohesion: 0.29
Nodes (6): 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam, Alternatives considered, Consequences, Context, Decision, References

### Community 374 - "0213. Markdown parsing runs in a dedicated Web Worker for the live preview"
Cohesion: 0.29
Nodes (6): 0213. Markdown parsing runs in a dedicated Web Worker for the live preview, Alternatives considered, Consequences, Context, Decision, References

### Community 375 - ".Parse"
Cohesion: 0.14
Nodes (12): Dictionary, int, ReadOnlySpan, string, Uri, UTF8Encoding, CfHtml, CfHtmlDocument (+4 more)

### Community 376 - ".Normalize"
Cohesion: 0.21
Nodes (9): DirectoryInfo, FileSystemInfo, Dictionary, HashSet, IReadOnlyDictionary, long, DocumentFileProblem, DocumentFileResult (+1 more)

### Community 377 - ".Snapshot"
Cohesion: 0.12
Nodes (12): IShellChangeNotifier, string, PathSettingMigration, PathSettingMigrationOutcome, ShellIntegration, ShellIntegrationResult, ShellIntegrationRun, IReadOnlyList (+4 more)

### Community 378 - "UserControl"
Cohesion: 0.07
Nodes (31): DetailText, ErrorText, Exclude, Files, Folder, HasRoot, Include, IsRegex (+23 more)

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - "TextSearcher"
Cohesion: 0.15
Nodes (13): LineMap, Offset, Preview, SearchMatch, bool, CancellationToken, int, List (+5 more)

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - "FindInFilesViewModel"
Cohesion: 0.06
Nodes (26): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, FindInFilesPanel, PanePeer, bool (+18 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.28
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 385 - "UserContentTests"
Cohesion: 0.12
Nodes (10): string, Uri, UserContentPolicy, UserRequestAction, Fact, InlineData, string, Theory (+2 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.12
Nodes (18): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, Func, HashSet, int (+10 more)

### Community 387 - "helpers.ts"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 388 - "FolioMcpToolsTests"
Cohesion: 0.17
Nodes (14): CallToolResult, CancellationToken, ConcurrentQueue, Exception, Fact, HashSet, InlineData, JsonElement (+6 more)

### Community 389 - "TestUiThread"
Cohesion: 0.21
Nodes (8): BlockingCollection, Fact, FakeDialogs, Task, BridgeSessionCustomCssTests, Action, Thread, TestUiThread

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.11
Nodes (13): CancellationToken, Func, int, IReadOnlyList, List, FuzzyHit, FuzzyMatch, FuzzyMatcher (+5 more)

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.15
Nodes (11): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, List, Task, TimeSpan (+3 more)

### Community 392 - "ChromeCheckTests"
Cohesion: 0.17
Nodes (9): double, Fact, int, ChromeCheckTests, double, int, ReadOnlySpan, ChromeCheck (+1 more)

### Community 393 - "properties"
Cohesion: 0.05
Nodes (42): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+34 more)

### Community 394 - ".From"
Cohesion: 0.17
Nodes (10): double, HashSet, Height, Width, PdfPageLayout, PrintPageSize, Fact, InlineData (+2 more)

### Community 395 - ".StartWatching"
Cohesion: 0.16
Nodes (13): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, IReadOnlyList (+5 more)

### Community 396 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.25
Nodes (7): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 397 - "IFileSystemAccess"
Cohesion: 0.10
Nodes (16): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, FileStat, IFileSystemAccess (+8 more)

### Community 398 - "NativeMethods"
Cohesion: 0.15
Nodes (12): int, LibraryImport, MarshalAs, nint, uint, ushort, NativeMethods, ProcessInformation (+4 more)

### Community 399 - ".Dispose"
Cohesion: 0.12
Nodes (11): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+3 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.05
Nodes (12): Folio.Core.Diagnostics, Folio.Core.Tests.IO, Folio.Core.Tests.Net, Folio.Core.Tests.Diagnostics, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.IO (+4 more)

### Community 401 - "AutomationPolicyTests"
Cohesion: 0.19
Nodes (4): Func, string, AutomationLaunchPolicy, AutomationPolicyTests

### Community 402 - "FakeDisplay"
Cohesion: 0.12
Nodes (21): CancellationToken, IReadOnlyList, Task, TimeSpan, DisplayException, DisplayOpenCommand, DisplayOpened, DisplayRenderReport (+13 more)

### Community 403 - "JsonConverter"
Cohesion: 0.39
Nodes (4): JsonConverter, ChangeOrigin, ChangeOriginJsonConverter, ChangeOriginWire

### Community 404 - "scripts"
Cohesion: 0.20
Nodes (10): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+2 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.15
Nodes (9): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, Queue (+1 more)

### Community 406 - "NativeTests"
Cohesion: 0.10
Nodes (14): Exit, IConfirmation, ISetupRunner, Answer, ConfirmScreen, Fact, IReadOnlyList, Stderr (+6 more)

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - ".ReadAllBytes"
Cohesion: 0.16
Nodes (10): Buffer, CancellationToken, Count, FileShare, SafeFileHandle, Task, SharedFile, Fact (+2 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.03
Nodes (56): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ScriptDialogOpeningEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, Action, bool (+48 more)

### Community 410 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 411 - "csv/table.ts"
Cohesion: 0.04
Nodes (56): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+48 more)

### Community 412 - "SettingCardAutomationPeer"
Cohesion: 0.18
Nodes (4): FrameworkElementAutomationPeer, AutomationControlType, ChoiceGroupAutomationPeer, SettingCardAutomationPeer

### Community 413 - "ModeToggleButton"
Cohesion: 0.29
Nodes (4): EventArgs, ICommand, ModeToggleButton, ToggleButton

### Community 414 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 415 - "0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser"
Cohesion: 0.33
Nodes (5): 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser, Alternatives considered, Consequences, Context, Decision

### Community 416 - "vite.config.ts"
Cohesion: 0.08
Nodes (15): ADR-0304, ADR-0306, ADR-0333, OutputChunk, ADR-0121, ADR-0133, ADR-0213, ADR-0263 (+7 more)

### Community 417 - "PaneWindow"
Cohesion: 0.10
Nodes (14): RECT, BitmapSource, Color, Dispatcher, DllImport, Height, int, IntPtr (+6 more)

### Community 418 - "FolderWatchTests"
Cohesion: 0.34
Nodes (5): Fact, Func, List, string, FolderWatchTests

### Community 419 - "index.ts"
Cohesion: 0.12
Nodes (24): ADR-0280, ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), addTaskMarkers() (+16 more)

### Community 420 - "IClipboard"
Cohesion: 0.13
Nodes (11): byte, string, Task, WpfClipboard, Task, ClipboardImage, ClipboardRichText, IClipboard (+3 more)

### Community 421 - "TextDocument"
Cohesion: 0.09
Nodes (15): Encoder, IncrementalHash, DiskComparison, DiskComparisonResult, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle (+7 more)

### Community 422 - "StaLoop"
Cohesion: 0.07
Nodes (20): Action, ConcurrentDictionary, ConcurrentQueue, Dictionary, IDisposable, ILogger, int, nint (+12 more)

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet"
Cohesion: 0.33
Nodes (5): 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet, Consequences, Context, Decision, Revisit

### Community 425 - "AppPaths"
Cohesion: 0.10
Nodes (16): CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, ILogger, McpLaunch, CancellationToken, ILogger (+8 more)

### Community 426 - ".Register"
Cohesion: 0.21
Nodes (8): Guid, IReadOnlyList, string, ExplorerPreviewRegistration, ExplorerPreviewResult, Fact, string, ExplorerPreviewRegistrationTests

### Community 427 - "CopyRichTextTests"
Cohesion: 0.22
Nodes (12): CancellationToken, Task, byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Func (+4 more)

### Community 428 - "0252. Table view: parse in a worker, cap rows, reuse the preview's render state"
Cohesion: 0.40
Nodes (4): 0252. Table view: parse in a worker, cap rows, reuse the preview's render state, Alternatives considered, Consequences, Decision

### Community 429 - "markdownHelpers.ts"
Cohesion: 0.16
Nodes (8): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, EditPlan, imageMarkdown()

### Community 430 - "RemoteAddressGuard"
Cohesion: 0.13
Nodes (15): HttpRequestException, SocketsHttpHandler, Func, IPAddress, IReadOnlyCollection, Lock, long, ReadOnlySpan (+7 more)

### Community 431 - "Folio.Core.Paths"
Cohesion: 0.04
Nodes (25): Folio.Snap.Tests, Folio.Core.Tests.Ipc, Folio.Core.Tests.Mcp, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Tests.Recent, Folio.Core.Paths, Folio.Core.Mcp (+17 more)

### Community 432 - "UiaDriver"
Cohesion: 0.08
Nodes (25): Application, ILogger, string, App, Func, IRelayCommand, RecoveryNoticeKind, RecoveryNoticeViewModel (+17 more)

### Community 433 - "diff.spec.ts"
Cohesion: 0.10
Nodes (17): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+9 more)

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.16
Nodes (16): string, Uri, UserContentHost, Editor, Fact, Func, Html, ITestOutputHelper (+8 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.14
Nodes (15): ClipboardRichSelectionPayload, DiffOpenPayload, ExportHtmlPayload, ConcurrentDictionary, ConcurrentQueue, Dictionary, int, IReadOnlyList (+7 more)

### Community 436 - "UiLatencyProbe"
Cohesion: 0.06
Nodes (23): AutoResetEvent, Stats, DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock, bool (+15 more)

### Community 437 - "IWorkspaceFileSystem"
Cohesion: 0.11
Nodes (11): EnumerationOptions, IEnumerable, IWorkspaceFileSystem, PhysicalWorkspaceFileSystem, WorkspaceEntry, IEnumerable, ManualResetEventSlim, SlowFileSystem (+3 more)

### Community 438 - "DefaultAppViewModelTests"
Cohesion: 0.22
Nodes (7): FakeQuery, Fact, InlineData, RecordingLauncher, string, Theory, DefaultAppViewModelTests

### Community 439 - "HtmlPreviewSessionTests"
Cohesion: 0.14
Nodes (17): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, List, long (+9 more)

### Community 440 - "Performance"
Cohesion: 0.12
Nodes (15): Budgets and results (Release, all 24 logical processors), Fewer cores (folio-fh3), Host receive path (folio-8gx.10, ADR 0806), How to rerun, Known issues and follow-ups, Machine and build, Memory (private bytes; Folio plus its WebView2 processes), New tabs and tab switches (one window, a second launch forwards a 4 KiB or 100 KiB file) (+7 more)

### Community 441 - "ActivationChokePointTests"
Cohesion: 0.20
Nodes (7): ForegroundGrant, Func, Fact, InlineData, Regex, Theory, ActivationChokePointTests

### Community 442 - ".Create"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, PrintSettingsViewModelTests

### Community 444 - "BridgeReceiveMemoryTests"
Cohesion: 0.18
Nodes (10): Frames, PayloadChars, Fact, ITestOutputHelper, List, MethodImpl, string, Task (+2 more)

### Community 445 - "CrashDiagnosticsTests"
Cohesion: 0.13
Nodes (12): int, string, StringBuilder, UTF8Encoding, CrashReport, CrashReportInfo, Exception, Fact (+4 more)

### Community 446 - "HtmlDocumentExportTests"
Cohesion: 0.25
Nodes (9): byte, DocumentTabViewModel, Fact, List, SaveFileRequest, string, Task, TestApp (+1 more)

### Community 447 - "QuietStart"
Cohesion: 0.12
Nodes (14): int, IReadOnlyList, List, long, Task, TaskCompletionSource, Window, QuietStart (+6 more)

### Community 448 - ".StartAsync"
Cohesion: 0.12
Nodes (22): Fact, string, Task, ContentPolicyTests, Func, Task, TimeSpan, Action (+14 more)

### Community 449 - "HtmlExportFileTests"
Cohesion: 0.20
Nodes (8): UTF8Encoding, HtmlExportFile, DllImport, Fact, IntPtr, MarshalAs, string, HtmlExportFileTests

### Community 450 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.11
Nodes (13): IEnumerable, IReadOnlyCollection, IReadOnlyList, KeyValuePair, BackgroundPrimaryLaunch, IEnumerable, StringBuilder, WindowsCommandLine (+5 more)

### Community 451 - "RecentStoreOptions"
Cohesion: 0.18
Nodes (9): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentChangedEventArgs, RecentDiagnosticCode (+1 more)

### Community 452 - "outlinePanel.ts"
Cohesion: 0.15
Nodes (13): OutlineEntry, OutlineKind, OutlineResult, OUTLINE_DEBOUNCE_MS, OUTLINE_STORAGE_KEY, OutlinePanelOptions, readOpen(), ADR-0530 (+5 more)

### Community 453 - "PdfExportFileTests"
Cohesion: 0.15
Nodes (11): byte, ReadOnlySpan, PdfExportFile, byte, DllImport, Fact, InlineData, IntPtr (+3 more)

### Community 454 - ".Parse"
Cohesion: 0.20
Nodes (8): InlineValue, char, IReadOnlyList, Name, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 455 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 456 - "HandlerClient"
Cohesion: 0.21
Nodes (5): Dispatcher, Func, Thread, ComThread, HandlerClient

### Community 457 - "SettingCard"
Cohesion: 0.17
Nodes (10): ContentControl, RoutedCommand, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IEnumerator, KeyEventArgs, NumberField (+2 more)

### Community 458 - "RichClipboardTests"
Cohesion: 0.25
Nodes (6): FormattableString, byte, Fact, string, Task, RichClipboardTests

### Community 459 - "IFileOperation"
Cohesion: 0.14
Nodes (3): IFileOperationProgressSink, IntPtr, IFileOperation

### Community 460 - "FakeFileSystem"
Cohesion: 0.10
Nodes (9): Action, CancellationToken, DateTime, Dictionary, Func, IReadOnlyList, long, FakeFile (+1 more)

### Community 461 - "Task"
Cohesion: 0.09
Nodes (21): FakeAutomation, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, ConcurrentQueue (+13 more)

### Community 462 - ".ReadTextAsync"
Cohesion: 0.20
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 463 - "IShellItem"
Cohesion: 0.13
Nodes (4): IShellItem, bool, string, DeleteSink

### Community 465 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.13
Nodes (9): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, List, string, TimeSpan, DocumentChangeStateMachineTests (+1 more)

### Community 467 - ".RewriteAsync"
Cohesion: 0.13
Nodes (16): Descriptors, Import, Seen, IEnumerable, IReadOnlyList, Url, ExportSrcSet, Css (+8 more)

### Community 468 - "snapshots.spec.ts"
Cohesion: 0.10
Nodes (19): ADR-0321, ADR-0323, ServedResource, CONTENT_TYPES, CSV_FIXTURES, DATA_FILES, fitViewportToPreview(), FIXTURES (+11 more)

### Community 469 - "NavigationGuard"
Cohesion: 0.07
Nodes (20): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard, string, AppPagePolicy (+12 more)

### Community 470 - "IDefaultAppsLauncher"
Cohesion: 0.12
Nodes (12): Uri, DefaultAppStartup, ShellDefaultAppsLauncher, TestAssociationQuery, TestDefaultAppsLauncher, Uri, IDefaultAppsLauncher, Uri (+4 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.05
Nodes (34): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList (+26 more)

### Community 474 - "PreviewSession"
Cohesion: 0.12
Nodes (15): CancellationToken, ReadOnlySpan, PreviewContent, bool, CancellationToken, CancellationTokenSource, Exception, ILogger (+7 more)

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "Window"
Cohesion: 0.27
Nodes (7): IReadOnlyList, object, TextBox, DialogButton, DialogTextInput, ShellDialog, Window

### Community 478 - "ExportCss"
Cohesion: 0.25
Nodes (6): End, Func, string, StringBuilder, Task, ExportCss

### Community 480 - "navigate.ts"
Cohesion: 0.17
Nodes (11): outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0406, ADR-0531 (+3 more)

### Community 481 - "EditorHostContext"
Cohesion: 0.14
Nodes (11): EditorSettings, ThemeInfo, bool, double, int, object, string, EditorHostContext (+3 more)

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.18
Nodes (8): int, string, UserContentScripts, Fact, InlineData, string, Theory, UserContentScriptsTests

### Community 484 - ".Run"
Cohesion: 0.11
Nodes (17): DependencyProperty, double, List, Lock, Window, BaseSize, InterfaceScaling, Fact (+9 more)

### Community 486 - "DisplayProtocolTests"
Cohesion: 0.19
Nodes (8): CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory, ValueTask, DisplayProtocolTests

### Community 488 - "WelcomeViewModel"
Cohesion: 0.11
Nodes (12): Task, WelcomeChoice, DefaultAppViewModel, IReadOnlyList, IRelayCommand, WelcomeViewModel, Fact, List (+4 more)

### Community 493 - "outline/extract.ts"
Cohesion: 0.23
Nodes (13): collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings(), markdownHeadings(), MAX_OUTLINE_CHARS (+5 more)

### Community 494 - "InstallLayoutTests"
Cohesion: 0.14
Nodes (9): Func, IReadOnlyList, string, InstallLayout, Fact, InlineData, string, Theory (+1 more)

### Community 495 - "2. Proposed design"
Cohesion: 0.10
Nodes (19): 1.1 Inventory, 1.2 Problems, 1. What is there today, 2.10 New things this proposal adds (all small, all optional to approve separately), 2.1 Layout, 2.2 Pages, groups and order, 2.3 Naming and description rules, 2.4 Controls (+11 more)

### Community 496 - "LoopbackHttpServer"
Cohesion: 0.18
Nodes (9): Body, Head, TcpClient, CancellationTokenSource, Func, List, Task, TcpListener (+1 more)

### Community 497 - "IRegistryAccess"
Cohesion: 0.13
Nodes (11): IRegistryAccess, IReadOnlyList, string, PathList, UserPath, UserPathChange, Fact, InlineData (+3 more)

### Community 498 - "rtf.ts"
Cohesion: 0.14
Nodes (11): BLOCK_TAGS, BlockContext, escapeRtf(), HEADING_HALF_POINTS, InlineState, isBlock(), ListDefinition, ListLevel (+3 more)

### Community 501 - "0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits"
Cohesion: 0.40
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 502 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 503 - "UpdateCoordinator"
Cohesion: 0.19
Nodes (12): Action, CancellationToken, Task, IUpdateService, UpdateOffer, AppViewModel, bool, CancellationToken (+4 more)

### Community 504 - "EditorHarness"
Cohesion: 0.13
Nodes (14): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+6 more)

### Community 505 - "SchemaReader"
Cohesion: 0.24
Nodes (9): JsonProperty, Dictionary, GeneratedRegex, HashSet, IEnumerable, JsonElement, Regex, string (+1 more)

### Community 506 - ".A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture"
Cohesion: 0.17
Nodes (9): ClipboardRichSelectionResult, RichClipboardImage, DependencyObject, Fact, IEnumerable, string, Task, RichClipboardPasteTests (+1 more)

### Community 507 - ".IsLight"
Cohesion: 0.24
Nodes (6): string, ExportedTheme, Fact, InlineData, Theory, ExportedThemeTests

### Community 508 - "DisplayEndpoint"
Cohesion: 0.16
Nodes (10): DisplayViewMode, DisplayWire, RenderWaitOutcome, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan (+2 more)

### Community 509 - ".ConnectAsync"
Cohesion: 0.08
Nodes (35): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+27 more)

### Community 510 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 511 - "InMemoryRegistry"
Cohesion: 0.12
Nodes (7): SortedDictionary, RegistryData, RegistryValueType, List, DeletionTracker, IEnumerable, InMemoryRegistry

### Community 512 - ".ConnectAsync"
Cohesion: 0.30
Nodes (7): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionZoomTests

### Community 513 - ".WriteAllBytes"
Cohesion: 0.22
Nodes (7): ICollection, Func, int, ReadOnlySpan, AtomicFile, Fact, AtomicFileTests

### Community 515 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 516 - "IAutomationHandler"
Cohesion: 0.36
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

### Community 517 - "SessionJson"
Cohesion: 0.13
Nodes (12): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, string, SessionJson, int (+4 more)

### Community 518 - "ShellActivation"
Cohesion: 0.10
Nodes (12): ShowPlan, Action, bool, IDisposable, int, Window, ForegroundGrant, NoQuiet (+4 more)

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism"
Cohesion: 0.25
Nodes (7): 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 521 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 522 - "NativeClipboard"
Cohesion: 0.30
Nodes (6): DllImport, IntPtr, MarshalAs, uint, NativeClipboard, UIntPtr

### Community 523 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.14
Nodes (12): DllImport, Fact, int, Task, EditorFocusTests, IReadOnlyList, List, object (+4 more)

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 525 - "FileAssociations"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, FileAssociations, FileTypeRegistration, RegistryEntry

### Community 526 - "AutosaveStatusViewModel"
Cohesion: 0.14
Nodes (12): Detail, Control, Text, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs (+4 more)

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 528 - "ProcessIntegrity"
Cohesion: 0.29
Nodes (5): int, LibraryImport, MarshalAs, uint, ProcessIntegrity

### Community 529 - "themes.spec.ts"
Cohesion: 0.15
Nodes (6): FIXTURES, open(), payload(), ADR-0234, ADR-0270, ADR-0272

### Community 530 - ".WithServerAsync"
Cohesion: 0.17
Nodes (12): CancellationToken, ILoggerFactory, Stream, string, Task, FolioMcpServer, CancellationToken, Fact (+4 more)

### Community 531 - "0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports"
Cohesion: 0.29
Nodes (6): 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports, Alternatives considered, Consequences, Context, Decision, References

### Community 532 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 533 - "0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes"
Cohesion: 0.33
Nodes (5): 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes, Alternatives considered, Consequences, Context, Decision

### Community 534 - "0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules"
Cohesion: 0.29
Nodes (6): 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules, Alternatives considered, Consequences, Context, Decision, References

### Community 535 - "0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins"
Cohesion: 0.29
Nodes (6): 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins, Alternatives considered, Consequences, Context, Decision, References

### Community 536 - "DefaultAppViewModel"
Cohesion: 0.17
Nodes (7): bool, ILogger, IReadOnlyList, IRelayCommand, string, DefaultAppNoticeState, DefaultAppViewModel

### Community 537 - "LauncherProcessTests"
Cohesion: 0.20
Nodes (9): ProcessStartInfo, Result, Fact, Name, string, TimeSpan, LauncherProcessTests, Result (+1 more)

### Community 538 - "RequestBlocker"
Cohesion: 0.14
Nodes (12): Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2Environment, CoreWebView2WebMessageReceivedEventArgs, CoreWebView2WebResourceRequestedEventArgs, Func (+4 more)

### Community 539 - ".Check"
Cohesion: 0.14
Nodes (12): IReadOnlyList, string, Uri, DefaultApps, ExtensionDefault, FileTypeDefault, IAssociationQuery, Dictionary (+4 more)

### Community 540 - "0511. A confirmed Revert, Reopen or Reload discards only what the user saw"
Cohesion: 0.33
Nodes (5): 0511. A confirmed Revert, Reopen or Reload discards only what the user saw, Alternatives, Consequences, Context, Decision

### Community 541 - "RecoveryBanner"
Cohesion: 0.15
Nodes (7): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, BannerPeer, RecoveryBanner, UserControl

### Community 542 - "0340. File change monitor: watcher, coalescer, probe, events"
Cohesion: 0.33
Nodes (5): 0340. File change monitor: watcher, coalescer, probe, events, Amendment 2026-12-10 (folio-53e): a read can make another program's atomic save fail, Consequences, Context, Decision

### Community 543 - ".Register"
Cohesion: 0.33
Nodes (5): Dispatcher, ILogger, MethodImpl, string, TestCrashCommands

### Community 544 - "IDialogService"
Cohesion: 0.15
Nodes (12): CancellationToken, IReadOnlyList, Task, CloseGuard, CancellationToken, IReadOnlyList, string, Task (+4 more)

### Community 545 - "GcPauseRecorder"
Cohesion: 0.12
Nodes (12): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+4 more)

### Community 546 - "TestOutputLogger"
Cohesion: 0.17
Nodes (9): ILogger, Stopwatch, EventId, Exception, Func, IDisposable, ITestOutputHelper, LogLevel (+1 more)

### Community 547 - ".A_first_run_shows_the_Welcome_with_every_change_off_and_Done_saves_the_choices"
Cohesion: 0.28
Nodes (6): Fact, JsonNode, string, TimeSpan, Window, WelcomeWindowTests

### Community 548 - "0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows"
Cohesion: 0.40
Nodes (4): 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows, Consequences, Context, Decision

### Community 549 - "VelopackUpdateService"
Cohesion: 0.18
Nodes (9): Action, bool, CancellationToken, ILogger, Lock, Task, VelopackUpdateService, UpdateManager (+1 more)

### Community 550 - "InstanceIdentityTests"
Cohesion: 0.31
Nodes (3): Fact, string, InstanceIdentityTests

### Community 551 - "SnapCommandStepTests"
Cohesion: 0.27
Nodes (5): Fact, InlineData, string, Theory, SnapCommandStepTests

### Community 552 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 553 - "BackgroundPrimaryProcess"
Cohesion: 0.18
Nodes (12): ProcessInformation, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, short, uint (+4 more)

### Community 554 - "WindowsTextScale"
Cohesion: 0.19
Nodes (8): bool, double, Guid, ILogger, LibraryImport, string, UserPreferenceChangedEventArgs, WindowsTextScale

### Community 555 - ".WriteSettings"
Cohesion: 0.38
Nodes (4): AutomationElement, Fact, Window, DefaultAppTests

### Community 556 - "IUiDispatcher"
Cohesion: 0.14
Nodes (8): IUiDispatcher, Action, InlineDispatcher, Action, CountingDispatcher, Action, Queue, FakeDispatcher

### Community 557 - "patch.ts"
Cohesion: 0.03
Nodes (114): ADR-0231, ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue() (+106 more)

### Community 558 - ".ParseArgs"
Cohesion: 0.33
Nodes (5): IReadOnlyList, string, Task, TimeSpan, Program

### Community 559 - "Breadcrumb"
Cohesion: 0.25
Nodes (8): DataContext.IsFiltering, Row.Breadcrumb, Row.HasTag, Row.UnavailableReason, Breadcrumb, Tag, Unavailable, VisibleWhen

### Community 560 - "PrintExportTests"
Cohesion: 0.06
Nodes (31): FakePrinter, RenderReport, CancellationToken, Task, RichCopyAttempt, PageReplacement, CancellationToken, Task (+23 more)

### Community 561 - "TextBlock"
Cohesion: 0.20
Nodes (10): Row.Glyph, Row.Label, Glyph, Icon, Label, State, Title, Glyph (+2 more)

### Community 562 - "UninstallCleanupTests"
Cohesion: 0.22
Nodes (7): Action, TimeSpan, UninstallCleanup, UninstallCleanupResult, Dictionary, Fact, UninstallCleanupTests

### Community 563 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 564 - "WelcomeInstallInfo"
Cohesion: 0.21
Nodes (8): string, FirstRunWelcome, WelcomeInstallInfo, Fact, InlineData, string, Theory, FirstRunWelcomeTests

### Community 565 - "DisplaySettingsTests"
Cohesion: 0.14
Nodes (7): double, IReadOnlyList, ZoomLevels, Fact, InlineData, Theory, DisplaySettingsTests

### Community 566 - "IExternalLauncher"
Cohesion: 0.21
Nodes (7): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher

### Community 567 - "0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge"
Cohesion: 0.29
Nodes (6): 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge, Alternatives considered, Consequences, Context, Decision, References

### Community 568 - "0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable"
Cohesion: 0.29
Nodes (6): 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable, Alternatives considered, Consequences, Context, Decision, References

### Community 569 - "0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position"
Cohesion: 0.29
Nodes (6): 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position, Alternatives considered, Consequences, Context, Decision, References

### Community 570 - "0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second"
Cohesion: 0.29
Nodes (6): 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second, Alternatives considered, Consequences, Context, Decision, References

### Community 571 - "0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate"
Cohesion: 0.25
Nodes (7): 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate, Alternatives considered, Amendment 2026-12-10 (ADR 0407; folio-7kw.11), Consequences, Context, Decision, References

### Community 572 - "ResourceDictionary"
Cohesion: 0.32
Nodes (7): Chrome, Glyph, Label, ResourceDictionary, SelectedBar, Border, TextBlock

### Community 573 - "RecordingTransport"
Cohesion: 0.07
Nodes (29): Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan, ValueTask, BridgeDiagnostic, BridgeDiagnosticLevel (+21 more)

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view"
Cohesion: 0.33
Nodes (5): 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view, Consequences, Context, Decision, References

### Community 576 - "Task"
Cohesion: 0.33
Nodes (5): Fact, InlineData, Task, Theory, UpdateCoordinatorTests

### Community 577 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 578 - "0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does"
Cohesion: 0.29
Nodes (7): 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does, Alternatives considered, Consequences, Context, Decision, How the time-of-check/time-of-use gap is closed, References

### Community 579 - "FakeUpdateService"
Cohesion: 0.18
Nodes (9): ExitWrites, Offer, Restart, Action, CancellationToken, Func, List, FakeUpdateService (+1 more)

### Community 580 - "0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle"
Cohesion: 0.29
Nodes (6): 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences, Context, Decision, References

### Community 581 - "0532. view.reveal selects a range: optional endLine and endColumn"
Cohesion: 0.29
Nodes (6): 0532. view.reveal selects a range: optional endLine and endColumn, Alternatives considered, Consequences, Context, Decision, References

### Community 582 - "syntaxMathText.ts"
Cohesion: 0.29
Nodes (10): eventAt(), mathTextConstruct, resolveMathText(), tokenizeMathText(), between(), data(), sequenceClose(), sequenceOpen() (+2 more)

### Community 583 - "LauncherCommandLine"
Cohesion: 0.14
Nodes (8): Folio.Cli, Folio.Cli.Tests, string, LauncherCommandLine, Fact, InlineData, Theory, LauncherCommandLineTests

### Community 584 - "UpdateFeed"
Cohesion: 0.18
Nodes (9): GeneratedRegex, Regex, string, Uri, UpdateFeed, Fact, InlineData, Theory (+1 more)

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "HandlerServer"
Cohesion: 0.22
Nodes (8): DllImport, Guid, Process, StrategyBasedComWrappers, string, TimeSpan, uint, HandlerServer

### Community 587 - "Folio.PreviewHandler.Interop"
Cohesion: 0.09
Nodes (13): Folio.PreviewHandler, Folio.PreviewHandler.Interop, CancellationToken, Guid, long, nint, uint, ulong (+5 more)

### Community 588 - "DefaultViewMode"
Cohesion: 0.22
Nodes (6): DefaultViewMode, OpenViewMode, Fact, InlineData, Theory, ViewSettingsTests

### Community 589 - "FakeTimeProvider"
Cohesion: 0.12
Nodes (13): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, DateTimeOffset, ITimer, TimerCallback (+5 more)

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "PreviewServices"
Cohesion: 0.25
Nodes (8): CoreWebView2Environment, DateTime, HashSet, ILogger, ILoggerFactory, Task, TimeSpan, PreviewServices

### Community 592 - "0520. Workspace tree: what it lists, how it filters, and how it follows the active tab"
Cohesion: 0.33
Nodes (5): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References

### Community 593 - "UpdatePolicyTests"
Cohesion: 0.30
Nodes (4): Fact, InlineData, Theory, UpdatePolicyTests

### Community 594 - "0521. Workspace file operations never overwrite"
Cohesion: 0.33
Nodes (5): 0521. Workspace file operations never overwrite, Alternatives considered, Context, Decision, References

### Community 595 - "0522. Delete moves to the Recycle Bin only, through IFileOperation"
Cohesion: 0.33
Nodes (5): 0522. Delete moves to the Recycle Bin only, through IFileOperation, Context, Decision, References, Verification

### Community 596 - "0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice"
Cohesion: 0.33
Nodes (5): 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice, Alternatives considered, Context, Decision, References

### Community 597 - "ResetPageButton"
Cohesion: 0.20
Nodes (11): ContentTitle, ResetPageCommand, ResetPageToolTip, ResultSummary, ContentTitle, ResetPageButton, ResultSummary, VisibleWhen (+3 more)

### Community 598 - "0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script"
Cohesion: 0.29
Nodes (6): 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script, Alternatives considered, Consequences, Context, Decision, References

### Community 599 - "0534. View > Toggle Outline: a host command and the view.toggleOutline event"
Cohesion: 0.29
Nodes (6): 0534. View > Toggle Outline: a host command and the view.toggleOutline event, Alternatives considered, Consequences, Context, Decision, References

### Community 600 - "FakeShell"
Cohesion: 0.13
Nodes (12): IAsyncLifetime, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion, AutomationDisabledTests (+4 more)

### Community 601 - ".Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file"
Cohesion: 0.27
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, QuickOpenTests

### Community 602 - "AutomationCaptureTests"
Cohesion: 0.23
Nodes (7): Int32Rect, NativeRect, BitmapSource, Color, Fact, NativeRect, AutomationCaptureTests

### Community 603 - "WindowsShellChangeNotifier"
Cohesion: 0.31
Nodes (5): int, LibraryImport, nint, uint, WindowsShellChangeNotifier

### Community 604 - "CommandPaletteViewModel"
Cohesion: 0.17
Nodes (8): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory, FakePalettePresenter

### Community 605 - "EditorViewState"
Cohesion: 0.23
Nodes (6): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates

### Community 606 - ".Update"
Cohesion: 0.33
Nodes (6): TimeSpan, CancellationToken, Fact, Task, TimeSpan, SessionStoreCrashFlushTests

### Community 607 - "ForeignPipeTests"
Cohesion: 0.23
Nodes (8): CancellationToken, Fact, NamedPipeServerStream, SecurityIdentifier, Task, TimeSpan, ForeignPipeTests, NeverReadyPrimary

### Community 608 - "LinkOpenOutcome"
Cohesion: 0.16
Nodes (11): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, LinkOpenResult, DocumentTabViewModel, IDocumentLinkOpener, IReadOnlyList, List (+3 more)

### Community 609 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.13
Nodes (15): 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats, 6. Out of scope for v1 (planned Phase 2, do not build, do not preclude) (+7 more)

### Community 610 - "FakeReporter"
Cohesion: 0.20
Nodes (6): IReporter, ShowDialog, List, Message, FakeReporter, SilentReporter

### Community 611 - "nint"
Cohesion: 0.33
Nodes (9): byte, char, int, nint, uint, HighContrast, Msg, PaintStruct (+1 more)

### Community 612 - "0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP"
Cohesion: 0.33
Nodes (5): 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP, Consequences, Context, Decision, Owner decision (2026-12-10)

### Community 613 - "ShellKeyMap"
Cohesion: 0.21
Nodes (10): bool, FrozenSet, HashSet, int, IReadOnlySet, long, AcceleratorKey, EditorKeyRouter (+2 more)

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - ".Main"
Cohesion: 0.29
Nodes (6): Options, IReadOnlyList, STAThread, TimeSpan, Options, Program

### Community 616 - "DisplayScale"
Cohesion: 0.16
Nodes (7): bool, double, EventArgs, Lock, DisplayScale, IWindowsTextScale, FakeTextScale

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.22
Nodes (8): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Amendment (2026-12-11, folio-00c), Amendment 2 (2026-12-11, folio-00c: the remaining stall was one layout pass, not the deliveries), Context, Decision, Measured, References

### Community 619 - "FindInFilesMatchViewModel"
Cohesion: 0.39
Nodes (7): bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind

### Community 620 - "IEditorPageLink"
Cohesion: 0.27
Nodes (6): CancellationToken, Task, HtmlExportAttempt, CancellationToken, Task, IEditorPageLink

### Community 623 - "KnownFolders"
Cohesion: 0.39
Nodes (4): Guid, LibraryImport, SupportedOSPlatform, KnownFolders

### Community 624 - "ChromeGuardTests"
Cohesion: 0.25
Nodes (8): Fact, int, List, Task, ChromeGuardTests, Action, Func, Task

### Community 625 - ".MakeNonActivating"
Cohesion: 0.13
Nodes (13): MouseButton, Fact, UIElement, DocumentTabControlTests, DllImport, int, IntPtr, long (+5 more)

### Community 626 - "Folio.Core.Settings"
Cohesion: 0.07
Nodes (15): Folio.ViewModels.Integration, Folio.App.Wpf.Updates, Folio.Core.Tests.Integration, Folio.ViewModels.Updates, Folio.Core.Settings, Folio.Core.Updates, Folio.Core.Tests.Updates, Folio.Core.Integration (+7 more)

### Community 628 - "DocumentFolderFilesTests"
Cohesion: 0.25
Nodes (6): byte, Fact, InlineData, string, Theory, DocumentFolderFilesTests

### Community 630 - "0506. Opening a Find in Files match: the window's open path, then view.reveal at the match"
Cohesion: 0.29
Nodes (6): 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match, Alternatives considered, Consequences, Context, Decision, References

### Community 631 - "0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes"
Cohesion: 0.29
Nodes (6): 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes, Alternatives considered, Consequences, Context, Decision, References

### Community 632 - "0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes"
Cohesion: 0.29
Nodes (6): 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes, Consequences and limits, Context, Decision, Measured, References

### Community 633 - "0611. Print the export document in a hidden, locked-down WebView2"
Cohesion: 0.33
Nodes (5): 0611. Print the export document in a hidden, locked-down WebView2, Consequences, Context, Decision, Not verified

### Community 634 - "src/main.ts"
Cohesion: 0.02
Nodes (93): ADR-0266, ADR-0356, PAGE_BUILD_ID, ADR-0133, app, asyncBlocks, codeTools, notice (+85 more)

### Community 635 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 636 - "Reset"
Cohesion: 0.33
Nodes (6): Row.IsChanged, Row.ResetCommand, Row.ResetName, Row.ResetToolTip, Reset, Button

### Community 637 - "0540. Quick Open scoring: subsequence match, best alignment, filename over folder"
Cohesion: 0.33
Nodes (5): 0540. Quick Open scoring: subsequence match, best alignment, filename over folder, Consequences, Context, Decision, References

### Community 638 - "0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel"
Cohesion: 0.33
Nodes (5): 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel, Consequences, Context, Decision, References

### Community 640 - "M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, Gate M0 results (2026-12-09), Known issues / follow-ups, M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)

### Community 641 - "Self-contained HTML export (folio-u6y.2)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-u6y.2 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Self-contained HTML export (folio-u6y.2)

### Community 642 - "6. Bridge v1 protocol"
Cohesion: 0.15
Nodes (13): 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613), 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622), 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734), 6.1 Transport, 6.2 Envelope, 6.3 Versioning and compatibility, 6.4 Origin checks (both ends), 6.5 Size limits and chunking (+5 more)

### Community 643 - "Progress"
Cohesion: 0.13
Nodes (14): Blockers, Built, Built, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id), Gate M1 results (+6 more)

### Community 644 - "DefaultAppBannerTests"
Cohesion: 0.20
Nodes (7): DependencyObject, Dictionary, Fact, FrameworkElement, string, DefaultAppBannerTests, OtherApp

### Community 645 - ".Post"
Cohesion: 0.08
Nodes (14): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action (+6 more)

### Community 646 - "Host"
Cohesion: 0.25
Nodes (4): Func, IDisposable, IReadOnlyList, Host

### Community 647 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 648 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 649 - "0390. Raw HTML with an author background and no colour gets a contrasting text colour"
Cohesion: 0.40
Nodes (4): 0390. Raw HTML with an author background and no colour gets a contrasting text colour, Consequences, Context, Decision

### Community 650 - "0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view"
Cohesion: 0.29
Nodes (7): 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view, Consequences, Context, Decision, Not verified, References, Tests

### Community 651 - ".render"
Cohesion: 0.38
Nodes (6): codeElement(), fontClasses(), lineElement(), plainCode(), splitLines(), tokenElement()

### Community 652 - "DialogService"
Cohesion: 0.29
Nodes (5): IReadOnlyList, Task, DialogService, FileTypeFilter, SaveFileRequest

### Community 653 - "M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.11
Nodes (18): Built, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id), Find in Files panel (folio-y2u.6), Find in Files selects the whole match (folio-y2u.11), Gate M5 results (+10 more)

### Community 654 - "0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme"
Cohesion: 0.29
Nodes (7): 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme, Consequences, Context, Decision, Not verified, References, Tests

### Community 655 - "Decision"
Cohesion: 0.11
Nodes (17): 0800. Crash handler: unsaved buffers survive a crash, the next start says so, Amendment 1 (2026-12-12, folio-8gx.12): buffers get their final name only after the session commit, Consequences, Context, Crash flush (`SessionStore.FlushForCrash`), Crash report (`Core/Diagnostics/CrashReport.cs`), Decision, Decision (+9 more)

### Community 656 - "WaitTracker"
Cohesion: 0.19
Nodes (8): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker

### Community 657 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 658 - "styleContrast.ts"
Cohesion: 0.26
Nodes (12): clamp(), component(), functional(), hex(), linear(), luminance(), NAMED, parseToken() (+4 more)

### Community 659 - "0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor"
Cohesion: 0.33
Nodes (5): 0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor, Alternatives considered, Consequences, Context, Decision

### Community 660 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 661 - "Folio.slnx"
Cohesion: 0.14
Nodes (12): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2 (+4 more)

### Community 662 - "0216. Interim preview link and image policy until sanitization and remote content land"
Cohesion: 0.40
Nodes (4): 0216. Interim preview link and image policy until sanitization and remote content land, Context, Decision, The seam for folio-7aq.5

### Community 663 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 664 - "0734. Content zoom for every view of a tab, interface size for the shell, Windows text size"
Cohesion: 0.20
Nodes (9): 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size, 1. Content zoom: one zoom per tab, for every view of it, 2. Interface size, 3. Windows text size, 4. Settings window, Consequences, Context, Decision (+1 more)

### Community 665 - "editorRoundTrip.test.ts"
Cohesion: 0.17
Nodes (7): { cases }, Eol, LineDocument, NEW_LINE, RoundTripCase, ADR-0034, ADR-0120

### Community 666 - "0523. Live tree updates: one folder watch per workspace, routed by root"
Cohesion: 0.40
Nodes (4): 0523. Live tree updates: one folder watch per workspace, routed by root, Context, Decision, References

### Community 667 - "0508. The folders Find in Files skips stay a constant for now (no settings key)"
Cohesion: 0.33
Nodes (5): 0508. The folders Find in Files skips stay a constant for now (no settings key), Consequences, Context, Decision, References

### Community 668 - "0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB"
Cohesion: 0.40
Nodes (4): 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB, Consequences, Context, Decision

### Community 669 - "PageList"
Cohesion: 0.40
Nodes (6): Pages, SelectedPage, PageList, PagePicker, ListBox, ComboBox

### Community 670 - "Releasing Folio"
Cohesion: 0.14
Nodes (14): 1. What a release is, 2. Building a package locally, 3. Versioning, 4. Publishing a release (owner), 5. What users see, 6. Rolling back, 7. Code signing, 8.1 Manual checks for the Welcome, file associations and `folio` on PATH (folio-4x5.2, folio-4x5.3, folio-4x5.12) (+6 more)

### Community 671 - "0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text"
Cohesion: 0.29
Nodes (6): 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text, Alternatives rejected, Consequences, Context, Decision, Not verified

### Community 672 - "UserControl"
Cohesion: 0.17
Nodes (11): CheckAgainCommand, DontAskAgainCommand, IsOffer, IsWaiting, MakeDefaultCommand, NoticeDetail, NoticeMessage, NotNowCommand (+3 more)

### Community 673 - ".Post"
Cohesion: 0.06
Nodes (27): EventArgs, bool, ILogger, string, UserPreferenceChangedEventArgs, ThemeService, Action, Exception (+19 more)

### Community 674 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.33
Nodes (5): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Amendment 2026-12-10 (folio-53e), Consequences, Context, Decision

### Community 675 - ".SeedAsync"
Cohesion: 0.38
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

### Community 676 - ".RunAsync"
Cohesion: 0.07
Nodes (38): bool, byte, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2Environment, CoreWebView2NavigationCompletedEventArgs, CoreWebView2NavigationStartingEventArgs (+30 more)

### Community 677 - "Explorer preview pane (folio-4x5.4)"
Cohesion: 0.29
Nodes (7): Built, Explorer preview pane (folio-4x5.4), Low integrity fix (folio-4x5.18, ADR 0736 amendment 1), Not verified, Preview follows Windows' light/dark mode (folio-4x5.19, ADR 0736 amendment 2), Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 678 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.29
Nodes (7): 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Alternatives considered, Consequences, Context, Decision, References, Tests

### Community 680 - "0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places"
Cohesion: 0.40
Nodes (5): 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47), Consequences, Context, Decision

### Community 681 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 682 - "Folio user guide"
Cohesion: 0.17
Nodes (12): Accessibility, Diff view, Export, print and copy, File Explorer preview pane, Folders, Quick Open, Find in Files and outline, Folio user guide, Live reload and change banners, Make Folio the default app (+4 more)

### Community 683 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 684 - "0804. HTML files above the preview limit open in the raw view"
Cohesion: 0.40
Nodes (4): 0804. HTML files above the preview limit open in the raw view, Consequences, Context, Decision

### Community 685 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 686 - "DisplayProtocol"
Cohesion: 0.31
Nodes (6): int, string, TimeSpan, DisplayProtocol, ErrorCodes, MessageTypes

### Community 687 - "0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source"
Cohesion: 0.33
Nodes (5): 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source, Alternatives rejected, Consequences, Context, Decision

### Community 688 - "0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host"
Cohesion: 0.33
Nodes (5): 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host, Alternatives rejected, Consequences, Context, Decision

### Community 689 - "Folio"
Cohesion: 0.17
Nodes (12): Building from source, Command line, Documentation, Folio, Install, Keyboard shortcuts, Known limitations, License (+4 more)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.10
Nodes (20): Built, Built, Built, Decisions, Decisions, Decisions (ADR links, owner decisions), Deferred, Deferred (each item: what, why, Beads id) (+12 more)

### Community 692 - "PrintSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, PrintSettingsTests

### Community 694 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 695 - "Folio.PreviewHandler.Tests.Infrastructure"
Cohesion: 0.13
Nodes (7): Folio.PreviewHandler.Tests.Infrastructure, Folio.PreviewHandler.Tests, DllImport, Lazy, uint, ComSecurity, TestPaths

### Community 696 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 697 - "0332. The map scope allowlist"
Cohesion: 0.40
Nodes (4): 0332. The map scope allowlist, Consequences, Context, Decision

### Community 698 - "0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows"
Cohesion: 0.40
Nodes (4): 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows, Consequences, Context, Decision

### Community 699 - "0346. Deleted files: a 3 s grace window, renamed away is deleted"
Cohesion: 0.40
Nodes (4): 0346. Deleted files: a 3 s grace window, renamed away is deleted, Consequences, Context, Decision

### Community 700 - "WindowsAssociationQuery"
Cohesion: 0.25
Nodes (5): int, LibraryImport, uint, WindowsAssociationQuery, SupportedOSPlatform

### Community 701 - "0712. MCP tool schemas and error shapes"
Cohesion: 0.40
Nodes (4): 0712. MCP tool schemas and error shapes, Consequences, Context, Decision

### Community 702 - "DefaultAppBanner"
Cohesion: 0.17
Nodes (6): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, BannerPeer, DefaultAppBanner

### Community 703 - "Background primary never takes focus (folio-cat)"
Cohesion: 0.40
Nodes (5): Background primary never takes focus (folio-cat), Built, Decisions, Known issues / not verified, Results (worktree agent run; the orchestrator has not re-run them)

### Community 704 - "Print and PDF of HTML documents (folio-hgo)"
Cohesion: 0.40
Nodes (5): Built, Decisions, Deferred, Known issues, Print and PDF of HTML documents (folio-hgo)

### Community 705 - "definitions"
Cohesion: 0.05
Nodes (41): acceptHunk, crlf, dark, eolChange, event, highContrast, lf, light (+33 more)

### Community 706 - "M8 Hardening  (status: in progress; sections below are per task)"
Cohesion: 0.12
Nodes (17): Crash handler (folio-8gx.3), Dark PDF page colour (folio-eat), Elevated pipe integrity label (folio-sp0), Final docs (folio-8gx.4), Fix: hard kill between the buffer write and the session write (folio-8gx.12, ADR 0800 amendment 1), HTML live reload size gate (folio-8gx.9), Launch failure message (folio-lt8), M8 Hardening  (status: in progress; sections below are per task) (+9 more)

### Community 707 - ".Decode"
Cohesion: 0.35
Nodes (3): int, DecodeResult, EnvelopeCodec

### Community 708 - "Program"
Cohesion: 0.33
Nodes (4): Folio.Cli.TestEditor, LibraryImport, string, Program

### Community 709 - "0720. Per-user file associations and "Open with Folio": registered, never made the default"
Cohesion: 0.29
Nodes (6): 0720. Per-user file associations and "Open with Folio": registered, never made the default, Alternatives considered, Consequences, Context, Decision, References

### Community 710 - "0721. Associations and the PATH entry point into `current\`, Velopack's stable location"
Cohesion: 0.29
Nodes (6): 0721. Associations and the PATH entry point into `current\`, Velopack's stable location, Alternatives considered, Consequences, Context, Decision, References

### Community 711 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 712 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 713 - "0510. Host edits converge on the page and rebase past a racing keystroke"
Cohesion: 0.40
Nodes (4): 0510. Host edits converge on the page and rebase past a racing keystroke, Consequences, Context, Decision

### Community 714 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 715 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 716 - "0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures"
Cohesion: 0.40
Nodes (5): 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures, Consequences, Context, Decision, Not verified

### Community 717 - "TestApp"
Cohesion: 0.18
Nodes (3): ValueTask, AppViewModel, TestApp

### Community 718 - "0711. Display commands on the instance pipe: an additive "display" capability on protocol v1"
Cohesion: 0.40
Nodes (4): 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1, Consequences, Context, Decision

### Community 719 - "UpdateAvailability"
Cohesion: 0.36
Nodes (4): string, UpdateAvailability, UpdateEnvironment, UpdatePolicy

### Community 720 - "0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH"
Cohesion: 0.25
Nodes (7): 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH, Alternatives considered, Amendment (2026-12-11, folio-4x5.12, owner decision q15), Consequences, Context, Decision, References

### Community 721 - "0801. Performance budgets for v1 and how they are measured"
Cohesion: 0.40
Nodes (4): 0801. Performance budgets for v1 and how they are measured, Consequences, Context, Decision

### Community 722 - "0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings"
Cohesion: 0.29
Nodes (6): 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings, Alternatives considered, Consequences, Context, Decision, References

### Community 724 - "Folio.Snap.csproj"
Cohesion: 0.22
Nodes (7): net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk, net10.0-windows, FlaUI.Core, FlaUI.UIA3, Microsoft.NET.Sdk

### Community 725 - "Folio.ViewModels.csproj"
Cohesion: 0.17
Nodes (9): CommunityToolkit.Mvvm, net10.0, Microsoft.NET.Sdk, net10.0, xunit.v3.mtp-v2, Microsoft.NET.Sdk, net10.0, xunit.v3.mtp-v2 (+1 more)

### Community 726 - "0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside"
Cohesion: 0.29
Nodes (6): 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside, Alternatives considered, Consequences, Context, Decision, References

### Community 727 - "0347. A reload never discards input: applied in the page first, taken into Core from the echo"
Cohesion: 0.40
Nodes (4): 0347. A reload never discards input: applied in the page first, taken into Core from the echo, Consequences, Context, Decision

### Community 728 - "0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks"
Cohesion: 0.29
Nodes (6): 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks, Alternatives considered, Consequences, Context, Decision, References

### Community 729 - "0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper"
Cohesion: 0.29
Nodes (6): 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper, Alternatives considered, Consequences, Context, Decision, References

### Community 730 - "0702. Update checks: on request, opt-in at startup, never in test or automation runs"
Cohesion: 0.29
Nodes (6): 0702. Update checks: on request, opt-in at startup, never in test or automation runs, Alternatives considered, Consequences, Context, Decision, References

### Community 731 - "0703. Updates are applied only after the exit flow; never at startup, never a forced restart"
Cohesion: 0.29
Nodes (6): 0703. Updates are applied only after the exit flow; never at startup, never a forced restart, Alternatives considered, Consequences, Context, Decision, References

### Community 732 - "0704. Releases are unsigned for now; how code signing plugs in"
Cohesion: 0.29
Nodes (6): 0704. Releases are unsigned for now; how code signing plugs in, Alternatives considered, Consequences, Context, Decision, References

### Community 733 - "0705. Releases: manual workflow, draft first, SemVer from the workflow input"
Cohesion: 0.29
Nodes (6): 0705. Releases: manual workflow, draft first, SemVer from the workflow input, Alternatives considered, Consequences, Context, Decision, References

### Community 734 - "0706. The updater and the future preview handler"
Cohesion: 0.29
Nodes (6): 0706. The updater and the future preview handler, Alternatives considered, Consequences, Context, Decision (constraints for folio-4x5.4), References

### Community 735 - "Folio.Core.csproj"
Cohesion: 0.20
Nodes (8): AngleSharp, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions, ModelContextProtocol.Core, net10.0, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk

### Community 736 - "compose_art.py"
Cohesion: 0.52
Nodes (6): banner(), icon(), Image, Composes the README banner and the Velopack installer splash from the generated…, splash(), with_shadow()

### Community 737 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

### Community 738 - "0723. Registry writes go through a seam; tests never reach the real hive"
Cohesion: 0.33
Nodes (5): 0723. Registry writes go through a seam; tests never reach the real hive, Consequences, Context, Decision, References

### Community 739 - "0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary"
Cohesion: 0.29
Nodes (6): 0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary, Amendment (2026-12-11, folio-4x5.12: PATH becomes an opt-in setting, owner decision q15), Consequences, Context, Decision, References

### Community 740 - "M7 Windows integration and installer  (status: gate passed, tag m7, 2026-12-11; sections below the gate entry are per task)"
Cohesion: 0.07
Nodes (27): Built, Built, Built, Built, Built, Built-in MCP server (folio-8mi), Decisions, Decisions (ADR links, owner decisions) (+19 more)

### Community 741 - "FakeWindowManager"
Cohesion: 0.27
Nodes (7): DocumentTabViewModel, From, List, Tab, WindowViewModel, FakeWindowManager, To

### Community 742 - "0808. Settings window: pages, search, Changed filter and reset to default"
Cohesion: 0.40
Nodes (4): 0808. Settings window: pages, search, Changed filter and reset to default, Consequences, Context, Decision

### Community 743 - "M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M2 results, Known issues, M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)

### Community 744 - "Export to PDF and Print (folio-u6y.1)"
Cohesion: 0.40
Nodes (5): Built, Deferred (Beads follow-ups, discovered from folio-u6y.1), Export to PDF and Print (folio-u6y.1), Known issues, Results (2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 745 - ".PdfFillColours"
Cohesion: 0.40
Nodes (4): B, G, List, R

### Community 746 - "render"
Cohesion: 0.40
Nodes (5): main(), Image, Path, Renders Folio's icons from the SVG sources in assets/brand to multi-size .ico…, render()

### Community 747 - "0323. Snapshots neutralize charts with relative data (temporary)"
Cohesion: 0.50
Nodes (3): 0323. Snapshots neutralize charts with relative data (temporary), Context, Decision

### Community 748 - "Folio.UiTests.csproj"
Cohesion: 0.33
Nodes (5): net10.0-windows, FlaUI.Core, FlaUI.UIA3, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 749 - "File associations (folio-4x5.2)"
Cohesion: 0.40
Nodes (5): Built, Decisions, Deferred, File associations (folio-4x5.2), Known issues

### Community 750 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 751 - "0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content"
Cohesion: 0.40
Nodes (4): 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content, Consequences, Context, Decision

### Community 752 - "0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)"
Cohesion: 0.33
Nodes (5): 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR), Amendment (2026-12-11, folio-cat), Consequences, Context, Decision

### Community 753 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 754 - "LargeDocumentTests"
Cohesion: 0.18
Nodes (7): double, Fact, InlineData, int, Task, Theory, LargeDocumentTests

### Community 755 - "5. Features (v1)"
Cohesion: 0.18
Nodes (11): 5.10 General, 5.1 Tabs and windows, 5.2 Views, 5.3 Editing, 5.4 External change detection (highest-priority feature), 5.5 LaTeX (post-1.0), 5.6 HTML, 5.7 Workspace, outline and search (+3 more)

### Community 756 - "0714. Display commands never take the foreground"
Cohesion: 0.20
Nodes (9): 0714. Display commands never take the foreground, Amendment (2026-12-11, folio-cat): a primary started by `folio mcp` never takes the foreground, Consequences and residual risks, Context, Context, Decision, Decision, Not verified (+1 more)

### Community 757 - "Folio.App.Wpf.csproj"
Cohesion: 0.20
Nodes (8): Velopack, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.Web.WebView2, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 758 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 759 - "0132. Every save first flushes the page and checks the LF hash"
Cohesion: 0.50
Nodes (3): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision

### Community 760 - "0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore"
Cohesion: 0.40
Nodes (4): 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore, Consequences, Context, Decision

### Community 761 - "0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting"
Cohesion: 0.50
Nodes (3): 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting, Decision, Not decided here

### Community 762 - "ChoiceGroupPanel"
Cohesion: 0.18
Nodes (7): AutomationPeer, ChoiceGroupPanel, SettingText, SettingTextAutomationPeer, TextBlock, TextBlockAutomationPeer, WrapPanel

### Community 763 - "NarrowSearchBox"
Cohesion: 0.67
Nodes (4): SearchText, NarrowSearchBox, SearchBox, TextBox

### Community 764 - "0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page"
Cohesion: 0.29
Nodes (6): 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page, Alternatives considered, Consequences, Context, Decision, References

### Community 765 - "0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes"
Cohesion: 0.50
Nodes (3): 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes, Consequences, Decision

### Community 766 - "Velopack packaging (folio-4x5.1)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred (each item: what, why, Beads id), Known issues, Results (worktree agent run; the orchestrator has not re-run them), Velopack packaging (folio-4x5.1)

### Community 767 - "0512. Inventory of host edits and how each meets a racing keystroke"
Cohesion: 0.50
Nodes (3): 0512. Inventory of host edits and how each meets a racing keystroke, Decision, Known gap

### Community 770 - "Folio.PreviewHandler.Tests.csproj"
Cohesion: 0.18
Nodes (8): net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 771 - "Find in Files UI stall (folio-00c)"
Cohesion: 0.50
Nodes (4): Built, Find in Files UI stall (folio-00c), Known issues, Results (worktree agent run; the orchestrator has not re-run them)

### Community 772 - "IpcException"
Cohesion: 0.25
Nodes (10): AutomationConnectionRefusedException, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException (+2 more)

### Community 773 - "0355. Changed lines from the applied ranges; rendered blocks marked by source-line intersection after the render of that version"
Cohesion: 0.50
Nodes (3): 0355. Changed lines from the applied ranges; rendered blocks marked by source-line intersection after the render of that version, Consequences, Decision

### Community 774 - "0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user"
Cohesion: 0.11
Nodes (17): 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user, Alternatives considered, Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity, Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme, Consequences, Context, Decision, Decision (+9 more)

### Community 775 - "Fixture"
Cohesion: 0.33
Nodes (3): DocumentTabViewModel, WindowViewModel, Fixture

### Community 776 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 778 - "UserContentFiles"
Cohesion: 0.14
Nodes (9): IReadOnlyDictionary, Dictionary, IEnumerable, IEnumerator, KeyValuePair, long, string, AnyType (+1 more)

### Community 780 - "Form"
Cohesion: 0.67
Nodes (3): IsEditable, Form, StackPanel

### Community 781 - ".Ten_thousand_matches_stream_into_the_shown_panel_without_blocking_the_UI_thread"
Cohesion: 0.24
Nodes (7): DependencyObject, double, Fact, FrameworkElement, string, Task, FindInFilesPanelTests

### Community 782 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 783 - "0284. A relative link's `#fragment` reveals the heading, through `editor.action`"
Cohesion: 0.40
Nodes (4): 0284. A relative link's `#fragment` reveals the heading, through `editor.action`, Consequences, Context, Decision

### Community 784 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 785 - ".Picture"
Cohesion: 0.33
Nodes (4): PictureSize, ReadOnlySpan, InlineData, Theory

### Community 786 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 787 - "Pre-install confirm screen (folio-4x5.13)"
Cohesion: 0.50
Nodes (4): Built, Not verified yet, Pre-install confirm screen (folio-4x5.13), Results (worktree agent run; the orchestrator has not re-run them)

### Community 788 - "Description"
Cohesion: 0.67
Nodes (3): Row.Description, Description, SettingText

### Community 789 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 790 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 791 - "UserControl"
Cohesion: 0.20
Nodes (9): DetailsLabel, HasDetails, RevealError, ShowDetailsCommand, UserControl, VisibleWhen, Detail, DismissCommand (+1 more)

### Community 792 - "Header"
Cohesion: 0.67
Nodes (3): Header, NavPane, DockPanel

### Community 793 - "0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page"
Cohesion: 0.40
Nodes (5): 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page, Amendment 2026-12-10 (ADR 0407; folio-s47), Consequences, Context, Decision

### Community 794 - "0713. Render report: a `render.report` bridge request read from the preview DOM"
Cohesion: 0.40
Nodes (4): 0713. Render report: a `render.report` bridge request read from the preview DOM, Consequences, Context, Decision

### Community 796 - "RegionAutomationPeer"
Cohesion: 0.20
Nodes (5): Border, AutomationControlType, AutomationPeer, Region, RegionAutomationPeer

### Community 798 - "Root"
Cohesion: 0.67
Nodes (3): Root, TopBar, Grid

### Community 802 - "Folio.Setup.Tests"
Cohesion: 0.20
Nodes (4): Folio.Setup.Tests, IPayloadSource, Stream, BytesPayload

### Community 803 - ".Format"
Cohesion: 0.31
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 804 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 805 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 806 - "IFolioDisplay"
Cohesion: 0.38
Nodes (5): CancellationToken, IReadOnlyList, Task, TimeSpan, IFolioDisplay

### Community 807 - "0331. Maps: static, inline data only, properties as plain text, checked input with limits"
Cohesion: 0.40
Nodes (4): 0331. Maps: static, inline data only, properties as plain text, checked input with limits, Consequences, Context, Decision

### Community 808 - "0379. Folio.Snap rejects a capture that has no WPF chrome"
Cohesion: 0.40
Nodes (4): 0379. Folio.Snap rejects a capture that has no WPF chrome, Consequences, Context, Decision

### Community 809 - "folio on PATH (folio-4x5.3)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, folio on PATH (folio-4x5.3), Known issues, Package (version `0.0.1-local.20261211061700`, with the launcher)

### Community 814 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 815 - "0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request"
Cohesion: 0.40
Nodes (5): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified

### Community 816 - ".Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts"
Cohesion: 0.31
Nodes (5): AutomationElement, Fact, string, Window, HtmlPreviewUiTests

### Community 817 - "Fixture"
Cohesion: 0.22
Nodes (7): ActivationWindow, Fixture, IInputElement, List, Menu, MenuItem, Fixture

### Community 818 - "First-run Welcome and opt-in PATH (folio-4x5.12)"
Cohesion: 0.50
Nodes (4): Built, First-run Welcome and opt-in PATH (folio-4x5.12), Not verified yet, Results (worktree agent run; the orchestrator has not re-run them)

### Community 819 - "Workspace folder tree (folio-y2u.1)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-y2u.1 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Workspace folder tree (folio-y2u.1)

### Community 820 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

### Community 821 - ".QueryScheduling"
Cohesion: 0.31
Nodes (3): Competitors, ReadyThreads, ReadOnlySpan

### Community 822 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 823 - "0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`"
Cohesion: 0.40
Nodes (4): 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`, Consequences, Context, Decision

### Community 824 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 825 - "UserContentLockdown"
Cohesion: 0.22
Nodes (6): CoreWebView2ContextMenuItem, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2Settings, FrozenSet, IList, UserContentLockdown

### Community 826 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 827 - "PathPolicy"
Cohesion: 0.28
Nodes (4): PathPolicy, StringComparer, InlineData, Theory

### Community 828 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 829 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 830 - "SuspensionTests"
Cohesion: 0.47
Nodes (4): Fact, Task, TimeSpan, SuspensionTests

### Community 831 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 832 - "BridgeGenTests"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, BridgeGenTests

### Community 833 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 834 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 835 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 836 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 837 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 838 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 839 - "0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates"
Cohesion: 0.40
Nodes (4): 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates, Consequences, Context, Decision

### Community 840 - "0805. The HTML view's live reload pauses above the preview limit"
Cohesion: 0.40
Nodes (4): 0805. The HTML view's live reload pauses above the preview limit, Consequences, Context, Decision

### Community 841 - ".ShellRenderedAsync"
Cohesion: 0.46
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 842 - "0807. Large preview patches run in time slices; a first render shows its top while the rest is built"
Cohesion: 0.40
Nodes (4): 0807. Large preview patches run in time slices; a first render shows its top while the rest is built, Consequences, Context, Decision

### Community 843 - ".Create"
Cohesion: 0.25
Nodes (4): ILogger, ShellIntegrationPolicy, InlineData, Theory

### Community 844 - ".IsInMenu"
Cohesion: 0.32
Nodes (3): DependencyObject, IInputElement, KeyboardFocusChangedEventArgs

### Community 845 - "WelcomeWindow"
Cohesion: 0.29
Nodes (5): EventArgs, RoutedEventArgs, WelcomeWindow, TaskCompletionSource, WelcomeWindowPresenter

### Community 846 - "BridgeEnums.g.cs"
Cohesion: 0.46
Nodes (3): ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire

### Community 847 - "Type"
Cohesion: 0.39
Nodes (4): Type, Direction, DirectionJsonConverter, DirectionWire

### Community 848 - "Utf8JsonReader"
Cohesion: 0.39
Nodes (4): Utf8JsonReader, Kind, KindJsonConverter, KindWire

### Community 849 - "Utf8JsonWriter"
Cohesion: 0.39
Nodes (4): Utf8JsonWriter, ErrorCode, ErrorCodeJsonConverter, ErrorCodeWire

### Community 850 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 851 - "0281. A task toggle is one Monaco edit, verified against the buffer"
Cohesion: 0.50
Nodes (3): 0281. A task toggle is one Monaco edit, verified against the buffer, Alternatives rejected, Decision

### Community 852 - "0612. Print and PDF scope: Markdown only for 1.0 work so far"
Cohesion: 0.50
Nodes (4): 0612. Print and PDF scope: Markdown only for 1.0 work so far, Consequences, Context, Decision

### Community 853 - "DiffKind"
Cohesion: 0.39
Nodes (4): DiffKind, DiffKindJsonConverter, DiffKindWire, DiffStatePayload

### Community 854 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 855 - "ErrorSource"
Cohesion: 0.39
Nodes (4): ErrorSource, ErrorSourceJsonConverter, ErrorSourceWire, ErrorReportPayload

### Community 856 - "Surface"
Cohesion: 0.39
Nodes (4): Surface, SurfaceJsonConverter, SurfaceWire, ViewReadyPayload

### Community 857 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 858 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 859 - "4. Document model and ownership"
Cohesion: 0.29
Nodes (7): 4.1 Decision: Core owns the authoritative document; Monaco is the in-page linearization point, 4.2 The text buffer and exact preservation, 4.3 Save path, end to end, 4.4 Change-detection path, end to end (SPEC 5.4), 4.5 Large files, 4.6 Workspace enumeration, Find in Files and Quick Open (SPEC 5.7, M5), 4. Document model and ownership

### Community 860 - "enum"
Cohesion: 0.29
Nodes (7): host, redo, undo, user, enum, type, ChangeOrigin

### Community 861 - ".Configure"
Cohesion: 0.38
Nodes (3): IEnumerable, Menu, IEnumerable

### Community 862 - "JsonSerializerOptions"
Cohesion: 0.33
Nodes (3): JsonSerializerOptions, ThemeModeJsonConverter, ThemeModeWire

### Community 863 - "DiffCloseReason"
Cohesion: 0.48
Nodes (3): DiffCloseReason, DiffCloseReasonJsonConverter, DiffCloseReasonWire

### Community 864 - "LogLevel"
Cohesion: 0.48
Nodes (3): LogLevel, LogLevelJsonConverter, LogLevelWire

### Community 865 - "Milestone"
Cohesion: 0.48
Nodes (3): Milestone, MilestoneJsonConverter, MilestoneWire

### Community 866 - "PageKind"
Cohesion: 0.48
Nodes (3): PageKind, PageKindJsonConverter, PageKindWire

### Community 867 - "RenderReportState"
Cohesion: 0.48
Nodes (3): RenderReportState, RenderReportStateJsonConverter, RenderReportStateWire

### Community 868 - ".TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched"
Cohesion: 0.29
Nodes (6): Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests, Trait

### Community 869 - "M3 External change detection  (status: gate passed, tag m3, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M3 results, Known issues, M3 External change detection  (status: gate passed, tag m3, 2026-12-10)

### Community 870 - "Copy rendered selection as rich text (folio-u6y.3)"
Cohesion: 0.33
Nodes (6): Built, Copy rendered selection as rich text (folio-u6y.3), Decisions (ADR links, owner decisions), Deferred (Beads follow-ups, discovered from folio-u6y.3), Known issues, Results (folio-u6y.3 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 871 - "ImageAssets"
Cohesion: 0.33
Nodes (5): HashSet, int, long, string, ImageAssets

### Community 872 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 873 - "FakeSurface"
Cohesion: 0.47
Nodes (4): CancellationToken, FrameworkElement, Task, FakeSurface

### Community 874 - ".Index"
Cohesion: 0.40
Nodes (4): DependencyObject, Dictionary, Fact, WelcomeWindowLoadTests

### Community 875 - "Make Folio the default (folio-4x5.14)"
Cohesion: 0.40
Nodes (5): Built, Make Folio the default (folio-4x5.14), Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 878 - "BridgeException"
Cohesion: 0.40
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 879 - "CountingTransport"
Cohesion: 0.40
Nodes (4): CancellationToken, int, ValueTask, CountingTransport

### Community 880 - "ConnectedPair"
Cohesion: 0.40
Nodes (4): NamedPipeClientStream, NamedPipeServerStream, ValueTask, ConnectedPair

## Knowledge Gaps
- **3368 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+3363 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **46 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `CommandTests`, `SpareEditorTests`, `Host`, `DialogService`, `WaitTracker`, `Folio.Core.Preview`, `ContentZoomTests`, `IDialogService`, `.Post`, `TextDocument`, `.NewDocument`, `CopyRichTextTests`, `PrintExportTests`, `HtmlPreviewTests`, `DisplaySettingsTests`, `WorkspaceFileOperationsTests`, `BridgeSessionContentTests`, `PasteImageTests`, `MainWindow`, `DisplayHost`, `TabEditor`, `HtmlExportTests`, `.ApplyEdits`, `EditorWebView`, `.OpenDocumentAsync`, `SessionStore`, `DocumentTabControl`, `EncodingAndLineEndingTests`, `Folio.Core.Bridge.Protocol`, `Folio.Core.Documents`, `BridgeSessionHostEditRaceTests`, `LinkOpenOutcome`, `SettingsViewModel`, `BannerScene`, `WindowViewModel`, `TabEditorTests`, `IEditorPageLink`, `.SaveAsync`, `Folio.Core.Settings`, `ExternalChangeViewModel`, `AppViewModel`, `Folio.Core.Watching`, `DocumentEncoding`, `FindInFilesViewModel`?**
  _High betweenness centrality (0.028) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `.ConnectAsync`, `TestUiThread`, `IDialogService`, `TextDocument`, `CopyRichTextTests`, `IUiDispatcher`, `PrintExportTests`, `CommandRegistry`, `BridgeSessionContentTests`, `.RunAsync`, `IAsyncDisposable`, `PasteImageTests`, `BridgeEndpoint`, `TabEditor`, `BridgeSessionReopenRaceTests`, `.BuildAsync`, `BridgeEnums.g.cs`, `HtmlExportTests`, `BridgeRecords.g.cs`, `EditorViewState`, `Folio.Core.Bridge.Protocol`, `EditorHostContext`, `BridgeSessionHostEditRaceTests`, `IDisposable`, `BridgeSessionDiffTests`, `IEditorPageLink`?**
  _High betweenness centrality (0.026) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `WaitTracker`, `AutosaveService`, `SettingsStore`, `IWorkspaceShell`, `.StartAsync`, `.Register`, `.Post`, `IDialogService`, `IClipboard`, `ExternalChangeService`, `IUiDispatcher`, `WelcomeInstallInfo`, `CommandRegistry`, `WorkspaceFileOperationsTests`, `RecentStoreOptions`, `DisplayHost`, `FolioSettings`, `SessionCoordinator`, `.RenderPdfAsync`, `.OpenDocumentAsync`, `LinkOpenOutcome`, `IDisposable`, `SettingsViewModel`, `BannerScene`, `WindowViewModel`, `RecentStore`, `TabEditorTests`, `WelcomeViewModel`, `DocumentTabViewModel`, `Folio.Core.Settings`, `UpdateCoordinator`?**
  _High betweenness centrality (0.024) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _3368 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.08 - nodes in this community are weakly interconnected._
- **Should `Folio for AI agents: `folio mcp`` be split into smaller, more focused modules?**
  _Cohesion score 0.125 - nodes in this community are weakly interconnected._
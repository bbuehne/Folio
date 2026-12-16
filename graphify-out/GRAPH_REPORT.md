# Graph Report - Folio  (2026-12-16)

## Corpus Check
- 1513 files · ~1,358,720 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 22241 nodes · 51766 edges · 940 communities (890 shown, 50 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 4600 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `99168dd2`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Folio for AI agents: `folio mcp`
- SnapIntegrationTests
- compilerOptions
- Folio.Core.Tests.csproj
- ReleaseNotesTests
- generate-large.mjs
- devDependencies
- Folio: standing rules for agents
- ReferenceRulesTests
- 0009. Installer and updates: Velopack
- Execution plan
- .Advance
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
- mermaidPolicy.ts
- markdownIsolation.test.ts
- README.md
- .StartWatching
- playwright.config.ts
- bridge
- markdown/README.md
- render/README.md
- views/README.md
- vitest.config.ts
- largefile/README.md
- eslint.config.mjs
- explorerPreview/main.ts
- 0011. pnpm as the package manager for Folio.Web
- 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI
- 0013. Tectonic: download a pinned release on first use, verify SHA-256
- 0014. Core owns the authoritative document; Monaco is the in-page linearization point
- 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save
- PreviewFindBar
- 0018. One WebView2 per tab, created lazily, with a spare and suspension
- 0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core
- 0020. Separate WebView2 user data folder (not a profile) for user content
- EditorKeyboard
- HtmlViewKeys
- 0023. Bridge protocol: TypeScript types are the source; C# records are generated
- 0024. Bridge messages capped at 1 MiB; larger payloads are chunked
- FindTests
- 0026. Persistence: settings roaming, state and caches local, one override for tests
- 0027. Single-instance identity includes user, data dir and elevation
- 0028. Folio.Snap drives the app over the instance pipe behind --automation
- 0029. Layering is enforced by target frameworks and a reflection test
- 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range
- .CreateStore
- bridge/protocol.ts
- .RunAsync
- .Run
- CurrentUserPipe
- monacoAdapter.ts
- .NewIdentity
- CommandLineParserTests
- DisplayHost
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- EditorHostService
- client.ts
- PdfPreviewView
- SessionCoordinator
- .TryDelete
- FindInFilesRun
- session.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- .Find
- EditorWebView
- .Format
- BridgeSession
- viewer.ts
- toHast.ts
- .Create
- .NewDocument
- SessionStore
- SnapStepTests
- preview.ts
- .LoadAsync
- LatexPreviewSession
- FolioActivationWatcher
- ReleaseNotesFlowTests
- properties
- SnapDrive
- DocumentCodecTests
- asyncBlocks.ts
- SettingsViewModel
- Window
- CrashHandler
- RecentStore
- TabEditorTests
- RenderReport
- FakeDialogs
- TextDocument
- DocumentTabViewModel
- findCommands.ts
- DocumentDataFilesTests
- .SaveAsync
- SettingsWindowStructureTests
- HtmlPreviewSessionTests
- FocusRegionsTests
- BridgeMessages
- ExternalChangeViewModel
- AppViewModel
- CommandPaletteWindow
- FileChangeMonitor
- docId
- WebViewBridgeTransport
- exporter.test.ts
- .Add
- JumpListTests
- .Resolve
- DocumentEncoding
- PlacementRect
- CommandTests
- SnapRunner
- dependencies
- .Snapshot
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- .Dispose
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- PrintJobChoicesTests
- IpcMessages.cs
- harness.ts
- JumpListService
- Pipeline
- mapDraw.ts
- AutosaveService
- decisions/README.md
- SettingsSchema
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
- Folio.Core.Paths
- SessionRestoreTests
- EngineHarness
- snapshots.spec.ts
- UserStyleStoreTests
- .RunMs
- AutomationHost
- .MakeNonActivating
- LivePreview
- Folio.App.Wpf.Tests
- CaptureNativeMethods
- vega.test.ts
- .ReadFrameAsync
- QuickOpenWindow
- Window
- SpareWebViewMeasurementTests
- .WriteAllBytes
- WorkspaceViewModel
- properties
- renderer.ts
- properties
- LowIntegrity
- TransferRef
- DiffView
- PrimaryShell
- BridgeSessionContentTests
- HtmlDocumentExport
- EditorHelpersTests
- PasteImageTests
- HtmlNetworkPathTests
- ClipboardRetryTests
- MainWindow
- .ComputeEdits
- NativeMethods
- ForwardedShortcut
- ReplaceRenameCollisionTests
- HtmlDocumentExportTests
- SettingsCatalog
- .SaveNew
- RecordingLoggerFactory
- FrameworkImageWarmup
- ReplaceInFilesTests
- .BuildAsync
- ReplaceInFilesViewModelTests
- .Harness
- NativeStack
- .OpenDirtyReadOnlyAsync
- .Extract
- ShellIntegrationFollower
- SettingsStore
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- TabColor
- FolioApp
- BootstrapperTests
- .EnsureInstalledAsync
- ExternalChangeServiceTests
- DocFlushResult
- WindowsRegistryAccess
- BridgeSessionHostEditRaceTests
- properties
- Folio.Core.Session
- TabColorTests
- .Serialize
- BannerScene
- IRegistryAccess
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
- WorkspaceTreeViewItem
- ShellIntegrationTests
- WorkspaceViewModelTests
- HighlightedText
- FolioMcpTools
- .Normalize
- SetupArgumentsTests
- OutlinePanel
- SelfSaveSuppressor
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- LatexPreviewSessionTests
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- .FetchAsync
- reload.spec.ts
- Window
- ConfirmScreenTests
- properties
- Folio.Core.Settings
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
- RootBuild
- 0124. Editor page: render-complete signal, themes, settings and read-only
- 0140. Tab drag: reorder, tear off, move between windows
- 0141. A moved tab's old editor hands over its last edits before it is disposed
- 0165. Command palette in the WPF shell
- Folio.ViewModels.Shell
- .PathsIn
- WorkspaceFileOperationsTests
- .Resolve
- NativeMethods
- BridgeSessionReloadTests
- FindInFilesViewModel
- 0142. Host edits to a suspended editor page: verified with Monaco
- version
- 0181. A folder on the command line says folders open in a later version
- Rect
- 0200. LaTeX is out of the initial release
- .Register
- ContentPolicy
- .OpenFolderAsync
- ResourceDictionary
- Folio.Snap
- BridgeSessionReopenRaceTests
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- src/main.ts
- LinkOpenOutcome
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- DialogService
- PreviewHandlerProcessTests
- WorkspaceTreeLister
- .HasVisibleChild
- TectonicLogParser
- PdfViewChannel
- tokenizeAbbrDefinition
- .EnumerateCore
- Folio.UiTests
- TestWorkspace
- TabColorDialogViewModel
- DefaultViewModeTests
- Folio.Core.Documents
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- PreviewHandlerUnitTests
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- WorkspaceFileIndex
- BridgeSessionDiffTests
- ReplaceInFilesViewModel
- QuietStartFocusTests
- FakeFileSystem
- keyboard.ts
- List
- WebViewHostWindow
- FolioSettings
- .CreateKeyBindings
- package.json
- properties
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- .Parse
- .Normalize
- TestUiThread
- UserControl
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- TextSearcher
- 0217. Bidirectional scroll sync and preview scroll preservation
- LatexEngineViewModel
- EditorKeyRouterTests
- UserContentTests
- QuickOpenViewModel
- helpers.ts
- IDisposable
- IAsyncDisposable
- FuzzyMatcherTests
- FileChangeMonitorTests
- ChromeCheckTests
- TabHost
- .From
- 0310-chart-data-files-through-a-bridge-request.md
- 0825-replace-in-files.md
- .ResolveAllowedAsync
- IExternalLauncher
- .Dispose
- Folio.Core.Preview
- LaunchOptions
- vite.config.ts
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- NativeTests
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .ReadAllBytes
- HtmlPreviewView
- FolioMcpToolsTests
- csv/table.ts
- SettingCardAutomationPeer
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- patch.ts
- PaneWindow
- FolderWatchTests
- .Post
- WpfClipboard
- CommandPaletteFilter
- StaLoop
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- .Create
- .Run
- FakeDisplay
- CopyRichTextTests
- DisplayCheckTests
- HtmlExportTests
- ClipboardImageBlockTests
- WhatChanged
- UiaDriver
- SettingsWindow
- HtmlPreviewTests
- BridgeTestPage
- UiLatencyProbe
- LatexSources
- DefaultAppViewModelTests
- PdfViewTests
- Performance
- ActivationChokePointTests
- .Create
- csv/README.md
- ExternalChangeService
- CrashDiagnosticsTests
- CommandRegistry
- QuietStart
- .StartAsync
- ExportResources
- BackgroundPrimaryLaunchTests
- Win32ClipboardWriter
- Win32ClipboardReader
- PdfExportFileTests
- EditorHostContext
- CommandPaletteTests
- .Only_the_selected_tab_shows_the_accent_bar
- SettingCard
- IShellItem
- IFileOperation
- .CopyFixtures
- Task
- nodes.ts
- TemplatePartNames
- TabColorTests
- RenderProbe
- DocumentChangeStateMachineTests
- .RewriteAsync
- .Dispose
- RequestBlocker
- IDefaultAppsLauncher
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- HtmlFindViewModel
- mermaidElk.ts
- mermaidKatex.ts
- IClipboard
- ExportCss
- RichClipboard
- AutosaveStatusTests
- EncodingAndLineEndingTests
- micromark-util-resolve-all
- UserContentScriptsTests
- InterfaceScaling
- unified
- .Remove
- topojson-client
- .Choose
- DocumentTabControl
- InstallLayoutTests
- 2. Proposed design
- LoopbackHttpServer
- PreserveSig
- richCopy.test.ts
- e2e/preview.spec.ts
- topojson-client.d.ts
- .Rich_text_written_while_the_clipboard_is_held_briefly_puts_html_rtf_and_text_after_the_hold
- outlinePanel.ts
- UpdateOffer
- ClipboardHolder
- DisplayTab
- .A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture
- Window
- TabEditor
- FakeConfirmation
- WelcomeInstallInfo
- LatexBuildServiceTests
- BridgeSessionZoomTests
- Decision
- DisplayEndpoint
- BrowserFreezer
- IAutomationHandler
- SemanticVersion
- TestUpdateService
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- urlPolicy.ts
- TestApp
- NativeMethods
- DocumentFolderFilesLoadTests
- 0342. Polling fallback and poll-only network and WSL paths
- RecoveryNoticeViewModel
- AutosaveStatusViewModel
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- Folio.PreviewHandler.Interop
- AutomationPopups
- ShellActivation
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- .WriteSettings
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- DefaultAppViewModel
- Window
- .RenderPdfAsync
- .Check
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- SnapCommandStepTests
- .Replace_preview_and_summary_render_with_named_rows_and_live_regions
- .SetRichTextAsync
- .IsLight
- themes.spec.ts
- TestOutputLogger
- ViewSettingsTests
- navigate.ts
- VelopackUpdateService
- PreviewSession
- outline/extract.ts
- .FitTo
- BackgroundPrimaryProcess
- .Post
- UpdateDownloadTests
- RecentStoreOptions
- TectonicCompiler
- Button
- styleContrast.ts
- PrintExportTests
- .TopMenu
- UninstallCleanupTests
- UserControl
- WelcomeViewModel
- DisplaySettingsTests
- ShellRecycleBin
- IWorkspaceFileSystem
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second
- 0824-find-and-replace-in-the-open-document.md
- ResourceDictionary
- BridgeMessageType
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- DefaultAppBanner
- Task
- .HostFor
- HandlerClient
- CommandPaletteViewModel
- 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle
- 0532. view.reveal selects a range: optional endLine and endColumn
- syntaxMathText.ts
- PreviewWebView
- TabColorService
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- PrintSettingsTests
- .StartAsync
- DisplayProtocolTests
- ViewMode
- 0513. Reopening the page from Core reads and folds the page's text first
- DefaultAppsTests
- FakePage
- UpdatePolicyTests
- 0521. Workspace file operations never overwrite
- 0522. Delete moves to the Recycle Bin only, through IFileOperation
- 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice
- ResetPageButton
- 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script
- 0534. View > Toggle Outline: a host command and the view.toggleOutline event
- MenuAccessKeyTests
- Folio.UiTests
- AutomationCaptureTests
- .Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again
- FakeDispatcher
- AppPaths
- WorkspaceFileIndexTests
- .Classify
- SnapManifest
- Build Spec: Folio, a Windows document viewer/editor
- FakeReporter
- .Parse
- .Parse
- grammars.ts
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- Host
- ConsoleAndDialogReporter
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- HtmlDocumentExportTests
- required
- SettingsWindowLoadTests
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- WindowsTextScale
- Program
- ChromeGuardTests
- ComSecurity
- ShellKeyMap
- UserControl
- IShellItem
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- 0611. Print the export document in a hidden, locked-down WebView2
- .Register
- required
- SettingRowViewModel
- FakeUpdateService
- PreviewTheme
- WindowPlacementStoreTests
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- .RunAsync
- 6. Bridge v1 protocol
- AppWebEnvironment
- DefaultAppBannerTests
- definitions
- .Fails
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0321. Playwright snapshot tests over the fixtures
- UpdateDownloadViewModel
- 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view
- find.spec.ts
- .ListIn
- M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)
- 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme
- .Compute
- FindInFilesPanel
- UpdateDownloadBar
- StatusZoomButton
- .Register
- OwnedWindowCaptureTests
- Folio.Cli.Tests.csproj
- StalledTimerClock
- .Parse
- DocumentObserver
- 0816. Framework images are paged in off the UI thread after startup
- ResultsTree
- M4 HTML  (status: gate passed, tag m4, 2026-12-10)
- 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB
- PageList
- Releasing Folio
- 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text
- .ReadFile
- .ConnectAsync
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- .Build
- .RunAsync
- Contributing to Folio
- Self-contained HTML export (folio-u6y.2)
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- NativeClipboard
- FileChangeMonitorDependencyWatcher
- Folio user guide
- TabColorStore
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- DocumentFolderFilesTests
- construct
- folio on PATH (folio-4x5.3)
- UserControl
- Folio
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- DisplayProtocol
- htmlDocumentExport.spec.ts
- KnownFolders
- PathPolicy
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- 0332. The map scope allowlist
- 0292. What a document may configure in Mermaid
- ProcessIntegrity
- WindowsAssociationQuery
- 0712. MCP tool schemas and error shapes
- .PdfFillColours
- .TryNormalize
- index.ts
- enum
- M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)
- csvReload.spec.ts
- Program
- 0720. Per-user file associations and "Open with Folio": registered, never made the default
- 0721. Associations and the PATH entry point into `current\`, Velopack's stable location
- pdfView.spec.ts
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- Built-in MCP server (folio-8mi)
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH
- 0801. Performance budgets for v1 and how they are measured
- 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings
- ReleaseConfigurationTests
- Folio.Snap.csproj
- Folio.ViewModels.csproj
- 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside
- .Run
- 0822-release-notes-in-the-update-flow.md
- 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- .IsAppOrigin
- 0704. Releases are unsigned for now; how code signing plugs in
- 0705. Releases: manual workflow, draft first, SemVer from the workflow input
- 0706. The updater and the future preview handler
- Folio.Core.csproj
- compose_art.py
- FakeWindowManager
- 0723. Registry writes go through a seam; tests never reach the real hive
- 0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary
- M7 Windows integration and installer  (status: gate passed, tag m7, 2026-12-11; sections below the gate entry are per task)
- 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted
- Task
- HandlerServer
- Kind
- Security policy
- render
- Fixture
- Folio.UiTests.csproj
- Code signing policy
- 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- UserControl
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- 0216. Interim preview link and image policy until sanitization and remote content land
- QueryBox
- 0714. Display commands never take the foreground
- Folio.App.Wpf.csproj
- enum
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- .Build
- NarrowSearchBox
- 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page
- .A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- 0818. Free code signing through the SignPath Foundation
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- Folio.slnx
- WindowsShellChangeNotifier
- .WithServerAsync
- 0807. Large preview patches run in time slices; a first render shows its top while the rest is built
- 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user
- 0320. Render-complete waits for the images of the render
- 0324. The host confirms the page's render state before a capture
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- AnyType
- plates/README.md
- Form
- 0612. Print and PDF scope: Markdown only for 1.0 work so far
- 0221. Line-ending conversion and the page's model EOL
- 0390. Raw HTML with an author background and no colour gets a contrasting text colour
- .Map
- Gesture
- 0808. Settings window: pages, search, Changed filter and reset to default
- Folio 0.9.3 beta
- Folio 0.9.4 beta
- 0805. The HTML view's live reload pauses above the preview limit
- .AcquireAsync
- 0813. Document-folder images are read into memory and closed before the response is set
- Header
- IFolioDisplay
- IEditorPageLink
- UserControl
- WorkspaceTreeView
- BridgeReceiveMemoryTests
- Root
- IpcException
- 0817. Snap runs under a temporary drive letter
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- ReleaseNotesViewer
- Folio 0.9.5 beta
- PreviewServices
- .OpenMatchAsync
- .Show
- FolioWindowScale
- RegionAutomationPeer
- Changelog
- ContentScroll
- ItemPeer
- NavColumn
- LatexProblemList
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0182. Prune the recent list after first paint, on the thread pool
- ChoiceGroupPanel
- BridgeRecords.g.cs
- 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1
- fragment.ts
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- LatexBuildBar
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- .Create
- ApplyReplaceButton
- ShellRecycleBinTests
- Make Folio the default (folio-4x5.14)
- .Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file
- SummaryList
- .Main
- Folio.Core.Watching
- 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts
- hast-util-from-html
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- LatexErrorPanel
- 0826. Update download progress: a bar under the menu, with Cancel
- 0341. Self-save suppression: registration before the write, no time window after it
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0542. Quick Open without a folder: recent files and Open Folder
- 0235. Content policy bridge messages and the page's typed `request()`
- 0131. BridgeSession: how Core and the editor page stay in step
- Folio 0.9.0 beta
- 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported
- 0201. LaTeX is back in scope
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- .RunAsync
- 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace
- FindInFilesFileViewModel
- Copy rendered selection as rich text (folio-u6y.3)
- 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped
- 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source
- mdast-util-math
- .Each_named_bar_is_in_the_automation_tree
- Progress
- LatexPdfUiTests
- micromark-extension-math
- micromark-util-character
- AutomationProtocol
- .Populate
- remark-parse
- 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- Explorer preview pane (folio-4x5.4)
- 0806. The host reads chunked page payloads as UTF-8 without pooled buffers
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- Zoom and interface size (folio-4x5.16)
- 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio
- winget manifest for Folio
- Folio 0.9.1 beta
- Folio.Setup.Tests.csproj
- 0360. The change banner and the tab marker
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- Task
- FakeBuilds
- 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)
- 0322. Snapshot baselines are compared in CI with a tolerance
- Folio 0.9.6 beta
- mdast-util-definition-list
- .TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched
- .Apply
- 0543. Quick Open command, shortcut and window
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates
- Default view: rendered (folio-4x5.15)
- 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel
- hast-util-to-html
- 0601. HTML export images: page tokens, embedded by the host under the preview's own rules
- sources/README.md
- 0819. Folio on winget
- monaco-editor
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- mermaid
- .Convert
- Folio 0.9.2 beta
- IpcProtocol
- ProjectRoot.cs
- vite.pdfview.config.ts
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- .Index
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- 0523. Live tree updates: one folder watch per workspace, routed by root
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- Node
- 0713. Render report: a `render.report` bridge request read from the preview DOM
- Background primary never takes focus (folio-cat)
- JsonSerializerContext
- .CaptureComposed
- BannerPeer
- BannerPeer
- BarPeer
- Peer
- NullToCollapsed
- BridgeException
- CountingTransport
- FakeQuery
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- github-slugger
- 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting
- 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility
- 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted
- First-run Welcome and opt-in PATH (folio-4x5.12)
- .GetPageRegionsAsync
- .GetPageRegionsAsync
- AutomationPeer
- Row
- BridgeConstants.g.cs
- CommandIds.cs
- mdast-util-to-hast
- micromark-util-symbol
- remark-gfm
- shiki
- vega-interpreter
- vega-lite
- yaml

## God Nodes (most connected - your core abstractions)
1. `Window` - 256 edges
2. `DocumentTabViewModel` - 194 edges
3. `AppViewModel` - 136 edges
4. `BridgeSession` - 133 edges
5. `TextDocument` - 118 edges
6. `Folio.Core.Documents` - 112 edges
7. `HtmlPreviewView` - 111 edges
8. `Folio.ViewModels.Shell` - 97 edges
9. `Folio.Core.Settings` - 88 edges
10. `PdfPreviewView` - 86 edges

## Surprising Connections (you probably didn't know these)
- `BridgeTestPage` --references--> `DiffOpenPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `BridgeTestPage` --references--> `ClipboardRichSelectionPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `FakeSurface` --implements--> `IAutomationSurface`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/AutomationCaptureTests.cs → src/Folio.App.Wpf/Automation/AutomationSurfaces.cs
- `Fixture` --references--> `List`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/EditorKeyboardTests.cs → src/Folio.App.Wpf/Controls/LatexErrorPanel.xaml

## Import Cycles
- None detected.

## Communities (940 total, 50 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.06
Nodes (33): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+25 more)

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

### Community 6 - "ReleaseNotesTests"
Cohesion: 0.10
Nodes (14): GeneratedRegex, IEnumerable, int, IReadOnlyList, Regex, Uri, ReleaseNotes, VersionNotes (+6 more)

### Community 7 - "generate-large.mjs"
Cohesion: 0.07
Nodes (28): Article, ADR-0807, Observed, cache, dir, generateDocument(), generateMarkdown(), percentile() (+20 more)

### Community 8 - "devDependencies"
Cohesion: 0.05
Nodes (37): ajv, @axe-core/playwright, eslint, @eslint/js, globals, happy-dom, jsdom, micromark-util-types (+29 more)

### Community 9 - "Folio: standing rules for agents"
Cohesion: 0.12
Nodes (16): Agent Context Profiles, Beads (bd 1.2.2), Beads Issue Tracker, Build and test, Commits, File preservation (SPEC 5.3, 9.9), Folio: standing rules for agents, Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes) (+8 more)

### Community 10 - "ReferenceRulesTests"
Cohesion: 0.08
Nodes (17): Assembly, Folio.Architecture.Tests, SourceFile, ArchitectureRules, MemberData, Theory, TheoryData, FileMetadataTests (+9 more)

### Community 11 - "0009. Installer and updates: Velopack"
Cohesion: 0.29
Nodes (6): 0009. Installer and updates: Velopack, Alternatives considered, Consequences, Context, Decision, References

### Community 12 - "Execution plan"
Cohesion: 0.22
Nodes (8): 1. Beads layout, 2. Graphify, 3. Who does what (subagent model policy), 4. Parallelism, 5. Subagent brief template, 6. Gates, 7. Known risks to watch, Execution plan

### Community 13 - ".Advance"
Cohesion: 0.23
Nodes (11): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+3 more)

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

### Community 24 - "mermaidPolicy.ts"
Cohesion: 0.05
Nodes (50): dedupeGanttAxisTicks(), ADR-0391, Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID, filterValue() (+42 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "README.md"
Cohesion: 0.20
Nodes (5): Agent instructions, Artwork, Development and test only (not shipped), License rule, Third-Party Notices

### Community 27 - ".StartWatching"
Cohesion: 0.12
Nodes (15): IReadOnlyList, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs, Fact, InlineData, string, Task, Theory (+7 more)

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "explorerPreview/main.ts"
Cohesion: 0.04
Nodes (49): ADR-0266, app, asyncBlocks, codeTools, notice, pane, preview, rendered() (+41 more)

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

### Community 43 - "PreviewFindBar"
Cohesion: 0.05
Nodes (33): FindBarOptions, PreviewFindBar, ADR-0123, ADR-0824, BLOCK_TAGS, blockOf(), collectText(), CURRENT_HIGHLIGHT (+25 more)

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
Cohesion: 0.09
Nodes (13): ItemCollection, bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, IInputElement (+5 more)

### Community 48 - "HtmlViewKeys"
Cohesion: 0.10
Nodes (15): CoreWebView2ContextMenuItem, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2Settings, FrozenDictionary, FrozenSet, HashSet, IList (+7 more)

### Community 49 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 50 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 51 - "FindTests"
Cohesion: 0.09
Nodes (19): Actions, Pane, Query, string, ViewMode, DocumentFind, FindAction, FindPane (+11 more)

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

### Community 57 - ".CreateStore"
Cohesion: 0.09
Nodes (44): AsyncLocal, Expect, Scenario, Session, TimeSpan, SessionRestoreResult, CancellationToken, Fact (+36 more)

### Community 58 - "bridge/protocol.ts"
Cohesion: 0.03
Nodes (80): ADR-0024, ADR-0244, ADR-0407, ADR-0825, ApplyEditsReason, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload (+72 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (8): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionTests, Func

### Community 60 - ".Run"
Cohesion: 0.08
Nodes (17): Folio.Setup, IReadOnlyList, Answer, Bootstrapper, IConfirmation, ISetupRunner, int, ConfirmScreen (+9 more)

### Community 61 - "CurrentUserPipe"
Cohesion: 0.04
Nodes (59): ConnectedPair, GenericAce, MandatoryLabel, PipeSecurity, SafeAccessTokenHandle, SecurityAttributes, ServerProcess, CancellationToken (+51 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (51): ADR-0124, fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit (+43 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (41): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+33 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.12
Nodes (3): Fact, string, CommandLineParserTests

### Community 65 - "DisplayHost"
Cohesion: 0.14
Nodes (15): CancellationToken, Dispatcher, Func, IEnumerable, ILogger, IReadOnlyList, MainWindow, Shell (+7 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (35): IncomingPayload, PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel (+27 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (28): Payload, ValueTask, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion (+20 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorHostService"
Cohesion: 0.04
Nodes (37): Adopted, ColumnDefinition, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken (+29 more)

### Community 70 - "client.ts"
Cohesion: 0.03
Nodes (110): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+102 more)

### Community 71 - "PdfPreviewView"
Cohesion: 0.04
Nodes (39): Action, bool, Border, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment (+31 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.05
Nodes (34): Document, ILogger, string, Task, ShellSession, RecoveredBuffer, CancellationToken, Task (+26 more)

### Community 73 - ".TryDelete"
Cohesion: 0.20
Nodes (10): CancellationToken, Exception, FileStream, int, ReadOnlySpan, AtomicWriter, DocumentSaveException, SaveFailureReason (+2 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (24): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, Lock, Task (+16 more)

### Community 75 - "session.ts"
Cohesion: 0.04
Nodes (50): ADR-0050, ADR-0122, ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocFlushResult, DocGetTextResult (+42 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.09
Nodes (20): DateOnly, FileInfo, ILoggerProvider, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions (+12 more)

### Community 77 - "editing.ts"
Cohesion: 0.05
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.15
Nodes (11): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, Task, Theory (+3 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.12
Nodes (13): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+5 more)

### Community 81 - ".Find"
Cohesion: 0.11
Nodes (16): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, Fact, Window (+8 more)

### Community 82 - "EditorWebView"
Cohesion: 0.05
Nodes (36): Decorator, PageMessagesBefore, Policy, Uri, Action, bool, CancellationToken, CancellationTokenSource (+28 more)

### Community 83 - ".Format"
Cohesion: 0.13
Nodes (12): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter, EventId, Exception, Func (+4 more)

### Community 84 - "BridgeSession"
Cohesion: 0.04
Nodes (40): CorePush, EditorActionEventArgs, OutlineToggleEventArgs, Page, PageEdit, DocChangedPayload, BridgeSession, Action (+32 more)

### Community 85 - "viewer.ts"
Cohesion: 0.06
Nodes (49): channel(), start(), ADR-0203, WebViewChannel, clamp01(), clampPosition(), PageBox, readPosition() (+41 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - ".Create"
Cohesion: 0.18
Nodes (6): SettingsHarness, Fact, Func, JsonNode, Task, SettingsViewModelTests

### Community 88 - ".NewDocument"
Cohesion: 0.07
Nodes (16): CancellationToken, Task, Fact, InlineData, Task, Theory, AppViewModelTests, Fact (+8 more)

### Community 89 - "SessionStore"
Cohesion: 0.03
Nodes (66): JsonNode, JsonObject, JsonSerializerOptions, ReadOnlySpan, string, SessionJson, int, IReadOnlyDictionary (+58 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.14
Nodes (8): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair

### Community 91 - "preview.ts"
Cohesion: 0.03
Nodes (92): RenderReportProblem, TableBackend, CHANGE_HIGHLIGHT_MS, TaskToggleOutcome, TaskToggleRequest, AsyncBlockCounts, DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages() (+84 more)

### Community 92 - ".LoadAsync"
Cohesion: 0.12
Nodes (11): ReadOnlyMemory, DocumentEncodingException, EncodedDocument, EncodingFitReport, UnrepresentableCharacter, CancellationToken, Fact, InlineData (+3 more)

### Community 93 - "LatexPreviewSession"
Cohesion: 0.06
Nodes (29): LatexCompileResult, IEnumerable, IReadOnlyList, LatexDiagnosticItem, bool, byte, CancellationToken, CancellationTokenSource (+21 more)

### Community 94 - "FolioActivationWatcher"
Cohesion: 0.09
Nodes (19): GuiThreadInfo, LastInputInfo, bool, DateTime, Dictionary, HashSet, int, LibraryImport (+11 more)

### Community 95 - "ReleaseNotesFlowTests"
Cohesion: 0.21
Nodes (5): Fact, RecordingLauncher, string, Task, ReleaseNotesFlowTests

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "SnapDrive"
Cohesion: 0.11
Nodes (12): Fact, PathGuardTests, HashSet, IEnumerable, PathGuard, bool, Func, LibraryImport (+4 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.12
Nodes (8): Column, Line, Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - "asyncBlocks.ts"
Cohesion: 0.03
Nodes (73): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+65 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.07
Nodes (22): NumericParse, AsyncRelayCommand, bool, CultureInfo, DefaultAppViewModel, Dictionary, double, EventArgs (+14 more)

### Community 101 - "Window"
Cohesion: 0.01
Nodes (238): AllowRemoteContent, AskToMakeDefault, AutoReloadWhenClean, AutosaveDelayError, AutosaveDelayText, AutosaveEnabled, CanOpenSettingsFolder, CanOpenStylesheet (+230 more)

### Community 102 - "CrashHandler"
Cohesion: 0.07
Nodes (24): DispatcherUnhandledExceptionEventArgs, LoggerFactory, DateTimeOffset, Exception, Func, ILogger, int, string (+16 more)

### Community 103 - "RecentStore"
Cohesion: 0.13
Nodes (15): JsonArray, bool, CancellationToken, int, IReadOnlyList, JsonObject, long, object (+7 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.16
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RenderReport"
Cohesion: 0.13
Nodes (12): RenderReport, CancellationToken, Task, CancellationToken, Task, RenderReports, DocumentTabViewModel, Fact (+4 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.15
Nodes (12): IReadOnlyList, ChoiceOption, ChoiceRequest, ConfirmRequest, OpenFileRequest, SaveFileRequest, UnsavedChangesChoice, UnsavedDocument (+4 more)

### Community 107 - "TextDocument"
Cohesion: 0.05
Nodes (32): Encoder, IncrementalHash, DiskComparison, DiskComparisonResult, DiskState, LineEnding, LineEndingCounts, LineEndings (+24 more)

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.03
Nodes (65): EventArgs, SaveResult, RecentChangedEventArgs, ReadOnlySpan, WordCounter, CancellationToken, IReadOnlyList, Task (+57 more)

### Community 109 - "findCommands.ts"
Cohesion: 0.09
Nodes (17): createEditorFind(), FindControllerLike, FindStateLike, MONACO_FIND_IDS, ADR-0824, EditorFindTarget, FindCommand, FindPane (+9 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.11
Nodes (18): CancellationToken, Task, DocumentFile, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform, Task (+10 more)

### Community 112 - "SettingsWindowStructureTests"
Cohesion: 0.14
Nodes (11): double, SettingsLayout, Action, DependencyObject, Fact, IEnumerable, InlineData, Theory (+3 more)

### Community 113 - "HtmlPreviewSessionTests"
Cohesion: 0.13
Nodes (16): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, InlineData, long (+8 more)

### Community 114 - "FocusRegionsTests"
Cohesion: 0.12
Nodes (13): DocumentTabViewModel, IReadOnlyDictionary, IReadOnlyList, string, WindowViewModel, FocusLayout, FocusRegion, FocusRegions (+5 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.04
Nodes (53): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+45 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.07
Nodes (21): RelayCommand, DiskAdopted, ExternalChangeActions, ExternalChangeKind, ExternalChangeNotice, NoticeChanged, ReloadRequested, AsyncRelayCommand (+13 more)

### Community 117 - "AppViewModel"
Cohesion: 0.03
Nodes (40): AutomationHost, DisplayHost, SettingsWindowInfo, SettingsWindowPresenter, UiThreadPriority, RemoteFetchRequest, IRecycleBin, Action (+32 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "FileChangeMonitor"
Cohesion: 0.09
Nodes (25): Input, CancellationTokenSource, Channel, ChannelReader, Exception, Func, int, ITimer (+17 more)

### Community 120 - "docId"
Cohesion: 0.06
Nodes (35): docId, state, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewRegionsPayload, ViewStatePayload, ViewToggleOutlinePayload (+27 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.12
Nodes (19): Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func (+11 more)

### Community 122 - "exporter.test.ts"
Cohesion: 0.05
Nodes (56): blobToDataUrl(), buildStylesheet(), escapeStyleText(), ExportStyles, externalUrls(), inlineFonts(), isDataUrl(), neutralizeUserCss() (+48 more)

### Community 123 - ".Add"
Cohesion: 0.11
Nodes (19): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+11 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.09
Nodes (23): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+15 more)

### Community 127 - "PlacementRect"
Cohesion: 0.12
Nodes (16): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+8 more)

### Community 128 - "CommandTests"
Cohesion: 0.15
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.10
Nodes (22): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, CancellationToken, IReadOnlyList, string (+14 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (35): dompurify, gemoji, hast-util-sanitize, mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+27 more)

### Community 131 - ".Snapshot"
Cohesion: 0.16
Nodes (7): Fact, string, FileAssociationsTests, IEnumerable, IReadOnlyList, SortedDictionary, InMemoryRegistry

### Community 132 - "SpareEditorTests"
Cohesion: 0.19
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.07
Nodes (22): PreviewHeadingRevealEventArgs, CoreWebView2AcceleratorKeyPressedEventArgs, bool, byte, DocumentChangedEventArgs, DocumentTabViewModel, double, EventArgs (+14 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (20): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+12 more)

### Community 135 - ".Dispose"
Cohesion: 0.08
Nodes (10): Fact, Task, EditorWebViewTests, double, int, LargeDocumentTests, string, TestAppViewModel (+2 more)

### Community 136 - "NativeMethods"
Cohesion: 0.12
Nodes (14): CancellationTokenSource, ConsoleCancel, int, LibraryImport, long, MarshalAs, nint, uint (+6 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.10
Nodes (12): IReadOnlyList, BridgeTextEdits, int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo (+4 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.18
Nodes (14): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, string, TimeProvider, DocumentChangeStateMachine (+6 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - "IpcMessages.cs"
Cohesion: 0.06
Nodes (43): AutomationId, CommandId, AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Name, Task (+35 more)

### Community 142 - "harness.ts"
Cohesion: 0.02
Nodes (128): ADR-0017, ADR-0090, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload, DocOpenPayload, ExportHtmlResult (+120 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (16): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+8 more)

### Community 144 - "Pipeline"
Cohesion: 0.18
Nodes (8): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, TimeSpan, ChangePipelineTests, Pipeline

### Community 145 - "mapDraw.ts"
Cohesion: 0.06
Nodes (46): RFC-7946, buildMapSvg(), Cached, Lru, MapBlocks, MapBlocksOptions, MapDrawApi, messageOf() (+38 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.01
Nodes (105): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision, 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision, 0133. One build id, stamped into Folio.exe and the editor bundle (+97 more)

### Community 148 - "SettingsSchema"
Cohesion: 0.08
Nodes (20): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+12 more)

### Community 149 - ".OpenAndTabsAsync"
Cohesion: 0.05
Nodes (41): Folio.Perf, ProcessEntry32, DateTimeOffset, IReadOnlyDictionary, IReadOnlyList, Process, Regex, string (+33 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (25): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+17 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.11
Nodes (9): Fact, SettingsResetTests, Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir, Fact (+1 more)

### Community 152 - "transport.ts"
Cohesion: 0.15
Nodes (9): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, WebView2Transport (+1 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.10
Nodes (19): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, Uri (+11 more)

### Community 154 - "properties"
Cohesion: 0.08
Nodes (30): description, type, properties, properties, description, $ref, type, $ref (+22 more)

### Community 155 - "ContentZoomTests"
Cohesion: 0.10
Nodes (10): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates, DocumentTabViewModel, Fact (+2 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.23
Nodes (5): LogPrivacy, Fact, string, Task, FolioLoggingTests

### Community 157 - "FindInFilesViewModelTests"
Cohesion: 0.22
Nodes (9): CountingDispatcher, FakeHost, CancellationToken, Fact, Func, Task, TimeProvider, TimeSpan (+1 more)

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (19): Competitors, ReadyThreads, Stall, bool, byte, Dictionary, DllImport, double (+11 more)

### Community 159 - "SettingsNavigationTests"
Cohesion: 0.14
Nodes (6): Fact, Func, InlineData, Task, Theory, SettingsNavigationTests

### Community 160 - "highlight.ts"
Cohesion: 0.03
Nodes (14): ADR-0265, ALIASES, codeElement(), fontClasses(), HIGHLIGHT_MAX_LINE, LANGUAGES, lineElement(), Loader (+6 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.11
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, bool, DateTime, Dictionary, int, LibraryImport (+6 more)

### Community 162 - "Folio.Core.Paths"
Cohesion: 0.04
Nodes (25): Folio.Snap.Tests, Folio.Core.Diagnostics, Folio.Core.Tests.Ipc, Folio.Core.Tests.Mcp, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Tests.Diagnostics, Folio.Core.Tests.Recent (+17 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.24
Nodes (8): Seed, AutomationElement, CancellationToken, Fact, Task, Window, Seed, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (19): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+11 more)

### Community 165 - "snapshots.spec.ts"
Cohesion: 0.06
Nodes (31): ADR-0321, ADR-0323, CONTENT_TYPES, DATA_FILES, DISABLED_RULES, Finding, FIXTURES, MARKDOWN (+23 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (24): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+16 more)

### Community 167 - ".RunMs"
Cohesion: 0.13
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "AutomationHost"
Cohesion: 0.14
Nodes (16): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+8 more)

### Community 169 - ".MakeNonActivating"
Cohesion: 0.09
Nodes (19): Fixture, TabItem, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests, Fact (+11 more)

### Community 170 - "LivePreview"
Cohesion: 0.05
Nodes (22): ContentPolicy, show(), connectHost(), revealLinkFragment(), EditorScrollSurface, LivePreview, Anchor, buildScrollMap() (+14 more)

### Community 171 - "Folio.App.Wpf.Tests"
Cohesion: 0.07
Nodes (10): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.ViewModels, Folio.ViewModels.Latex, Folio.App.Wpf.Tests.Infrastructure (+2 more)

### Community 172 - "CaptureNativeMethods"
Cohesion: 0.16
Nodes (11): NativePoint, Int32Rect, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods (+3 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (89): ADR-0301, vegaBlocks, createDataReader(), DataReader, ChartBackend, dropUnnamedSymbolRoles(), elementsNamed(), prefixIds() (+81 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.07
Nodes (25): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+17 more)

### Community 176 - "Window"
Cohesion: 0.03
Nodes (61): App.DefaultApp, App.RecoveryNotice, App.Theme, App.UpdateDownload, Children, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Error (+53 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.16
Nodes (13): Private, Sample, Action, Count, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - ".WriteAllBytes"
Cohesion: 0.20
Nodes (7): ICollection, Func, int, ReadOnlySpan, AtomicFile, Fact, AtomicFileTests

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.08
Nodes (23): bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel, bool, DocumentTabViewModel (+15 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "renderer.ts"
Cohesion: 0.04
Nodes (68): ADR-0216, KATEX_CLASSES, attributeOf(), Block, blockKey(), convert(), cyrb53(), LightElement (+60 more)

### Community 182 - "properties"
Cohesion: 0.07
Nodes (27): edits, highlight, keepScroll, reason, items, DocApplyEditsPayload, description, properties (+19 more)

### Community 183 - "LowIntegrity"
Cohesion: 0.13
Nodes (13): DllImport, int, IReadOnlyDictionary, IReadOnlyList, nint, Process, string, uint (+5 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "DiffView"
Cohesion: 0.06
Nodes (31): ADR-0354, DiffCloseReason, DiffKind, DiffOpenPayload, DiffOpenResult, DiffStatePayload, hunkAtLine(), hunkCaption() (+23 more)

### Community 186 - "PrimaryShell"
Cohesion: 0.08
Nodes (20): bool, CancellationToken, DispatcherTimer, ILogger, int, IReadOnlyCollection, IReadOnlyList, Lock (+12 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.16
Nodes (12): RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, Path, RecordingLauncher, RecordingOpener (+4 more)

### Community 188 - "HtmlDocumentExport"
Cohesion: 0.15
Nodes (15): IDocument, IElement, INode, CancellationToken, Func, IHtmlDocument, int, IReadOnlyList (+7 more)

### Community 189 - "EditorHelpersTests"
Cohesion: 0.16
Nodes (9): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Fact, InlineData, Theory (+1 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "HtmlNetworkPathTests"
Cohesion: 0.09
Nodes (21): Listener, Listeners, CancellationTokenSource, Dictionary, Fact, IEnumerable, InlineData, int (+13 more)

### Community 192 - "ClipboardRetryTests"
Cohesion: 0.10
Nodes (20): FakeTime, CancellationToken, Func, int, Task, TimeProvider, TimeSpan, ClipboardReadResult (+12 more)

### Community 193 - "MainWindow"
Cohesion: 0.07
Nodes (18): CancelEventArgs, GridLength, DependencyObject, FrameworkElement, IEnumerable, Task, MainWindow, bool (+10 more)

### Community 194 - ".ComputeEdits"
Cohesion: 0.12
Nodes (13): Hunk, A, B, Dictionary, int, IReadOnlyList, Hunk, LineDiff (+5 more)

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
Cohesion: 0.20
Nodes (10): byte, CancellationToken, Fact, Func, IHtmlDocument, InlineData, string, Task (+2 more)

### Community 199 - "SettingsCatalog"
Cohesion: 0.18
Nodes (9): CultureInfo, Func, IReadOnlyList, SettingInfo, SettingsCatalog, SettingsGroupInfo, SettingsPageInfo, SettingTag (+1 more)

### Community 200 - ".SaveNew"
Cohesion: 0.16
Nodes (12): DateTimeOffset, HashSet, int, long, ReadOnlySpan, string, ImageAssets, SavedAsset (+4 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.14
Nodes (10): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, LogLevel (+2 more)

### Community 202 - "FrameworkImageWarmup"
Cohesion: 0.10
Nodes (21): Base, MemoryBasicInformation, nuint, int, LibraryImport, long, MarshalAs, Name (+13 more)

### Community 203 - "ReplaceInFilesTests"
Cohesion: 0.05
Nodes (41): PlanItem, PlanResult, FindInFilesLimits, FindInFilesQuery, IReadOnlyList, ReadOnlySpan, ReplaceInFilesApplier, FileFingerprint (+33 more)

### Community 204 - ".BuildAsync"
Cohesion: 0.14
Nodes (14): FormattableString, ImageSource, Bytes, CancellationToken, Problem, Task, Uri, RichClipboardContent (+6 more)

### Community 205 - "ReplaceInFilesViewModelTests"
Cohesion: 0.26
Nodes (10): Panel, CancellationToken, Fact, Func, string, Task, TimeSpan, Window (+2 more)

### Community 206 - ".Harness"
Cohesion: 0.13
Nodes (11): Run, Action, Func, LaunchFailure, Action, Fact, InlineData, Message (+3 more)

### Community 207 - "NativeStack"
Cohesion: 0.20
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 208 - ".OpenDirtyReadOnlyAsync"
Cohesion: 0.41
Nodes (5): DocumentTabViewModel, Fact, Task, WindowViewModel, ReadOnlySaveTests

### Community 209 - ".Extract"
Cohesion: 0.15
Nodes (10): FileStream, Stream, string, EmbeddedPayload, ExtractedSetup, IPayloadSource, PayloadException, Fact (+2 more)

### Community 210 - "ShellIntegrationFollower"
Cohesion: 0.10
Nodes (14): ILogger, ShellIntegrationStartup, Action, bool, Func, ILogger, object, ShellIntegrationFollower (+6 more)

### Community 211 - "SettingsStore"
Cohesion: 0.10
Nodes (21): FileRead, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList, JsonObject (+13 more)

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

### Community 213 - "JitMethodMap"
Cohesion: 0.14
Nodes (9): EventListener, ModuleInitializer, bool, EventKeywords, EventSource, EventWrittenEventArgs, int, object (+1 more)

### Community 214 - "ThemeInfo"
Cohesion: 0.13
Nodes (15): accent, mode, reducedMotion, description, type, ThemeInfo, $ref, accent (+7 more)

### Community 215 - "enum"
Cohesion: 0.13
Nodes (15): bad_request, cancelled, conflict, forbidden, internal, not_found, timeout, too_large (+7 more)

### Community 216 - ".StartAsync"
Cohesion: 0.22
Nodes (9): CancellationToken, ILogger, Task, RecentPruner, Fact, RecentExistenceCheck, string, Task (+1 more)

### Community 217 - "TabColor"
Cohesion: 0.09
Nodes (17): Dictionary, IEnumerable, IReadOnlyDictionary, object, RepositoryColors, double, int, IReadOnlyList (+9 more)

### Community 218 - "FolioApp"
Cohesion: 0.09
Nodes (19): AutomationElement, ControlType, int, string, StringBuilder, UIA3Automation, FolioApp, Fact (+11 more)

### Community 219 - "BootstrapperTests"
Cohesion: 0.15
Nodes (11): FakeConfirmation, FakeReporter, FakeRunner, Fact, InlineData, IPayloadSource, string, Theory (+3 more)

### Community 220 - ".EnsureInstalledAsync"
Cohesion: 0.11
Nodes (20): HttpMessageHandler, Memory, MemoryStream, Release, SeekOrigin, Stream, CancellationToken, Fact (+12 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "WindowsRegistryAccess"
Cohesion: 0.15
Nodes (8): RegistryKey, string, WindowsRegistryAccess, string, ExplorerPreviewRegistrationRegistryTests, Fact, string, WindowsRegistryAccessTests

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.21
Nodes (13): FakeChangeSource, Task, bool, DocumentTabViewModel, Fact, FakeDialogs, FakeTimeProvider, Func (+5 more)

### Community 225 - "properties"
Cohesion: 0.08
Nodes (27): type, description, type, HelloPayload, HelloResult, description, properties, type (+19 more)

### Community 226 - "Folio.Core.Session"
Cohesion: 0.10
Nodes (7): Folio.ViewModels.TabColors, Folio.Core.Tests.Session, Folio.Core.Tests.TabColors, Folio.ViewModels.Session, Folio.App.Wpf.TabColors, Folio.Core.TabColors, Folio.Core.Session

### Community 227 - "TabColorTests"
Cohesion: 0.08
Nodes (13): L, string, RecentPath, Func, IEnumerable, IReadOnlyList, TabColorRules, A (+5 more)

### Community 228 - ".Serialize"
Cohesion: 0.07
Nodes (23): int, JsonElement, JsonSerializerOptions, JsonTypeInfo, ReadOnlySpan, Type, UTF8Encoding, Utf8JsonReader (+15 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (17): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+9 more)

### Community 230 - "IRegistryAccess"
Cohesion: 0.11
Nodes (10): IReadOnlyList, string, FileAssociations, FileTypeRegistration, RegistryEntry, IRegistryAccess, RegistryData, RegistryValueType (+2 more)

### Community 231 - "WindowViewModel"
Cohesion: 0.03
Nodes (39): Placement, Dispatcher, IReadOnlyList, Point, Size, Vector, ITabDropShell, TabDropHandler (+31 more)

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
Cohesion: 0.27
Nodes (7): Files, Fact, InlineData, Task, Theory, TimeSpan, FindInFilesEngineTests

### Community 236 - "processor.ts"
Cohesion: 0.11
Nodes (28): AbbrDefinition, Subscript, parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast(), SerializeOptions (+20 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.03
Nodes (69): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+61 more)

### Community 239 - ".Args"
Cohesion: 0.08
Nodes (38): Fact, Fact, DefaultViewModeTests, Fact, Fact, Task, Fact, Fact (+30 more)

### Community 240 - "properties"
Cohesion: 0.05
Nodes (45): column, endColumn, endLine, headingIndex, line, startColumn, startLine, $ref (+37 more)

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
Cohesion: 0.25
Nodes (7): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - ".EmbedAsync"
Cohesion: 0.12
Nodes (21): DataUrl, Bytes, CancellationToken, GeneratedRegex, IReadOnlyList, long, Problem, Regex (+13 more)

### Community 247 - "GlobPattern"
Cohesion: 0.10
Nodes (13): Regex, string, StringBuilder, TimeSpan, GlobPattern, IEnumerable, int, IReadOnlyList (+5 more)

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

### Community 252 - "WorkspaceTreeViewItem"
Cohesion: 0.26
Nodes (4): DependencyObject, MouseButtonEventArgs, WorkspaceTreeViewItem, TreeViewItem

### Community 253 - "ShellIntegrationTests"
Cohesion: 0.12
Nodes (11): IShellChangeNotifier, string, PathSettingMigration, PathSettingMigrationOutcome, ShellIntegration, ShellIntegrationResult, ShellIntegrationRun, RecordingNotifier (+3 more)

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.23
Nodes (9): CancellationToken, CancellationToken, Fact, IEnumerable, string, Task, WindowViewModel, FakeRecycleBin (+1 more)

### Community 255 - "HighlightedText"
Cohesion: 0.33
Nodes (6): DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText, TextSegment

### Community 256 - "FolioMcpTools"
Cohesion: 0.16
Nodes (19): IDictionary, JsonWriterOptions, McpServerOptions, Action, CallToolResult, CancellationToken, Exception, Func (+11 more)

### Community 258 - "SetupArgumentsTests"
Cohesion: 0.13
Nodes (11): IReadOnlyList, StringBuilder, SetupCommandLine, IReadOnlyList, string, SetupArguments, Fact, InlineData (+3 more)

### Community 259 - "OutlinePanel"
Cohesion: 0.16
Nodes (3): ObservedDocument, combineObservers(), OutlinePanel

### Community 260 - "SelfSaveSuppressor"
Cohesion: 0.08
Nodes (20): DiskHashAtRegistration, Action, DateTimeOffset, Dictionary, Entry, int, IReadOnlyList, Lock (+12 more)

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

### Community 265 - "LatexPreviewSessionTests"
Cohesion: 0.13
Nodes (14): TabOpener, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher, FakeTectonic (+6 more)

### Community 266 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.03
Nodes (56): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Amendment (folio-72m.24): restore-notice shots, Consequences (+48 more)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - ".FetchAsync"
Cohesion: 0.08
Nodes (26): Lazy, RemoteContentProxies, CancellationToken, Exception, HashSet, HttpClient, HttpRequestMessage, HttpResponseMessage (+18 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.13
Nodes (15): ANIMATED, BASE, docOpen(), emit(), lineOf(), modelText(), open(), openScrolled() (+7 more)

### Community 270 - "Window"
Cohesion: 0.04
Nodes (43): AddToPath, CommandFolder, DoneCommand, FoldersChoice.Description, FoldersChoice.HasTag, FoldersChoice.Label, FoldersChoice.TagText, HtmlChoice.Description (+35 more)

### Community 271 - "ConfirmScreenTests"
Cohesion: 0.12
Nodes (9): Folio.Setup.Tests, IPayloadSource, ConfirmScreen, Fact, InlineData, Theory, ConfirmScreenTests, Stream (+1 more)

### Community 272 - "properties"
Cohesion: 0.07
Nodes (29): const, description, type, const, description, type, const, description (+21 more)

### Community 273 - "Folio.Core.Settings"
Cohesion: 0.04
Nodes (25): Folio.ViewModels.Settings, Folio.ViewModels.Display, Folio.ViewModels.Integration, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.App.Wpf.Updates, Folio.App.Wpf.Display, Folio.ViewModels.Autosave (+17 more)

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
Cohesion: 0.15
Nodes (17): Monitor, FileChange, FileChangeKind, FileContentSnapshot, FolderEntryChangeKind, Temp, TimeSpan, AgentWrites (+9 more)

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
Cohesion: 0.25
Nodes (7): 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore, Alternatives considered, Amendment (folio-5vt): the Settings window, Consequences, Context, Decision, References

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

### Community 308 - "RootBuild"
Cohesion: 0.07
Nodes (27): RootBuild, bool, CancellationTokenSource, DateTimeOffset, Dictionary, Handle, IEnumerable, ILogger (+19 more)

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

### Community 313 - "Folio.ViewModels.Shell"
Cohesion: 0.07
Nodes (9): Folio.App.Wpf.QuickOpen, Folio.App.Wpf.Services, Folio.Core.Tests.Clipboard, Folio.App.Wpf.CommandPalette, Folio.App.Wpf.Dialogs, Folio.ViewModels.Shell, Folio.Core.Clipboard, Folio.ViewModels.QuickOpen (+1 more)

### Community 314 - ".PathsIn"
Cohesion: 0.25
Nodes (4): string, ReleaseNotesFiles, Fact, ReleaseNotesFilesTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.17
Nodes (6): HashSet, WorkspaceFileOperations, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.20
Nodes (8): Folio.Core.Tests.Paths, Fact, Func, InlineData, SpecialFolder, string, Theory, AppPathsTests

### Community 317 - "NativeMethods"
Cohesion: 0.08
Nodes (16): PaintStruct, byte, char, Guid, int, LibraryImport, MarshalAs, nint (+8 more)

### Community 318 - "BridgeSessionReloadTests"
Cohesion: 0.31
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir, BridgeSessionReloadTests

### Community 319 - "FindInFilesViewModel"
Cohesion: 0.10
Nodes (13): bool, Func, int, ITimer, Lock, object, ObservableCollection, ReadOnlyObservableCollection (+5 more)

### Community 320 - "0142. Host edits to a suspended editor page: verified with Monaco"
Cohesion: 0.33
Nodes (5): 0142. Host edits to a suspended editor page: verified with Monaco, Consequences, Context, Decision, References

### Community 321 - "version"
Cohesion: 0.06
Nodes (38): altVersionId, baseVersion, changes, origin, version, description, $ref, $ref (+30 more)

### Community 322 - "0181. A folder on the command line says folders open in a later version"
Cohesion: 0.40
Nodes (5): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References

### Community 323 - "Rect"
Cohesion: 0.10
Nodes (12): Guid, int, PreserveSig, HResult, IClassFactory, IInitializeWithFile, IInitializeWithStream, IObjectWithSite (+4 more)

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - ".Register"
Cohesion: 0.22
Nodes (7): Guid, IReadOnlyList, string, ExplorerPreviewRegistration, ExplorerPreviewResult, Fact, ExplorerPreviewRegistrationTests

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - ".OpenFolderAsync"
Cohesion: 0.23
Nodes (8): Model, Opened, Task, Fact, Func, string, Task, QuickOpenViewModelTests

### Community 328 - "ResourceDictionary"
Cohesion: 0.05
Nodes (52): DataContext.IsFiltering, IsDimmed, IsSeparated, MatchCountText, Row.Breadcrumb, Row.Description, Row.Glyph, Row.HasTag (+44 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.18
Nodes (10): A simulated install (`simulatedInstallRoot`, ADR 0731), Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Display check (ADR 0827, folio-8gx.14), Folio.Snap, Manifest (version 1), Run, Safety (+2 more)

### Community 330 - "BridgeSessionReopenRaceTests"
Cohesion: 0.19
Nodes (14): Cause, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string, Task (+6 more)

### Community 331 - "GitIgnoreFile"
Cohesion: 0.12
Nodes (11): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, Fact, MemberData (+3 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.15
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - "src/main.ts"
Cohesion: 0.02
Nodes (81): ADR-0281, PageRegion, PAGE_BUILD_ID, ADR-0133, initMonaco(), Monaco, ADR-0025, ADR-0121 (+73 more)

### Community 335 - "LinkOpenOutcome"
Cohesion: 0.24
Nodes (7): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, LinkOpenResult, DocumentTabViewModel, Task, IDocumentLinkOpener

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

### Community 340 - "DialogService"
Cohesion: 0.17
Nodes (10): IReadOnlyList, object, TextBox, DialogButton, DialogTextInput, ShellDialog, IReadOnlyList, Task (+2 more)

### Community 341 - "PreviewHandlerProcessTests"
Cohesion: 0.22
Nodes (9): Action, Func, TimeSpan, BitmapSource, Color, DllImport, Fact, TimeSpan (+1 more)

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.12
Nodes (15): Entries, Error, FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList (+7 more)

### Community 343 - ".HasVisibleChild"
Cohesion: 0.11
Nodes (22): IReadOnlyList, JsonElement, Lock, Process, string, TimeSpan, AgentSim, Fact (+14 more)

### Community 344 - "TectonicLogParser"
Cohesion: 0.12
Nodes (14): FileResolver, Dictionary, GeneratedRegex, HashSet, IEnumerable, int, IReadOnlyList, Regex (+6 more)

### Community 345 - "PdfViewChannel"
Cohesion: 0.09
Nodes (19): double, int, JsonElement, PdfFindOperation, PdfPageFailed, PdfPageFindResult, PdfPageMessage, PdfPageOpened (+11 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - ".EnumerateCore"
Cohesion: 0.13
Nodes (12): CancellationToken, IEnumerable, int, IReadOnlyList, long, Prefix, Rules, WorkspaceDefaults (+4 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "TestWorkspace"
Cohesion: 0.13
Nodes (18): CheckBox, AutomationElement, CancellationToken, Dictionary, DllImport, Fact, int, MarshalAs (+10 more)

### Community 350 - "TabColorDialogViewModel"
Cohesion: 0.08
Nodes (18): ObservableObject, RadioButton, ApplyButton, DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+10 more)

### Community 351 - "DefaultViewModeTests"
Cohesion: 0.23
Nodes (6): DocumentTabViewModel, Fact, InlineData, Task, Theory, DefaultViewModeTests

### Community 352 - "Folio.Core.Documents"
Cohesion: 0.07
Nodes (21): Folio.ViewModels.Search, Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.ViewModels.Focus, Folio.Core.Bridge.Protocol, Folio.ViewModels.Tests.Latex, Folio.Core.Tests.Bridge (+13 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "PreviewHandlerUnitTests"
Cohesion: 0.19
Nodes (6): CancellationToken, ReadOnlySpan, PreviewContent, Fact, long, PreviewHandlerUnitTests

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - "WorkspaceFileIndex"
Cohesion: 0.13
Nodes (12): bool, CancellationTokenSource, DateTime, HashSet, int, IReadOnlyList, object, string (+4 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.31
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionDiffTests

### Community 360 - "ReplaceInFilesViewModel"
Cohesion: 0.09
Nodes (21): bool, DocumentTabViewModel, int, IReadOnlyList, ReplacePreviewFileViewModel, ReplacePreviewMatchViewModel, ReplaceSummaryItem, bool (+13 more)

### Community 361 - "QuietStartFocusTests"
Cohesion: 0.08
Nodes (23): StdioClientTransport, IReadOnlyList, Process, TimeSpan, ProcessResult, CancellationToken, DllImport, Fact (+15 more)

### Community 362 - "FakeFileSystem"
Cohesion: 0.05
Nodes (25): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, FileStat, IFileSystemAccess (+17 more)

### Community 363 - "keyboard.ts"
Cohesion: 0.12
Nodes (21): ForwardedShortcut, buildShortcutTable(), chordOf(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike, MODIFIER_CODES, normalizeChord() (+13 more)

### Community 364 - "List"
Cohesion: 0.16
Nodes (10): Diagnostics, List, Action, ConcurrentQueue, IEnumerable, IReadOnlyCollection, CountingFileSystem, Fact (+2 more)

### Community 365 - "WebViewHostWindow"
Cohesion: 0.11
Nodes (13): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+5 more)

### Community 366 - "FolioSettings"
Cohesion: 0.16
Nodes (19): double, int, long, AutosaveSettings, DefaultViewMode, DisplaySettings, EditorSettings, FolioSettings (+11 more)

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.11
Nodes (14): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+6 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "properties"
Cohesion: 0.08
Nodes (26): content, displayName, languageId, newLineEol, readOnly, type, DocGetTextResult, DocOpenPayload (+18 more)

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
Cohesion: 0.07
Nodes (24): CoreWebView2WebResourceResponse, DirectoryInfo, FileSystemInfo, CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long (+16 more)

### Community 377 - "TestUiThread"
Cohesion: 0.18
Nodes (11): BlockingCollection, DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionFocusTests (+3 more)

### Community 378 - "UserControl"
Cohesion: 0.05
Nodes (41): CanReplace, CheckedCount, DetailText, ErrorText, Exclude, Folder, Include, Inserted (+33 more)

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - "TextSearcher"
Cohesion: 0.13
Nodes (15): Preview, SearchMatch, LineMap, ReadOnlySpan, bool, CancellationToken, int, LineMap (+7 more)

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - "LatexEngineViewModel"
Cohesion: 0.04
Nodes (41): IProgress, CancellationToken, HttpClient, ILogger, int, IProgress, string, Task (+33 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.25
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 385 - "UserContentTests"
Cohesion: 0.06
Nodes (25): CoreWebView2NewWindowRequestedEventArgs, Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, string (+17 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.12
Nodes (17): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func, HashSet (+9 more)

### Community 387 - "helpers.ts"
Cohesion: 0.18
Nodes (18): hastToHtml(), parse(), renderToHtml(), serialize(), readFrontMatter(), markdownExtensions, parseMdast(), findAll() (+10 more)

### Community 388 - "IDisposable"
Cohesion: 0.04
Nodes (37): Exclude, IDisposable, PngServer, NoScope, CoreWebView2Settings, ChangeEvent, ChannelReader, Func (+29 more)

### Community 389 - "IAsyncDisposable"
Cohesion: 0.37
Nodes (5): IAsyncDisposable, Fact, FakeDialogs, Task, BridgeSessionCustomCssTests

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.12
Nodes (11): CancellationToken, Func, int, IReadOnlyList, FuzzyHit, FuzzyMatch, FuzzyMatcher, FuzzyRanking (+3 more)

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.15
Nodes (10): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, Task, TimeSpan, ValueTask (+2 more)

### Community 392 - "ChromeCheckTests"
Cohesion: 0.12
Nodes (12): Pixels, double, Fact, int, ChromeCheckTests, double, Height, int (+4 more)

### Community 393 - "TabHost"
Cohesion: 0.10
Nodes (21): CloseTab, DataContext.Window.ShowsWorkspaceTree, IsOpen, Window.ActiveTab, Window.FindInFiles, Window.ShowsLeftPane, Window.Tabs, Window.Tabs.Count (+13 more)

### Community 394 - ".From"
Cohesion: 0.18
Nodes (10): double, HashSet, Height, Width, PdfPageLayout, PrintPageSize, Fact, InlineData (+2 more)

### Community 395 - "0310-chart-data-files-through-a-bridge-request.md"
Cohesion: 0.07
Nodes (22): 0022. Vega relative data files are read through the bridge, not CORS, Alternatives considered, Consequences, Context, Decision, References, 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47) (+14 more)

### Community 396 - "0825-replace-in-files.md"
Cohesion: 0.03
Nodes (50): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Amendment 2026-12-10 (folio-53e), Consequences, Context, Decision, References, 0340. File change monitor: watcher, coalescer, probe, events (+42 more)

### Community 397 - ".ResolveAllowedAsync"
Cohesion: 0.08
Nodes (27): HttpRequestException, SocketsHttpConnectionContext, SocketsHttpHandler, CancellationToken, Func, IPAddress, IReadOnlyCollection, Lock (+19 more)

### Community 398 - "IExternalLauncher"
Cohesion: 0.13
Nodes (11): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher, Uri (+3 more)

### Community 399 - ".Dispose"
Cohesion: 0.13
Nodes (12): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+4 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.05
Nodes (16): Folio.Core.Tests.IO, Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.IO, Folio.Core.Net, Folio.Core.Export (+8 more)

### Community 401 - "LaunchOptions"
Cohesion: 0.14
Nodes (11): CancellationToken, ILogger, Program, IReadOnlyList, LaunchOptions, OpenTarget, ValueTask, ValueTask (+3 more)

### Community 402 - "vite.config.ts"
Cohesion: 0.08
Nodes (16): ADR-0304, ADR-0306, ADR-0333, INLINED_IN_PARSER, OutputChunk, ADR-0121, ADR-0133, ADR-0213 (+8 more)

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.04
Nodes (60): JsonConverter, JsonSerializerOptions, Type, Utf8JsonReader, Utf8JsonWriter, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire (+52 more)

### Community 404 - "scripts"
Cohesion: 0.20
Nodes (10): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+2 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.15
Nodes (9): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, Queue (+1 more)

### Community 406 - "NativeTests"
Cohesion: 0.16
Nodes (9): Exit, ISetupRunner, Fact, Stderr, Stdout, string, TimeSpan, NativeTests (+1 more)

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - ".ReadAllBytes"
Cohesion: 0.14
Nodes (11): FileSnapshot, Buffer, CancellationToken, Count, FileShare, SafeFileHandle, Task, SharedFile (+3 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.04
Nodes (44): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2Find, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, Action, bool (+36 more)

### Community 410 - "FolioMcpToolsTests"
Cohesion: 0.17
Nodes (14): CallToolResult, CancellationToken, ConcurrentQueue, Exception, Fact, HashSet, InlineData, JsonElement (+6 more)

### Community 411 - "csv/table.ts"
Cohesion: 0.04
Nodes (61): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+53 more)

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

### Community 416 - "patch.ts"
Cohesion: 0.02
Nodes (125): ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue(), CLOBBER_PREFIX (+117 more)

### Community 417 - "PaneWindow"
Cohesion: 0.10
Nodes (14): RECT, BitmapSource, Color, Dispatcher, DllImport, Height, int, IntPtr (+6 more)

### Community 418 - "FolderWatchTests"
Cohesion: 0.31
Nodes (5): FolderEntryChange, Fact, Func, string, FolderWatchTests

### Community 419 - ".Post"
Cohesion: 0.08
Nodes (14): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, Action (+6 more)

### Community 420 - "WpfClipboard"
Cohesion: 0.19
Nodes (10): IReadOnlyList, SemaphoreSlim, string, Task, TimeProvider, RawImage, WpfClipboard, Action (+2 more)

### Community 421 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 422 - "StaLoop"
Cohesion: 0.07
Nodes (20): Action, ConcurrentDictionary, ConcurrentQueue, Dictionary, IDisposable, ILogger, int, nint (+12 more)

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - ".Create"
Cohesion: 0.24
Nodes (6): GeneratedRegex, Regex, Fact, InlineData, Theory, UpdateFeedTests

### Community 425 - ".Run"
Cohesion: 0.14
Nodes (11): BitmapDecoder, BitmapPalette, PixelFormat, BitmapSource, Fact, ClipboardDibToPngTests, Fact, ModeToggleButtonStyleTests (+3 more)

### Community 426 - "FakeDisplay"
Cohesion: 0.12
Nodes (21): CancellationToken, IReadOnlyList, Task, TimeSpan, DisplayException, DisplayOpenCommand, DisplayOpened, DisplayRenderReport (+13 more)

### Community 427 - "CopyRichTextTests"
Cohesion: 0.22
Nodes (12): CancellationToken, Task, byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Func (+4 more)

### Community 428 - "DisplayCheckTests"
Cohesion: 0.12
Nodes (18): Fact, InlineData, Theory, DisplayCheckTests, double, int, ReadOnlySpan, string (+10 more)

### Community 429 - "HtmlExportTests"
Cohesion: 0.27
Nodes (9): byte, DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir (+1 more)

### Community 430 - "ClipboardImageBlockTests"
Cohesion: 0.12
Nodes (14): int, ReadOnlySpan, uint, DibFile, byte, ReadOnlySpan, PngBlock, byte (+6 more)

### Community 431 - "WhatChanged"
Cohesion: 0.09
Nodes (9): HostChangeListener, ReloadInfo, ADR-0352, ADR-0821, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup (+1 more)

### Community 432 - "UiaDriver"
Cohesion: 0.10
Nodes (20): Application, ILogger, string, App, SnapElement, AutomationElement, CancellationToken, Func (+12 more)

### Community 433 - "SettingsWindow"
Cohesion: 0.15
Nodes (7): DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TextBox, SettingsWindow

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.13
Nodes (19): Editor, Fact, Func, Html, IReadOnlyList, ITestOutputHelper, JsonElement, RecordingLauncher (+11 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.14
Nodes (15): TextEdit, TextRange, CancellationToken, ConcurrentDictionary, ConcurrentQueue, Dictionary, int, IReadOnlyList (+7 more)

### Community 436 - "UiLatencyProbe"
Cohesion: 0.04
Nodes (34): AutoResetEvent, Stats, bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int (+26 more)

### Community 437 - "LatexSources"
Cohesion: 0.15
Nodes (8): GeneratedRegex, int, IReadOnlyList, ReadOnlySpan, Regex, LatexSources, Fact, LatexSourcesTests

### Community 438 - "DefaultAppViewModelTests"
Cohesion: 0.22
Nodes (7): FakeQuery, Fact, InlineData, RecordingLauncher, string, Theory, DefaultAppViewModelTests

### Community 439 - "PdfViewTests"
Cohesion: 0.17
Nodes (15): Pdf, DependencyObject, Editor, Fact, FakeBuilds, FakeTectonic, Func, IEnumerable (+7 more)

### Community 440 - "Performance"
Cohesion: 0.12
Nodes (15): Budgets and results (Release, all 24 logical processors), Fewer cores (folio-fh3), Host receive path (folio-8gx.10, ADR 0806), How to rerun, Known issues and follow-ups, Machine and build, Memory (private bytes; Folio plus its WebView2 processes), New tabs and tab switches (one window, a second launch forwards a 4 KiB or 100 KiB file) (+7 more)

### Community 441 - "ActivationChokePointTests"
Cohesion: 0.18
Nodes (7): ForegroundGrant, Func, Fact, InlineData, Regex, Theory, ActivationChokePointTests

### Community 442 - ".Create"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, PrintSettingsViewModelTests

### Community 444 - "ExternalChangeService"
Cohesion: 0.12
Nodes (13): TimeSpan, DocumentChangeOptions, ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func (+5 more)

### Community 445 - "CrashDiagnosticsTests"
Cohesion: 0.13
Nodes (12): int, string, StringBuilder, UTF8Encoding, CrashReport, CrashReportInfo, Exception, Fact (+4 more)

### Community 446 - "CommandRegistry"
Cohesion: 0.09
Nodes (18): ICommand, DelegateCommand, CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task (+10 more)

### Community 447 - "QuietStart"
Cohesion: 0.09
Nodes (17): int, IReadOnlyList, long, Task, TaskCompletionSource, Window, QuietStart, bool (+9 more)

### Community 448 - ".StartAsync"
Cohesion: 0.05
Nodes (58): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, HelloResult, Fact, string, Task, ContentPolicyTests (+50 more)

### Community 449 - "ExportResources"
Cohesion: 0.16
Nodes (15): Charset, CancellationToken, Css, Dictionary, HashSet, IReadOnlyList, long, string (+7 more)

### Community 450 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.21
Nodes (7): IEnumerable, IReadOnlyCollection, IReadOnlyList, KeyValuePair, BackgroundPrimaryLaunch, Fact, BackgroundPrimaryLaunchTests

### Community 451 - "Win32ClipboardWriter"
Cohesion: 0.19
Nodes (8): int, IReadOnlyList, LibraryImport, MarshalAs, nint, uint, ClipboardBlock, Win32ClipboardWriter

### Community 452 - "Win32ClipboardReader"
Cohesion: 0.15
Nodes (9): RawImage, Func, int, LibraryImport, MarshalAs, uint, Win32ClipboardReader, ClipboardAttempt (+1 more)

### Community 453 - "PdfExportFileTests"
Cohesion: 0.06
Nodes (28): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+20 more)

### Community 454 - "EditorHostContext"
Cohesion: 0.13
Nodes (12): LatexServices, EditorSettings, ThemeInfo, bool, double, int, object, string (+4 more)

### Community 455 - "CommandPaletteTests"
Cohesion: 0.20
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 456 - ".Only_the_selected_tab_shows_the_accent_bar"
Cohesion: 0.50
Nodes (3): Fact, ResourceDictionary, TabStyleTests

### Community 457 - "SettingCard"
Cohesion: 0.15
Nodes (11): ContentControl, DependencyPropertyKey, RoutedCommand, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IEnumerator, KeyEventArgs (+3 more)

### Community 458 - "IShellItem"
Cohesion: 0.13
Nodes (4): IShellItem, bool, string, DeleteSink

### Community 459 - "IFileOperation"
Cohesion: 0.14
Nodes (3): IFileOperationProgressSink, IntPtr, IFileOperation

### Community 460 - ".CopyFixtures"
Cohesion: 0.19
Nodes (9): Fact, string, Task, LatexRealCompileTests, SortedDictionary, Fact, Task, FakeRun (+1 more)

### Community 461 - "Task"
Cohesion: 0.06
Nodes (27): FakeAutomation, IAsyncLifetime, Func, string, AutomationLaunchPolicy, AutomationCaptured, AutomationOpenWindow, AutomationRendered (+19 more)

### Community 462 - "nodes.ts"
Cohesion: 0.12
Nodes (17): ADR-0210, BlockContentMap, ConstructNameMap, Mark, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap (+9 more)

### Community 463 - "TemplatePartNames"
Cohesion: 0.25
Nodes (6): SizeChangedEventArgs, bool, ButtonBase, DependencyObject, Dictionary, TemplatePartNames

### Community 464 - "TabColorTests"
Cohesion: 0.08
Nodes (21): Brush, SolidColorBrush, Dictionary, TabColorBrushes, B, G, R, ButtonBase (+13 more)

### Community 465 - "RenderProbe"
Cohesion: 0.12
Nodes (17): BitmapInfoHeader, Centre, Share, ProbeReading, byte, int, Left, LibraryImport (+9 more)

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.14
Nodes (8): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, string, TimeSpan, DocumentChangeStateMachineTests, MachineHarness

### Community 467 - ".RewriteAsync"
Cohesion: 0.23
Nodes (10): Import, Seen, Css, Fact, Func, InlineData, Task, Theory (+2 more)

### Community 468 - ".Dispose"
Cohesion: 0.12
Nodes (7): DateTimeOffset, ITimer, TimerCallback, TimeSpan, ValueTask, FakeTimeProvider, FakeTimer

### Community 469 - "RequestBlocker"
Cohesion: 0.06
Nodes (25): Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs (+17 more)

### Community 470 - "IDefaultAppsLauncher"
Cohesion: 0.12
Nodes (11): Uri, DefaultAppStartup, ShellDefaultAppsLauncher, TestAssociationQuery, TestDefaultAppsLauncher, Uri, IDefaultAppsLauncher, Uri (+3 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.07
Nodes (22): CommandStep, DeleteFileStep, EditFileStep, InvokeStep, ResizeWindowStep, ScrollIntoViewStep, SelectStep, SelectTabStep (+14 more)

### Community 474 - "HtmlFindViewModel"
Cohesion: 0.12
Nodes (8): KeyEventArgs, KeyEventArgs, HtmlFindEventArgs, HtmlFindEventArgs, IRelayCommand, string, HtmlFindOperation, HtmlFindViewModel

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "IClipboard"
Cohesion: 0.21
Nodes (8): Task, TimeSpan, ClipboardImage, ClipboardRichText, ClipboardUnavailableException, IClipboard, IOException, FakeClipboard

### Community 478 - "ExportCss"
Cohesion: 0.25
Nodes (6): End, Func, string, StringBuilder, Task, ExportCss

### Community 479 - "RichClipboard"
Cohesion: 0.10
Nodes (15): PictureSize, Dictionary, End, GeneratedRegex, int, long, ReadOnlySpan, Regex (+7 more)

### Community 480 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 481 - "EncodingAndLineEndingTests"
Cohesion: 0.12
Nodes (11): Label, Encoding, Id, IReadOnlyList, Task, Task, DocumentTabViewModel, Fact (+3 more)

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.20
Nodes (8): int, string, UserContentScripts, Fact, InlineData, string, Theory, UserContentScriptsTests

### Community 484 - "InterfaceScaling"
Cohesion: 0.21
Nodes (8): DependencyProperty, double, Lock, Window, BaseSize, InterfaceScaling, Fact, InterfaceScaleTests

### Community 486 - ".Remove"
Cohesion: 0.16
Nodes (10): IReadOnlyList, string, PathList, UserPath, UserPathChange, Fact, InlineData, string (+2 more)

### Community 488 - ".Choose"
Cohesion: 0.18
Nodes (9): IReadOnlyList, Left, string, Top, TestMonitor, Fact, InlineData, Theory (+1 more)

### Community 493 - "DocumentTabControl"
Cohesion: 0.05
Nodes (42): Adorner, DpiScale, DrawingContext, MouseEventArgs, bool, DependencyObject, DependencyProperty, double (+34 more)

### Community 494 - "InstallLayoutTests"
Cohesion: 0.12
Nodes (10): ILogger, Func, IReadOnlyList, string, InstallLayout, Fact, InlineData, string (+2 more)

### Community 495 - "2. Proposed design"
Cohesion: 0.10
Nodes (19): 1.1 Inventory, 1.2 Problems, 1. What is there today, 2.10 New things this proposal adds (all small, all optional to approve separately), 2.1 Layout, 2.2 Pages, groups and order, 2.3 Naming and description rules, 2.4 Controls (+11 more)

### Community 496 - "LoopbackHttpServer"
Cohesion: 0.19
Nodes (8): Body, Head, TcpClient, CancellationTokenSource, Func, Task, TcpListener, LoopbackHttpServer

### Community 498 - "richCopy.test.ts"
Cohesion: 0.03
Nodes (83): ClipboardRichSelectionResult, ExportImage, RichClipboardImage, CleanedSelection, cleanSelection(), CODE_FONT_CLASSES, codeTokenStyle(), finish() (+75 more)

### Community 499 - "e2e/preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 501 - ".Rich_text_written_while_the_clipboard_is_held_briefly_puts_html_rtf_and_text_after_the_hold"
Cohesion: 0.28
Nodes (7): Task, Fact, Func, ITestOutputHelper, Task, TimeSpan, WpfClipboardWriteTests

### Community 502 - "outlinePanel.ts"
Cohesion: 0.15
Nodes (14): OutlineEntry, OutlineKind, OutlineResult, OUTLINE_DEBOUNCE_MS, OUTLINE_STORAGE_KEY, OutlinePanelOptions, readOpen(), ADR-0530 (+6 more)

### Community 503 - "UpdateOffer"
Cohesion: 0.18
Nodes (13): Action, CancellationToken, IReadOnlyList, Task, IUpdateService, UpdateOffer, AppViewModel, bool (+5 more)

### Community 504 - "ClipboardHolder"
Cohesion: 0.21
Nodes (9): DllImport, Exception, ManualResetEventSlim, MarshalAs, nint, Stopwatch, Thread, TimeSpan (+1 more)

### Community 505 - "DisplayTab"
Cohesion: 0.20
Nodes (13): CancellationToken, IReadOnlyList, JsonTypeInfo, Task, TimeSpan, DisplayClient, DisplayTab, CancellationToken (+5 more)

### Community 506 - ".A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture"
Cohesion: 0.17
Nodes (9): ClipboardRichSelectionResult, RichClipboardImage, DependencyObject, Fact, IEnumerable, string, Task, RichClipboardPasteTests (+1 more)

### Community 507 - "Window"
Cohesion: 0.05
Nodes (45): CanExpand, Color, Visible, DisplayColor, ExpandName, HasPath, IsAutomatic, IsFile (+37 more)

### Community 508 - "TabEditor"
Cohesion: 0.06
Nodes (30): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+22 more)

### Community 509 - "FakeConfirmation"
Cohesion: 0.19
Nodes (9): IConfirmation, Answer, ConfirmScreen, IReadOnlyList, FakeConfirmation, Answer, ConfirmScreen, IReadOnlyList (+1 more)

### Community 510 - "WelcomeInstallInfo"
Cohesion: 0.16
Nodes (11): string, FirstRunWelcome, WelcomeInstallInfo, string, Uri, UpdateFeed, Fact, InlineData (+3 more)

### Community 511 - "LatexBuildServiceTests"
Cohesion: 0.20
Nodes (13): Call, ILatexBuild, CancellationToken, Fact, Func, IProgress, IReadOnlyList, Task (+5 more)

### Community 512 - "BridgeSessionZoomTests"
Cohesion: 0.31
Nodes (7): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionZoomTests

### Community 513 - "Decision"
Cohesion: 0.12
Nodes (17): 0800. Crash handler: unsaved buffers survive a crash, the next start says so, Amendment 1 (2026-12-12, folio-8gx.12): buffers get their final name only after the session commit, Consequences, Context, Crash flush (`SessionStore.FlushForCrash`), Crash report (`Core/Diagnostics/CrashReport.cs`), Decision, Decision (+9 more)

### Community 514 - "DisplayEndpoint"
Cohesion: 0.16
Nodes (10): DisplayViewMode, DisplayWire, RenderWaitOutcome, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan (+2 more)

### Community 515 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 516 - "IAutomationHandler"
Cohesion: 0.34
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

### Community 517 - "SemanticVersion"
Cohesion: 0.18
Nodes (6): IComparable, IEquatable, GeneratedRegex, Regex, string, SemanticVersion

### Community 518 - "TestUpdateService"
Cohesion: 0.09
Nodes (19): Action, bool, CancellationToken, Func, ILogger, int, string, Task (+11 more)

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "urlPolicy.ts"
Cohesion: 0.13
Nodes (24): DATA_EXTENSIONS, dataError(), DataRequest, DataUrlDecision, decideDataUrl(), isFolioHost(), shown(), ADR-0234 (+16 more)

### Community 521 - "TestApp"
Cohesion: 0.21
Nodes (10): RepoA, RepoB, T, DocumentTabViewModel, Fact, Task, WindowViewModel, TabColorTests (+2 more)

### Community 522 - "NativeMethods"
Cohesion: 0.06
Nodes (29): Folio.Cli, Folio.Cli.Tests, ProcessStartInfo, string, LauncherCommandLine, int, LibraryImport, MarshalAs (+21 more)

### Community 523 - "DocumentFolderFilesLoadTests"
Cohesion: 0.20
Nodes (7): byte, Fact, InlineData, string, Task, Theory, DocumentFolderFilesLoadTests

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 525 - "RecoveryNoticeViewModel"
Cohesion: 0.18
Nodes (8): Func, IRelayCommand, Task, RecoveryNoticeKind, RecoveryNoticeViewModel, Fact, string, RecoveryNoticeViewModelTests

### Community 526 - "AutosaveStatusViewModel"
Cohesion: 0.14
Nodes (12): Detail, Control, Text, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs (+4 more)

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 528 - "Folio.PreviewHandler.Interop"
Cohesion: 0.09
Nodes (13): Folio.PreviewHandler, Folio.PreviewHandler.Interop, CancellationToken, Guid, long, nint, uint, ulong (+5 more)

### Community 529 - "AutomationPopups"
Cohesion: 0.20
Nodes (7): Popup, DependencyObject, FrameworkElement, UIElement, Window, AutomationPopups, ToolTip

### Community 530 - "ShellActivation"
Cohesion: 0.13
Nodes (11): ShowPlan, CommandPaletteWindowPresenter, QuickOpenWindowPresenter, Action, int, Window, ForegroundGrant, ShellActivation (+3 more)

### Community 531 - "0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports"
Cohesion: 0.29
Nodes (6): 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports, Alternatives considered, Consequences, Context, Decision, References

### Community 532 - ".WriteSettings"
Cohesion: 0.38
Nodes (4): AutomationElement, Fact, Window, DefaultAppTests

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

### Community 537 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+7 more)

### Community 538 - ".RenderPdfAsync"
Cohesion: 0.15
Nodes (16): CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, SemaphoreSlim, Task, TimeSpan, WebViewDocumentPrinter (+8 more)

### Community 539 - ".Check"
Cohesion: 0.27
Nodes (7): IReadOnlyList, string, Uri, DefaultApps, ExtensionDefault, FileTypeDefault, IAssociationQuery

### Community 540 - "0511. A confirmed Revert, Reopen or Reload discards only what the user saw"
Cohesion: 0.33
Nodes (5): 0511. A confirmed Revert, Reopen or Reload discards only what the user saw, Alternatives, Consequences, Context, Decision

### Community 541 - "SnapCommandStepTests"
Cohesion: 0.27
Nodes (5): Fact, InlineData, string, Theory, SnapCommandStepTests

### Community 542 - ".Replace_preview_and_summary_render_with_named_rows_and_live_regions"
Cohesion: 0.19
Nodes (8): DependencyObject, double, Fact, FrameworkElement, Func, string, Task, FindInFilesPanelTests

### Community 543 - ".SetRichTextAsync"
Cohesion: 0.29
Nodes (4): ReadOnlySpan, ClipboardEncoding, Fact, ClipboardEncodingTests

### Community 544 - ".IsLight"
Cohesion: 0.24
Nodes (6): string, ExportedTheme, Fact, InlineData, Theory, ExportedThemeTests

### Community 545 - "themes.spec.ts"
Cohesion: 0.14
Nodes (7): FIXTURES, open(), payload(), ADR-0234, ADR-0270, ADR-0272, ADR-0815

### Community 546 - "TestOutputLogger"
Cohesion: 0.17
Nodes (9): ILogger, EventId, Exception, Func, IDisposable, ITestOutputHelper, LogLevel, Stopwatch (+1 more)

### Community 547 - "ViewSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, ViewSettingsTests

### Community 548 - "navigate.ts"
Cohesion: 0.17
Nodes (11): outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0406, ADR-0531 (+3 more)

### Community 549 - "VelopackUpdateService"
Cohesion: 0.12
Nodes (15): Action, bool, CancellationToken, ILogger, Lock, Task, VelopackAsset, VelopackUpdateService (+7 more)

### Community 550 - "PreviewSession"
Cohesion: 0.07
Nodes (16): Func, ILogger, nint, PreviewHandlerObject, bool, CancellationToken, CancellationTokenSource, Exception (+8 more)

### Community 551 - "outline/extract.ts"
Cohesion: 0.23
Nodes (13): collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings(), markdownHeadings(), MAX_OUTLINE_CHARS (+5 more)

### Community 552 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 553 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, short, uint (+4 more)

### Community 554 - ".Post"
Cohesion: 0.08
Nodes (20): bool, ILogger, string, UserPreferenceChangedEventArgs, ThemeService, bool, HashSet, ILogger (+12 more)

### Community 555 - "UpdateDownloadTests"
Cohesion: 0.17
Nodes (9): CancellationToken, Action, CancellationToken, Exception, Fact, Task, TaskCompletionSource, GatedDownload (+1 more)

### Community 556 - "RecentStoreOptions"
Cohesion: 0.17
Nodes (10): IEnumerable, Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentDiagnostic (+2 more)

### Community 557 - "TectonicCompiler"
Cohesion: 0.12
Nodes (15): CancellationToken, ILogger, IProgress, IReadOnlyList, string, Task, TimeProvider, TimeSpan (+7 more)

### Community 558 - "Button"
Cohesion: 0.18
Nodes (13): CanPreviewReplace, HasRoot, Replace.CanUndo, Replace.IsPlanning, CancelPlanningButton, CancelPreviewButton, CloseButton, DoneButton (+5 more)

### Community 559 - "styleContrast.ts"
Cohesion: 0.26
Nodes (12): clamp(), component(), functional(), hex(), linear(), luminance(), NAMED, parseToken() (+4 more)

### Community 560 - "PrintExportTests"
Cohesion: 0.16
Nodes (10): FakePrinter, byte, DocumentTabViewModel, Fact, FakePage, InlineData, string, Task (+2 more)

### Community 561 - ".TopMenu"
Cohesion: 0.05
Nodes (35): Item, AutomationElement, CancellationToken, Fact, Id, MenuItem, Report, string (+27 more)

### Community 562 - "UninstallCleanupTests"
Cohesion: 0.23
Nodes (7): Action, TimeSpan, UninstallCleanup, UninstallCleanupResult, Dictionary, Fact, UninstallCleanupTests

### Community 563 - "UserControl"
Cohesion: 0.12
Nodes (13): DetailsLabel, HasDetails, RevealError, ShowDetailsCommand, UserControl, VisibleWhen, Detail, DismissCommand (+5 more)

### Community 564 - "WelcomeViewModel"
Cohesion: 0.13
Nodes (12): TaskCompletionSource, WelcomeWindowPresenter, Task, IWelcomePresenter, WelcomeChoice, DefaultAppViewModel, IReadOnlyList, IRelayCommand (+4 more)

### Community 565 - "DisplaySettingsTests"
Cohesion: 0.09
Nodes (12): double, IReadOnlyList, ZoomLevels, bool, double, EventArgs, Lock, DisplayScale (+4 more)

### Community 566 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 567 - "IWorkspaceFileSystem"
Cohesion: 0.11
Nodes (11): EnumerationOptions, IEnumerable, IWorkspaceFileSystem, PhysicalWorkspaceFileSystem, WorkspaceEntry, IEnumerable, ManualResetEventSlim, SlowFileSystem (+3 more)

### Community 568 - "0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable"
Cohesion: 0.29
Nodes (6): 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable, Alternatives considered, Consequences, Context, Decision, References

### Community 569 - "0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position"
Cohesion: 0.29
Nodes (6): 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position, Alternatives considered, Consequences, Context, Decision, References

### Community 570 - "0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second"
Cohesion: 0.29
Nodes (6): 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second, Alternatives considered, Consequences, Context, Decision, References

### Community 571 - "0824-find-and-replace-in-the-open-document.md"
Cohesion: 0.02
Nodes (77): 0016. Files that do not round-trip open read-only, Alternatives considered, Consequences, Context, Decision, References, 0025. Core owns keybindings; the page forwards app shortcuts, Alternatives considered (+69 more)

### Community 572 - "ResourceDictionary"
Cohesion: 0.24
Nodes (10): EffectiveColor, Chrome, ColorStripe, Glyph, Label, ResourceDictionary, SelectedBar, Background (+2 more)

### Community 573 - "BridgeMessageType"
Cohesion: 0.06
Nodes (32): JsonTypeInfo, TimeSpan, BridgeEventType, BridgeMessageType, BridgeRequestType, Action, CancellationToken, IReadOnlyDictionary (+24 more)

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "DefaultAppBanner"
Cohesion: 0.15
Nodes (7): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, BannerPeer, DefaultAppBanner, UserControl

### Community 576 - "Task"
Cohesion: 0.33
Nodes (5): Fact, InlineData, Task, Theory, UpdateCoordinatorTests

### Community 577 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 578 - "HandlerClient"
Cohesion: 0.12
Nodes (8): Folio.PreviewHandler.Tests.Infrastructure, Folio.PreviewHandler.Tests, Dispatcher, Func, Thread, ComThread, HandlerClient, TestPaths

### Community 579 - "CommandPaletteViewModel"
Cohesion: 0.18
Nodes (7): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, Theory, FakePalettePresenter

### Community 580 - "0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle"
Cohesion: 0.29
Nodes (6): 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences, Context, Decision, References

### Community 581 - "0532. view.reveal selects a range: optional endLine and endColumn"
Cohesion: 0.29
Nodes (6): 0532. view.reveal selects a range: optional endLine and endColumn, Alternatives considered, Consequences, Context, Decision, References

### Community 582 - "syntaxMathText.ts"
Cohesion: 0.20
Nodes (14): tokenizeMark(), more(), start(), eventAt(), mathTextConstruct, previous(), resolveMathText(), tokenizeMathText() (+6 more)

### Community 583 - "PreviewWebView"
Cohesion: 0.12
Nodes (12): bool, CancellationToken, Color, CoreWebView2Controller, CoreWebView2Environment, CoreWebView2WebMessageReceivedEventArgs, CoreWebView2WebResourceRequestedEventArgs, ILogger (+4 more)

### Community 584 - "TabColorService"
Cohesion: 0.20
Nodes (8): bool, Dictionary, Func, IEnumerable, object, Task, TimeSpan, TabColorService

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "PrintSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, PrintSettingsTests

### Community 587 - ".StartAsync"
Cohesion: 0.36
Nodes (6): Live, CancellationToken, Fact, Task, TimeSpan, ChangePipelineIntegrationTests

### Community 588 - "DisplayProtocolTests"
Cohesion: 0.20
Nodes (8): CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory, ValueTask, DisplayProtocolTests

### Community 589 - "ViewMode"
Cohesion: 0.09
Nodes (18): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+10 more)

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "DefaultAppsTests"
Cohesion: 0.21
Nodes (6): Dictionary, Fact, string, SupportedOSPlatform, DefaultAppsTests, FakeAssociationQuery

### Community 592 - "FakePage"
Cohesion: 0.21
Nodes (7): CancellationToken, Task, HtmlExportAttempt, PageReplacement, CancellationToken, ThemeMode, FakePage

### Community 593 - "UpdatePolicyTests"
Cohesion: 0.17
Nodes (8): string, UpdateAvailability, UpdateEnvironment, UpdatePolicy, Fact, InlineData, Theory, UpdatePolicyTests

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

### Community 600 - "MenuAccessKeyTests"
Cohesion: 0.27
Nodes (5): Fact, InlineData, Theory, MenuAccessKeyTests, XNamespace

### Community 601 - "Folio.UiTests"
Cohesion: 0.03
Nodes (30): Folio.UiTests, TimeSpan, CopyRichTextTests, TimeSpan, DisplayAwakeFixture, EditorTests, CancellationToken, Window (+22 more)

### Community 602 - "AutomationCaptureTests"
Cohesion: 0.12
Nodes (13): Int32Rect, IReadOnlyList, NativeRect, CaptureOverlay, BitmapSource, CancellationToken, Color, Fact (+5 more)

### Community 603 - ".Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again"
Cohesion: 0.29
Nodes (5): Rectangle, Fact, int, Window, SettingsWindowPlacementTests

### Community 604 - "FakeDispatcher"
Cohesion: 0.26
Nodes (6): Action, CountingDispatcher, Action, Lock, Queue, FakeDispatcher

### Community 605 - "AppPaths"
Cohesion: 0.12
Nodes (11): Dispatcher, TimeSpan, Action, ILogger, VelopackStartup, Task, Func, SpecialFolder (+3 more)

### Community 606 - "WorkspaceFileIndexTests"
Cohesion: 0.30
Nodes (7): CancellationToken, Task, CancellationToken, Fact, Task, TimeSpan, WorkspaceFileIndexTests

### Community 607 - ".Classify"
Cohesion: 0.16
Nodes (10): Dictionary, long, string, PdfViewHosting, PdfViewRequest, PdfViewRequestKind, Fact, InlineData (+2 more)

### Community 608 - "SnapManifest"
Cohesion: 0.16
Nodes (12): HoldAt, Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList, JsonElement, KeyValuePair (+4 more)

### Community 609 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.08
Nodes (26): 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats, 5.10 General (+18 more)

### Community 610 - "FakeReporter"
Cohesion: 0.22
Nodes (5): IReporter, ShowDialog, Message, FakeReporter, SilentReporter

### Community 611 - ".Parse"
Cohesion: 0.20
Nodes (8): InlineValue, char, IReadOnlyList, Name, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 612 - ".Parse"
Cohesion: 0.17
Nodes (8): Console, Log, Lazy, TempDirectory, TestFiles, LatexTestData, Fact, TectonicLogParserTests

### Community 613 - "grammars.ts"
Cohesion: 0.11
Nodes (18): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+10 more)

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - "Host"
Cohesion: 0.25
Nodes (4): Func, IDisposable, IReadOnlyList, Host

### Community 616 - "ConsoleAndDialogReporter"
Cohesion: 0.28
Nodes (4): IReporter, bool, ConsoleAndDialogReporter, TextWriter

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.22
Nodes (8): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Amendment (2026-12-11, folio-00c), Amendment 2 (2026-12-11, folio-00c: the remaining stall was one layout pass, not the deliveries), Context, Decision, Measured, References

### Community 618 - "HtmlDocumentExportTests"
Cohesion: 0.27
Nodes (8): byte, DocumentTabViewModel, Fact, SaveFileRequest, string, Task, TestApp, HtmlDocumentExportTests

### Community 619 - "required"
Cohesion: 0.11
Nodes (20): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+12 more)

### Community 620 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 621 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 622 - "WindowsTextScale"
Cohesion: 0.14
Nodes (10): bool, double, Guid, ILogger, LibraryImport, string, UserPreferenceChangedEventArgs, WindowsTextScale (+2 more)

### Community 623 - "Program"
Cohesion: 0.33
Nodes (5): IReadOnlyList, string, Task, TimeSpan, Program

### Community 624 - "ChromeGuardTests"
Cohesion: 0.27
Nodes (7): Fact, int, Task, ChromeGuardTests, Action, Func, Task

### Community 625 - "ComSecurity"
Cohesion: 0.31
Nodes (4): DllImport, Lazy, uint, ComSecurity

### Community 626 - "ShellKeyMap"
Cohesion: 0.16
Nodes (12): bool, FrozenDictionary, FrozenSet, HashSet, int, IReadOnlySet, long, AcceleratorKey (+4 more)

### Community 627 - "UserControl"
Cohesion: 0.11
Nodes (18): BuildCommand, CancelDownloadCommand, DownloadCommand, Engine.ConsentText, Engine.ProgressFraction, Engine.ProgressText, EngineFailureMessage, IsBuilding (+10 more)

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

### Community 634 - ".Register"
Cohesion: 0.16
Nodes (11): FolioCommand, AppViewModel, DocumentTabViewModel, Func, string, SearchCommands, DocumentTabViewModel, Func (+3 more)

### Community 635 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 636 - "SettingRowViewModel"
Cohesion: 0.13
Nodes (14): bool, Dictionary, Func, IAsyncRelayCommand, int, IReadOnlyList, string, Task (+6 more)

### Community 637 - "FakeUpdateService"
Cohesion: 0.09
Nodes (15): ExitWrites, GatedDownload, Offer, Restart, Offering, Action, CancellationToken, DocumentTabViewModel (+7 more)

### Community 638 - "PreviewTheme"
Cohesion: 0.18
Nodes (7): B, G, R, string, PreviewTheme, InlineData, Theory

### Community 639 - "WindowPlacementStoreTests"
Cohesion: 0.26
Nodes (4): Fact, InlineData, Theory, WindowPlacementStoreTests

### Community 640 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 641 - ".RunAsync"
Cohesion: 0.24
Nodes (11): Action, CancellationToken, Task, ExternalProcessExit, ExternalProcessRunner, ExternalProcessStart, IExternalProcessRunner, StreamReader (+3 more)

### Community 642 - "6. Bridge v1 protocol"
Cohesion: 0.15
Nodes (13): 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613), 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622), 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734), 6.1 Transport, 6.2 Envelope, 6.3 Versioning and compatibility, 6.4 Origin checks (both ends), 6.5 Size limits and chunking (+5 more)

### Community 643 - "AppWebEnvironment"
Cohesion: 0.09
Nodes (20): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+12 more)

### Community 644 - "DefaultAppBannerTests"
Cohesion: 0.20
Nodes (7): DependencyObject, Dictionary, Fact, FrameworkElement, string, DefaultAppBannerTests, OtherApp

### Community 645 - "definitions"
Cohesion: 0.05
Nodes (41): crlf, css, dark, highContrast, host, lf, light, raw (+33 more)

### Community 647 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 648 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 649 - "UpdateDownloadViewModel"
Cohesion: 0.16
Nodes (6): bool, CancellationTokenSource, int, IRelayCommand, UpdateDownloadState, UpdateDownloadViewModel

### Community 650 - "0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view"
Cohesion: 0.29
Nodes (7): 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view, Consequences, Context, Decision, Not verified, References, Tests

### Community 651 - "find.spec.ts"
Cohesion: 0.17
Nodes (13): action(), bar(), count(), emit(), HELLO, input(), MARKDOWN, MD_DOC (+5 more)

### Community 652 - ".ListIn"
Cohesion: 0.44
Nodes (3): Fact, IReadOnlyList, WorkspaceTreeListerTests

### Community 653 - "M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.08
Nodes (24): Built, Built, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id) (+16 more)

### Community 654 - "0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme"
Cohesion: 0.29
Nodes (7): 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme, Consequences, Context, Decision, Not verified, References, Tests

### Community 655 - ".Compute"
Cohesion: 0.17
Nodes (10): Folio.Core.Tests, CancellationToken, ReadOnlySpan, Stream, Task, ContentHash, Fact, string (+2 more)

### Community 656 - "FindInFilesPanel"
Cohesion: 0.11
Nodes (9): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string, FindInFilesPanel, PanePeer (+1 more)

### Community 657 - "UpdateDownloadBar"
Cohesion: 0.22
Nodes (5): AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, UpdateDownloadBar

### Community 658 - "StatusZoomButton"
Cohesion: 0.25
Nodes (8): EncodingDisplay, IsZoomed, LineEndingDisplay, ZoomDisplay, StatusEncodingButton, StatusLineEndingButton, StatusZoomButton, Button

### Community 659 - ".Register"
Cohesion: 0.33
Nodes (5): Dispatcher, ILogger, MethodImpl, string, TestCrashCommands

### Community 660 - "OwnedWindowCaptureTests"
Cohesion: 0.21
Nodes (7): double, Fact, Func, int, string, Task, OwnedWindowCaptureTests

### Community 661 - "Folio.Cli.Tests.csproj"
Cohesion: 0.20
Nodes (7): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 662 - "StalledTimerClock"
Cohesion: 0.11
Nodes (14): DateTimeOffset, FakeClock, ITimer, long, TimerCallback, TimeSpan, ValueTask, NeverTimer (+6 more)

### Community 663 - ".Parse"
Cohesion: 0.31
Nodes (5): Descriptors, IEnumerable, IReadOnlyList, Url, ExportSrcSet

### Community 665 - "0816. Framework images are paged in off the UI thread after startup"
Cohesion: 0.25
Nodes (7): 0816. Framework images are paged in off the UI thread after startup, Alternatives considered, Consequences, Context, Decision, Diagnostics, References

### Community 666 - "ResultsTree"
Cohesion: 0.33
Nodes (6): Files, Replace.IsActive, Replace.PreviewFiles, PreviewTree, ResultsTree, WorkspaceTreeView

### Community 667 - "M4 HTML  (status: gate passed, tag m4, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M4 results, Known issues, M4 HTML  (status: gate passed, tag m4, 2026-12-10)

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

### Community 672 - ".ReadFile"
Cohesion: 0.24
Nodes (4): InlineData, Theory, Fact, WelcomeViewModelTests

### Community 673 - ".ConnectAsync"
Cohesion: 0.08
Nodes (33): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+25 more)

### Community 674 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.29
Nodes (6): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Amendment 2026-12-10 (folio-53e), Amendment 2026-12-12 (folio-64r), Consequences, Context, Decision

### Community 675 - ".Build"
Cohesion: 0.16
Nodes (8): DockPanel, UIElement, AutomationPeer, Border, TextBox, ToggleButton, UIElement, IsolatedFindBar

### Community 676 - ".RunAsync"
Cohesion: 0.07
Nodes (37): bool, byte, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2Environment, CoreWebView2NavigationCompletedEventArgs, CoreWebView2NavigationStartingEventArgs (+29 more)

### Community 677 - "Contributing to Folio"
Cohesion: 0.25
Nodes (8): Before you write code, Conduct, Contributing to Folio, Licensing of contributions, Pull request checklist, Run the checks, The rules for a pull request, Ways to help

### Community 678 - "Self-contained HTML export (folio-u6y.2)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-u6y.2 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Self-contained HTML export (folio-u6y.2)

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.29
Nodes (7): 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Alternatives considered, Consequences, Context, Decision, References, Tests

### Community 680 - "NativeClipboard"
Cohesion: 0.32
Nodes (6): DllImport, IntPtr, MarshalAs, uint, NativeClipboard, UIntPtr

### Community 681 - "FileChangeMonitorDependencyWatcher"
Cohesion: 0.10
Nodes (15): Action, Dictionary, IDisposable, object, Task, ValueTask, FileChangeMonitorDependencyWatcher, ILatexDependencyWatcher (+7 more)

### Community 682 - "Folio user guide"
Cohesion: 0.13
Nodes (15): Accessibility, Diff view, Export, print and copy, File Explorer preview pane, Find and Replace, Folders, Quick Open, Find in Files and outline, Folio user guide, LaTeX (+7 more)

### Community 683 - "TabColorStore"
Cohesion: 0.11
Nodes (15): TabColorRule, Action, bool, Dictionary, Exception, IEnumerable, int, IReadOnlyList (+7 more)

### Community 684 - "0520. Workspace tree: what it lists, how it filters, and how it follows the active tab"
Cohesion: 0.33
Nodes (5): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References

### Community 685 - "DocumentFolderFilesTests"
Cohesion: 0.23
Nodes (6): byte, Fact, InlineData, string, Theory, DocumentFolderFilesTests

### Community 686 - "construct"
Cohesion: 0.47
Nodes (4): construct(), escape(), inside(), open()

### Community 687 - "folio on PATH (folio-4x5.3)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, folio on PATH (folio-4x5.3), Known issues, Package (version `0.0.1-local.20261211061700`, with the launcher)

### Community 688 - "UserControl"
Cohesion: 0.15
Nodes (12): CancelCommand, IsDownloading, IsFinished, Percent, PercentText, ShowsProgress, Progress, UserControl (+4 more)

### Community 689 - "Folio"
Cohesion: 0.12
Nodes (17): Build from source, Command line, Documentation, Download, Folio, How this was built, Keyboard shortcuts, Known limits (+9 more)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.07
Nodes (30): Built, Built, Built, Built, Built, Decisions, Decisions, Decisions (+22 more)

### Community 692 - "DisplayProtocol"
Cohesion: 0.31
Nodes (6): int, string, TimeSpan, DisplayProtocol, ErrorCodes, MessageTypes

### Community 694 - "KnownFolders"
Cohesion: 0.39
Nodes (4): Guid, LibraryImport, SupportedOSPlatform, KnownFolders

### Community 695 - "PathPolicy"
Cohesion: 0.28
Nodes (4): PathPolicy, StringComparer, InlineData, Theory

### Community 696 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 697 - "0332. The map scope allowlist"
Cohesion: 0.40
Nodes (4): 0332. The map scope allowlist, Consequences, Context, Decision

### Community 698 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 699 - "ProcessIntegrity"
Cohesion: 0.29
Nodes (5): int, LibraryImport, MarshalAs, uint, ProcessIntegrity

### Community 700 - "WindowsAssociationQuery"
Cohesion: 0.31
Nodes (4): int, LibraryImport, uint, WindowsAssociationQuery

### Community 701 - "0712. MCP tool schemas and error shapes"
Cohesion: 0.40
Nodes (4): 0712. MCP tool schemas and error shapes, Consequences, Context, Decision

### Community 702 - ".PdfFillColours"
Cohesion: 0.50
Nodes (3): B, G, R

### Community 703 - ".TryNormalize"
Cohesion: 0.22
Nodes (7): char, HashSet, DisplayPaths, Fact, InlineData, Theory, DisplayPathsTests

### Community 704 - "index.ts"
Cohesion: 0.19
Nodes (15): ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, addTaskMarkers(), checkboxOf(), planTaskToggle() (+7 more)

### Community 705 - "enum"
Cohesion: 0.25
Nodes (8): editor, outline, preview, whatChanged, PageRegion, description, enum, type

### Community 706 - "M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)"
Cohesion: 0.04
Nodes (49): Accessibility pass (folio-8gx.2), Automatic reload test (folio-efz), Clipboard busy (folio-9om), Clipboard writes without a freeze (folio-264), Code signing preparation (folio-uuf), Crash handler (folio-8gx.3), Dark PDF page colour (folio-eat), Decisions (ADR links, owner decisions) (+41 more)

### Community 707 - "csvReload.spec.ts"
Cohesion: 0.16
Nodes (7): ANIMATED, open(), REDUCED, reload(), request(), ADR-0352, ADR-0370

### Community 708 - "Program"
Cohesion: 0.33
Nodes (4): Folio.Cli.TestEditor, LibraryImport, string, Program

### Community 709 - "0720. Per-user file associations and "Open with Folio": registered, never made the default"
Cohesion: 0.29
Nodes (6): 0720. Per-user file associations and "Open with Folio": registered, never made the default, Alternatives considered, Consequences, Context, Decision, References

### Community 710 - "0721. Associations and the PATH entry point into `current\`, Velopack's stable location"
Cohesion: 0.29
Nodes (6): 0721. Associations and the PATH entry point into `current\`, Velopack's stable location, Alternatives considered, Consequences, Context, Decision, References

### Community 711 - "pdfView.spec.ts"
Cohesion: 0.18
Nodes (11): ASSETS, DIST, installChannel(), openRevision(), openViewer(), Posted, send(), Served (+3 more)

### Community 712 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 713 - "Built-in MCP server (folio-8mi)"
Cohesion: 0.33
Nodes (6): Built, Built-in MCP server (folio-8mi), Decisions, Deferred, Known issues, Results (worktree agent run; the orchestrator has not re-run them)

### Community 714 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 715 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 716 - "0347. A reload never discards input: applied in the page first, taken into Core from the echo"
Cohesion: 0.40
Nodes (4): 0347. A reload never discards input: applied in the page first, taken into Core from the echo, Consequences, Context, Decision

### Community 717 - "0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request"
Cohesion: 0.40
Nodes (5): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified

### Community 718 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 719 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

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

### Community 727 - ".Run"
Cohesion: 0.23
Nodes (4): bool, ConsoleOutput, ILogger, McpLaunch

### Community 728 - "0822-release-notes-in-the-update-flow.md"
Cohesion: 0.05
Nodes (33): 0180. The Windows read-only attribute is file state, shown from the first paint, Consequences, Context, Decision, References, 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks, Alternatives considered, Consequences (+25 more)

### Community 729 - "0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper"
Cohesion: 0.29
Nodes (6): 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper, Alternatives considered, Consequences, Context, Decision, References

### Community 730 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 731 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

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

### Community 737 - "FakeWindowManager"
Cohesion: 0.31
Nodes (6): DocumentTabViewModel, From, Tab, WindowViewModel, FakeWindowManager, To

### Community 738 - "0723. Registry writes go through a seam; tests never reach the real hive"
Cohesion: 0.33
Nodes (5): 0723. Registry writes go through a seam; tests never reach the real hive, Consequences, Context, Decision, References

### Community 739 - "0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary"
Cohesion: 0.29
Nodes (6): 0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary, Amendment (2026-12-11, folio-4x5.12: PATH becomes an opt-in setting, owner decision q15), Consequences, Context, Decision, References

### Community 740 - "M7 Windows integration and installer  (status: gate passed, tag m7, 2026-12-11; sections below the gate entry are per task)"
Cohesion: 0.06
Nodes (31): Built, Built, Built, Built, Built, Built, Decisions, Decisions (+23 more)

### Community 741 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 742 - "Task"
Cohesion: 0.28
Nodes (6): CancellationToken, Task, RichCopyAttempt, CancellationToken, Task, FakePage

### Community 743 - "HandlerServer"
Cohesion: 0.19
Nodes (8): DllImport, Guid, Process, StrategyBasedComWrappers, string, TimeSpan, uint, HandlerServer

### Community 744 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 745 - "Security policy"
Cohesion: 0.33
Nodes (6): Known and out of scope, Reporting a vulnerability, Security policy, Supported versions, What counts, What to expect

### Community 746 - "render"
Cohesion: 0.40
Nodes (5): main(), Image, Path, Renders Folio's icons from the SVG sources in assets/brand to multi-size .ico…, render()

### Community 747 - "Fixture"
Cohesion: 0.20
Nodes (8): ActivationWindow, IEnumerable, IReadOnlyDictionary, Menu, IInputElement, Menu, MenuItem, Fixture

### Community 748 - "Folio.UiTests.csproj"
Cohesion: 0.33
Nodes (5): net10.0-windows, FlaUI.Core, FlaUI.UIA3, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 749 - "Code signing policy"
Cohesion: 0.33
Nodes (6): Code signing policy, How a release is signed, Privacy, Reporting a problem, Team roles, What is signed

### Community 750 - "0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures"
Cohesion: 0.40
Nodes (5): 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures, Consequences, Context, Decision, Not verified

### Community 751 - "0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content"
Cohesion: 0.40
Nodes (4): 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content, Consequences, Context, Decision

### Community 752 - "UserControl"
Cohesion: 0.17
Nodes (11): CheckAgainCommand, DontAskAgainCommand, IsOffer, IsWaiting, MakeDefaultCommand, NoticeDetail, NoticeMessage, UserControl (+3 more)

### Community 753 - "0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet"
Cohesion: 0.33
Nodes (5): 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet, Consequences, Context, Decision, Revisit

### Community 754 - "0216. Interim preview link and image policy until sanitization and remote content land"
Cohesion: 0.40
Nodes (4): 0216. Interim preview link and image policy until sanitization and remote content land, Context, Decision, The seam for folio-7aq.5

### Community 755 - "QueryBox"
Cohesion: 0.40
Nodes (5): ReplaceText, QueryBox, ReplaceBox, Query, TextBox

### Community 756 - "0714. Display commands never take the foreground"
Cohesion: 0.20
Nodes (9): 0714. Display commands never take the foreground, Amendment (2026-12-11, folio-cat): a primary started by `folio mcp` never takes the foreground, Consequences and residual risks, Context, Context, Decision, Decision, Not verified (+1 more)

### Community 757 - "Folio.App.Wpf.csproj"
Cohesion: 0.20
Nodes (8): Velopack, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.Web.WebView2, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 758 - "enum"
Cohesion: 0.22
Nodes (9): acceptHunk, eolChange, reload, replaceInFiles, revert, description, enum, type (+1 more)

### Community 759 - "0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation"
Cohesion: 0.40
Nodes (4): 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation, Alternatives considered, Consequences, Decision

### Community 760 - "0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore"
Cohesion: 0.40
Nodes (4): 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore, Consequences, Context, Decision

### Community 761 - "0252. Table view: parse in a worker, cap rows, reuse the preview's render state"
Cohesion: 0.40
Nodes (4): 0252. Table view: parse in a worker, cap rows, reuse the preview's render state, Alternatives considered, Consequences, Decision

### Community 762 - ".Build"
Cohesion: 0.24
Nodes (5): IEnumerable, StringBuilder, WindowsCommandLine, InlineData, Theory

### Community 763 - "NarrowSearchBox"
Cohesion: 0.67
Nodes (4): SearchText, NarrowSearchBox, SearchBox, TextBox

### Community 764 - "0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page"
Cohesion: 0.29
Nodes (6): 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page, Alternatives considered, Consequences, Context, Decision, References

### Community 765 - ".A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones"
Cohesion: 0.23
Nodes (7): AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan, WorkspaceTreeTests

### Community 766 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 767 - "0818. Free code signing through the SignPath Foundation"
Cohesion: 0.33
Nodes (5): 0818. Free code signing through the SignPath Foundation, Consequences, Context, Decision, Update 2026-12-12

### Community 769 - "0284. A relative link's `#fragment` reveals the heading, through `editor.action`"
Cohesion: 0.40
Nodes (4): 0284. A relative link's `#fragment` reveals the heading, through `editor.action`, Consequences, Context, Decision

### Community 770 - "Folio.slnx"
Cohesion: 0.20
Nodes (8): net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 771 - "WindowsShellChangeNotifier"
Cohesion: 0.31
Nodes (5): int, LibraryImport, nint, uint, WindowsShellChangeNotifier

### Community 772 - ".WithServerAsync"
Cohesion: 0.36
Nodes (6): CancellationToken, Fact, Func, McpClient, Task, FolioMcpServerTests

### Community 773 - "0807. Large preview patches run in time slices; a first render shows its top while the rest is built"
Cohesion: 0.40
Nodes (4): 0807. Large preview patches run in time slices; a first render shows its top while the rest is built, Consequences, Context, Decision

### Community 774 - "0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user"
Cohesion: 0.11
Nodes (17): 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user, Alternatives considered, Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity, Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme, Consequences, Context, Decision, Decision (+9 more)

### Community 775 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 776 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 777 - "0346. Deleted files: a 3 s grace window, renamed away is deleted"
Cohesion: 0.40
Nodes (4): 0346. Deleted files: a 3 s grace window, renamed away is deleted, Consequences, Context, Decision

### Community 778 - "AnyType"
Cohesion: 0.25
Nodes (5): IReadOnlyDictionary, IEnumerable, IEnumerator, KeyValuePair, AnyType

### Community 780 - "Form"
Cohesion: 0.67
Nodes (3): IsEditable, Form, StackPanel

### Community 781 - "0612. Print and PDF scope: Markdown only for 1.0 work so far"
Cohesion: 0.50
Nodes (4): 0612. Print and PDF scope: Markdown only for 1.0 work so far, Consequences, Context, Decision

### Community 782 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 783 - "0390. Raw HTML with an author background and no colour gets a contrasting text colour"
Cohesion: 0.40
Nodes (4): 0390. Raw HTML with an author background and no colour gets a contrasting text colour, Consequences, Context, Decision

### Community 784 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 785 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 786 - "0808. Settings window: pages, search, Changed filter and reset to default"
Cohesion: 0.40
Nodes (4): 0808. Settings window: pages, search, Changed filter and reset to default, Consequences, Context, Decision

### Community 787 - "Folio 0.9.3 beta"
Cohesion: 0.50
Nodes (3): Folio 0.9.3 beta, Install, New

### Community 788 - "Folio 0.9.4 beta"
Cohesion: 0.50
Nodes (3): Fixed, Folio 0.9.4 beta, Install

### Community 789 - "0805. The HTML view's live reload pauses above the preview limit"
Cohesion: 0.40
Nodes (4): 0805. The HTML view's live reload pauses above the preview limit, Consequences, Context, Decision

### Community 790 - ".AcquireAsync"
Cohesion: 0.22
Nodes (6): CancellationToken, FileStream, Task, TimeProvider, TimeSpan, CacheFileLock

### Community 791 - "0813. Document-folder images are read into memory and closed before the response is set"
Cohesion: 0.40
Nodes (4): 0813. Document-folder images are read into memory and closed before the response is set, Consequences, Context, Decision

### Community 792 - "Header"
Cohesion: 0.67
Nodes (3): Header, NavPane, DockPanel

### Community 793 - "IFolioDisplay"
Cohesion: 0.29
Nodes (6): CancellationToken, IReadOnlyList, Task, TimeSpan, FolioNotRunningException, IFolioDisplay

### Community 794 - "IEditorPageLink"
Cohesion: 0.28
Nodes (6): ReloadOutcome, CancellationToken, FocusRegion, PageRegionsAnswer, Task, IEditorPageLink

### Community 795 - "UserControl"
Cohesion: 0.18
Nodes (10): AutomationName, CanJump, DiagnosticsSummary, IsError, Location, Summary, UserControl, Detail (+2 more)

### Community 796 - "WorkspaceTreeView"
Cohesion: 0.20
Nodes (5): DependencyProperty, ICommand, KeyEventArgs, WorkspaceTreeView, TreeView

### Community 797 - "BridgeReceiveMemoryTests"
Cohesion: 0.18
Nodes (9): Frames, PayloadChars, Fact, ITestOutputHelper, MethodImpl, string, Task, ValueTask (+1 more)

### Community 798 - "Root"
Cohesion: 0.67
Nodes (3): Root, TopBar, Grid

### Community 799 - "IpcException"
Cohesion: 0.25
Nodes (10): AutomationConnectionRefusedException, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException (+2 more)

### Community 800 - "0817. Snap runs under a temporary drive letter"
Cohesion: 0.40
Nodes (4): 0817. Snap runs under a temporary drive letter, Consequences, Context, Decision

### Community 801 - "0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host"
Cohesion: 0.33
Nodes (5): 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host, Alternatives rejected, Consequences, Context, Decision

### Community 802 - "ReleaseNotesViewer"
Cohesion: 0.32
Nodes (6): bool, Func, string, Task, Uri, ReleaseNotesViewer

### Community 803 - "Folio 0.9.5 beta"
Cohesion: 0.50
Nodes (3): Fixed, Folio 0.9.5 beta, Install

### Community 804 - "PreviewServices"
Cohesion: 0.25
Nodes (8): CoreWebView2Environment, DateTime, HashSet, ILogger, ILoggerFactory, Task, TimeSpan, PreviewServices

### Community 805 - ".OpenMatchAsync"
Cohesion: 0.25
Nodes (5): DocumentTabViewModel, Task, IFindInFilesHost, DocumentTabViewModel, FakeHost

### Community 806 - ".Show"
Cohesion: 0.27
Nodes (7): DependencyObject, Fact, Host, Task, Window, WorkspaceTreeViewTests, Tree

### Community 807 - "FolioWindowScale"
Cohesion: 0.31
Nodes (4): LibraryImport, UnmanagedCallersOnly, FolioWindowScale, Search

### Community 808 - "RegionAutomationPeer"
Cohesion: 0.20
Nodes (5): Border, AutomationControlType, AutomationPeer, Region, RegionAutomationPeer

### Community 809 - "Changelog"
Cohesion: 0.09
Nodes (22): [0.9.0] - 2026-12-12, [0.9.1] - 2026-12-13, [0.9.2] - 2026-12-13, [0.9.3] - 2026-12-13, [0.9.4] - 2026-12-13, [0.9.5] - 2026-12-13, [0.9.6] - 2026-12-14, Added (+14 more)

### Community 811 - "ItemPeer"
Cohesion: 0.20
Nodes (7): IInvokeProvider, ListBoxItemAutomationPeer, PatternInterface, ItemPeer, PatternInterface, DataItemPeer, TreeViewDataItemAutomationPeer

### Community 813 - "LatexProblemList"
Cohesion: 0.20
Nodes (7): ListBox, ListBoxAutomationPeer, AutomationPeer, Func, ItemAutomationPeer, LatexProblemList, ListPeer

### Community 814 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 815 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 816 - "ChoiceGroupPanel"
Cohesion: 0.18
Nodes (7): AutomationPeer, ChoiceGroupPanel, SettingText, SettingTextAutomationPeer, TextBlock, TextBlockAutomationPeer, WrapPanel

### Community 817 - "BridgeRecords.g.cs"
Cohesion: 0.06
Nodes (39): IReadOnlyDictionary, IReadOnlyList, ClipboardRichSelectionPayload, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload, ContentReadDataResult (+31 more)

### Community 818 - "0711. Display commands on the instance pipe: an additive "display" capability on protocol v1"
Cohesion: 0.40
Nodes (4): 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1, Consequences, Context, Decision

### Community 819 - "fragment.ts"
Cohesion: 0.36
Nodes (7): findFragmentHeading(), FragmentRevealDeps, FragmentTarget, matchFragment(), revealFragment(), ADR-0284, doc

### Community 820 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

### Community 821 - "LatexBuildBar"
Cohesion: 0.25
Nodes (6): DependencyObject, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, UIElement, LatexBuildBar

### Community 822 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 823 - ".Create"
Cohesion: 0.29
Nodes (4): Gesture, Id, IEnumerable, IReadOnlyDictionary

### Community 824 - "ApplyReplaceButton"
Cohesion: 0.67
Nodes (3): Replace.CanApply, Replace.TotalsText, ApplyReplaceButton

### Community 825 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 826 - "Make Folio the default (folio-4x5.14)"
Cohesion: 0.40
Nodes (5): Built, Make Folio the default (folio-4x5.14), Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 827 - ".Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file"
Cohesion: 0.27
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, QuickOpenTests

### Community 828 - "SummaryList"
Cohesion: 0.67
Nodes (3): Replace.Summary, SummaryList, ListBox

### Community 829 - ".Main"
Cohesion: 0.29
Nodes (6): Options, IReadOnlyList, STAThread, TimeSpan, Options, Program

### Community 830 - "Folio.Core.Watching"
Cohesion: 0.05
Nodes (25): Folio.Core.Tests.Changes, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Search, Folio.Core.Tests.Latex, Folio.Core.Latex, Folio.ViewModels.Workspace, Folio.Core.Tests.Documents (+17 more)

### Community 831 - "0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts"
Cohesion: 0.29
Nodes (6): 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts, Alternatives considered, Consequences, Context, Decision, References

### Community 833 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 834 - "LatexErrorPanel"
Cohesion: 0.32
Nodes (5): KeyEventArgs, ListBox, MouseButtonEventArgs, string, LatexErrorPanel

### Community 835 - "0826. Update download progress: a bar under the menu, with Cancel"
Cohesion: 0.29
Nodes (6): 0826. Update download progress: a bar under the menu, with Cancel, Alternatives considered, Consequences, Context, Decision, References

### Community 836 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 837 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.38
Nodes (4): MouseButton, Fact, UIElement, DocumentTabControlTests

### Community 838 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 839 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 840 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 841 - "0131. BridgeSession: how Core and the editor page stay in step"
Cohesion: 0.33
Nodes (5): 0131. BridgeSession: how Core and the editor page stay in step, Amendment (folio-72m.24, folio-72m.26): the view state round trip, Consequences, Context, Decision

### Community 842 - "Folio 0.9.0 beta"
Cohesion: 0.40
Nodes (4): Folio 0.9.0 beta, Install, Known limits, What's in it

### Community 843 - "0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported"
Cohesion: 0.22
Nodes (8): 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported, Alternatives rejected, Amendment (folio-264, 2026-12-12): writes go through Win32 with the same bounded retry, Consequences, Context, Decision, Measured: what blocks an open (2026-12-12, Windows 11, probe in a scratch process), Not verified

### Community 844 - "0201. LaTeX is back in scope"
Cohesion: 0.33
Nodes (5): 0201. LaTeX is back in scope, Consequences, Context, Decision, References

### Community 845 - "0331. Maps: static, inline data only, properties as plain text, checked input with limits"
Cohesion: 0.40
Nodes (4): 0331. Maps: static, inline data only, properties as plain text, checked input with limits, Consequences, Context, Decision

### Community 846 - ".RunAsync"
Cohesion: 0.25
Nodes (6): CancellationToken, ILoggerFactory, Stream, string, Task, FolioMcpServer

### Community 847 - "0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace"
Cohesion: 0.33
Nodes (5): 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace, Consequences, Context, Decision, References

### Community 848 - "FindInFilesFileViewModel"
Cohesion: 0.39
Nodes (7): bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind

### Community 849 - "Copy rendered selection as rich text (folio-u6y.3)"
Cohesion: 0.33
Nodes (6): Built, Copy rendered selection as rich text (folio-u6y.3), Decisions (ADR links, owner decisions), Deferred (Beads follow-ups, discovered from folio-u6y.3), Known issues, Results (folio-u6y.3 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 850 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 851 - "0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source"
Cohesion: 0.33
Nodes (5): 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source, Alternatives rejected, Consequences, Context, Decision

### Community 853 - ".Each_named_bar_is_in_the_automation_tree"
Cohesion: 0.36
Nodes (5): DependencyObject, FrameworkElement, InlineData, Theory, LatexChromeTests

### Community 854 - "Progress"
Cohesion: 0.10
Nodes (20): Blockers, Built, Built, Built, Decisions, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (+12 more)

### Community 855 - "LatexPdfUiTests"
Cohesion: 0.32
Nodes (4): AutomationElement, string, Window, LatexPdfUiTests

### Community 858 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 859 - ".Populate"
Cohesion: 0.29
Nodes (4): ContextMenu, ContextMenuEventArgs, string, TabContextMenu

### Community 861 - "0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download"
Cohesion: 0.29
Nodes (6): 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download, Alternatives considered, Consequences, Context, Decision, References

### Community 862 - "0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`"
Cohesion: 0.40
Nodes (4): 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`, Consequences, Context, Decision

### Community 863 - "Explorer preview pane (folio-4x5.4)"
Cohesion: 0.29
Nodes (7): Built, Explorer preview pane (folio-4x5.4), Low integrity fix (folio-4x5.18, ADR 0736 amendment 1), Not verified, Preview follows Windows' light/dark mode (folio-4x5.19, ADR 0736 amendment 2), Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 864 - "0806. The host reads chunked page payloads as UTF-8 without pooled buffers"
Cohesion: 0.40
Nodes (4): 0806. The host reads chunked page payloads as UTF-8 without pooled buffers, Consequences, Context, Decision

### Community 865 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 866 - "Zoom and interface size (folio-4x5.16)"
Cohesion: 0.40
Nodes (5): Built, Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests, Zoom and interface size (folio-4x5.16)

### Community 867 - "0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio"
Cohesion: 0.40
Nodes (4): 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio, Consequences, Context, Decision

### Community 868 - "winget manifest for Folio"
Cohesion: 0.50
Nodes (3): Submit it (owner, manual), Update it for a new release, winget manifest for Folio

### Community 869 - "Folio 0.9.1 beta"
Cohesion: 0.40
Nodes (4): Also, Folio 0.9.1 beta, Install, Security

### Community 870 - "Folio.Setup.Tests.csproj"
Cohesion: 0.29
Nodes (5): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 871 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 872 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

### Community 873 - "Task"
Cohesion: 0.17
Nodes (6): Action, IReadOnlyList, Task, InlineDispatcher, NoDialogs, NullClipboard

### Community 874 - "FakeBuilds"
Cohesion: 0.29
Nodes (4): FakeBuild, ValueTask, FakeBuilds, Shell

### Community 875 - "0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)"
Cohesion: 0.40
Nodes (4): 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813), Consequences, Context, Decision

### Community 876 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 877 - "Folio 0.9.6 beta"
Cohesion: 0.40
Nodes (4): Fixed in 0.9.5, working from this update on, Folio 0.9.6 beta, Install, New

### Community 879 - ".TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched"
Cohesion: 0.29
Nodes (6): Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests, Trait

### Community 880 - ".Apply"
Cohesion: 0.52
Nodes (3): UTF8Encoding, SnapFiles, SnapStep

### Community 881 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 882 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 883 - "0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates"
Cohesion: 0.40
Nodes (4): 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates, Consequences, Context, Decision

### Community 884 - "Default view: rendered (folio-4x5.15)"
Cohesion: 0.50
Nodes (4): Built, Default view: rendered (folio-4x5.15), Not verified yet, Results (worktree agent run; the orchestrator has not re-run them)

### Community 885 - "0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel"
Cohesion: 0.33
Nodes (5): 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel, Consequences, Context, Decision, References

### Community 887 - "0601. HTML export images: page tokens, embedded by the host under the preview's own rules"
Cohesion: 0.33
Nodes (5): 0601. HTML export images: page tokens, embedded by the host under the preview's own rules, Consequences, Context, Decision, Not verified

### Community 889 - "0819. Folio on winget"
Cohesion: 0.33
Nodes (5): 0819. Folio on winget, Consequences, Context, Decision, Findings (2026-12-12)

### Community 891 - "M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M2 results, Known issues, M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)

### Community 894 - ".Convert"
Cohesion: 0.47
Nodes (4): IMultiValueConverter, CultureInfo, Type, TabColorBrushConverter

### Community 895 - "Folio 0.9.2 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.2 beta, Install, New

### Community 896 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 897 - "ProjectRoot.cs"
Cohesion: 0.33
Nodes (4): string, ProjectRoot, ProjectRootKind, ProjectRootResult

### Community 898 - "vite.pdfview.config.ts"
Cohesion: 0.33
Nodes (3): PDFJS, ADR-0203, WASM_FILES

### Community 899 - "0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network"
Cohesion: 0.40
Nodes (4): 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network, Consequences, Context, Decision

### Community 900 - "0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`"
Cohesion: 0.40
Nodes (4): 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`, Consequences, Context, Decision

### Community 901 - "0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits"
Cohesion: 0.40
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 902 - ".Index"
Cohesion: 0.40
Nodes (4): DependencyObject, Dictionary, Fact, WelcomeWindowLoadTests

### Community 903 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 904 - "0523. Live tree updates: one folder watch per workspace, routed by root"
Cohesion: 0.40
Nodes (4): 0523. Live tree updates: one folder watch per workspace, routed by root, Context, Decision, References

### Community 905 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 906 - "Node"
Cohesion: 0.40
Nodes (4): INotifyPropertyChanged, bool, IReadOnlyList, Node

### Community 907 - "0713. Render report: a `render.report` bridge request read from the preview DOM"
Cohesion: 0.40
Nodes (4): 0713. Render report: a `render.report` bridge request read from the preview DOM, Consequences, Context, Decision

### Community 908 - "Background primary never takes focus (folio-cat)"
Cohesion: 0.40
Nodes (5): Background primary never takes focus (folio-cat), Built, Decisions, Known issues / not verified, Results (worktree agent run; the orchestrator has not re-run them)

### Community 909 - "JsonSerializerContext"
Cohesion: 0.40
Nodes (4): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, SnapJsonContext

### Community 910 - ".CaptureComposed"
Cohesion: 0.40
Nodes (4): BitmapSource, Image, Surface, Window

### Community 914 - "Peer"
Cohesion: 0.40
Nodes (4): ItemAutomationPeer, Peer, TreeViewAutomationPeer, TreeViewItemAutomationPeer

### Community 915 - "NullToCollapsed"
Cohesion: 0.60
Nodes (3): CultureInfo, Type, NullToCollapsed

### Community 916 - "BridgeException"
Cohesion: 0.40
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 917 - "CountingTransport"
Cohesion: 0.40
Nodes (4): CancellationToken, int, ValueTask, CountingTransport

### Community 919 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 921 - "0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting"
Cohesion: 0.50
Nodes (3): 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting, Decision, Not decided here

### Community 922 - "0356. The "What changed" bar: placement, lifetime, keyboard, accessibility"
Cohesion: 0.50
Nodes (3): 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility, Consequences, Decision

### Community 923 - "0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted"
Cohesion: 0.50
Nodes (3): 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted, Decision, Tests

### Community 924 - "First-run Welcome and opt-in PATH (folio-4x5.12)"
Cohesion: 0.50
Nodes (4): Built, First-run Welcome and opt-in PATH (folio-4x5.12), Not verified yet, Results (worktree agent run; the orchestrator has not re-run them)

### Community 925 - ".GetPageRegionsAsync"
Cohesion: 0.50
Nodes (3): CancellationToken, PageRegionsAnswer, Task

### Community 926 - ".GetPageRegionsAsync"
Cohesion: 0.50
Nodes (3): CancellationToken, Task, PageRegionsAnswer

### Community 928 - "Row"
Cohesion: 0.67
Nodes (3): Row, FullPath, StackPanel

## Knowledge Gaps
- **3798 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+3793 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **50 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `List` connect `List` to `RecoveryNoticeViewModel`, `.RenderPdfAsync`, `.StartWatching`, `.Post`, `.TopMenu`, `FindTests`, `WelcomeViewModel`, `.RunAsync`, `BridgeMessageType`, `CommandPaletteViewModel`, `EditorHostService`, `PdfPreviewView`, `.TryDelete`, `FindInFilesRun`, `BridgeEndpointTests`, `FakePage`, `BridgeSession`, `SessionStore`, `WorkspaceFileIndexTests`, `FolioActivationWatcher`, `ReleaseNotesFlowTests`, `FakeReporter`, `SettingsViewModel`, `RecentStore`, `HtmlDocumentExportTests`, `TextDocument`, `DocumentTabViewModel`, `FakeDialogs`, `ChromeGuardTests`, `HtmlPreviewSessionTests`, `AppViewModel`, `FakeUpdateService`, `.RunAsync`, `UiThreadMonitor`, `DocumentChangeStateMachine`, `.ListIn`, `JumpListService`, `Pipeline`, `SettingsSchema`, `OwnedWindowCaptureTests`, `ChangeMonitorEngine`, `.OpenAndTabsAsync`, `UiStallSampler`, `.ConnectAsync`, `ForegroundWatcher`, `.RunAsync`, `EngineHarness`, `UserStyleStoreTests`, `CaptureNativeMethods`, `BridgeSessionContentTests`, `HtmlDocumentExport`, `.PdfFillColours`, `ClipboardRetryTests`, `.ComputeEdits`, `HtmlDocumentExportTests`, `SettingsCatalog`, `RecordingLoggerFactory`, `FrameworkImageWarmup`, `ReplaceInFilesTests`, `.Harness`, `SettingsStore`, `JitMethodMap`, `WindowsRegistryAccess`, `FakeWindowManager`, `IRegistryAccess`, `WindowViewModel`, `Fixture`, `FindInFilesEngineTests`, `GlobPattern`, `.Build`, `WorkspaceViewModelTests`, `SelfSaveSuppressor`, `LatexPreviewSessionTests`, `.FetchAsync`, `UserControl`, `BridgeReceiveMemoryTests`, `.StartAsync`, `RootBuild`, `FindInFilesViewModel`, `.OpenFolderAsync`, `.HasVisibleChild`, `TectonicLogParser`, `TabColorDialogViewModel`, `WorkspaceFileIndex`, `BridgeSessionDiffTests`, `ReplaceInFilesViewModel`, `FakeBuilds`, `TextSearcher`, `QuickOpenViewModel`, `IDisposable`, `FuzzyMatcherTests`, `FileChangeMonitorTests`, `.CaptureComposed`, `IExternalLauncher`, `IWorkspaceShell`, `HtmlPreviewView`, `FolderWatchTests`, `UiaDriver`, `HtmlPreviewTests`, `BridgeTestPage`, `UiLatencyProbe`, `QuietStart`, `.StartAsync`, `ExportResources`, `DocumentChangeStateMachineTests`, `.RewriteAsync`, `.Dispose`, `IDefaultAppsLauncher`, `InterfaceScaling`, `LoopbackHttpServer`, `LatexBuildServiceTests`?**
  _High betweenness centrality (0.101) - this node is a cross-community bridge._
- **Why does `SettingsViewModel` connect `SettingsViewModel` to `IDisposable`, `.From`, `Folio.Core.Settings`, `SettingsSchema`, `.StartWatching`, `SettingsNavigationTests`, `.Post`, `SettingsWindow`, `DisplaySettingsTests`, `.Create`, `SettingsCatalog`, `SettingsStore`, `.Create`, `TabColorDialogViewModel`, `WindowViewModel`, `List`, `DocumentTabViewModel`, `FolioSettings`, `SettingsWindowStructureTests`, `AppViewModel`, `SettingRowViewModel`?**
  _High betweenness centrality (0.033) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `IDisposable`, `.Dispose`, `UpdateDownloadViewModel`, `IExternalLauncher`, `AutosaveService`, `.Register`, `IWorkspaceShell`, `.RenderPdfAsync`, `.Replace_preview_and_summary_render_with_named_rows_and_live_regions`, `FolderWatchTests`, `ReleaseNotesViewer`, `.Post`, `WelcomeViewModel`, `PrimaryShell`, `WorkspaceFileOperationsTests`, `ExternalChangeService`, `CommandRegistry`, `DisplayHost`, `SessionCoordinator`, `TabColorService`, `ReplaceInFilesTests`, `LinkOpenOutcome`, `SettingsStore`, `TabColor`, `IClipboard`, `TabColorDialogViewModel`, `Folio.Core.Session`, `SettingsViewModel`, `BannerScene`, `WindowViewModel`, `RecentStore`, `List`, `DocumentTabViewModel`, `FolioSettings`, `UpdateOffer`, `.Register`, `WelcomeInstallInfo`?**
  _High betweenness centrality (0.026) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _3798 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.06060606060606061 - nodes in this community are weakly interconnected._
- **Should `Folio for AI agents: `folio mcp`` be split into smaller, more focused modules?**
  _Cohesion score 0.125 - nodes in this community are weakly interconnected._
# Graph Report - Folio  (2026-12-17)

## Corpus Check
- 1596 files · ~1,472,725 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 23940 nodes · 56575 edges · 978 communities (927 shown, 51 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 5098 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `d67d443e`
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
- LatexPrintExportTests
- markdownIsolation.test.ts
- README.md
- SettingsChangedEventArgs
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
- HistoryStore
- 0023. Bridge protocol: TypeScript types are the source; C# records are generated
- 0024. Bridge messages capped at 1 MiB; larger payloads are chunked
- HtmlFindViewModel
- HistoryRecorderTests
- 0027. Single-instance identity includes user, data dir and elevation
- 0028. Folio.Snap drives the app over the instance pipe behind --automation
- 0029. Layering is enforced by target frameworks and a reflection test
- 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range
- PrintDocumentView
- HistoryPanelViewModel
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
- TabEditor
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
- DocumentEncoding
- BridgeSession
- pdfview/protocol.ts
- toHast.ts
- .Create
- .OpenDocumentAsync
- SessionStore
- SnapStepTests
- preview.ts
- .CreateStore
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
- .ApplyEdits
- DocumentTabViewModel
- ViewMode
- DocumentDataFilesTests
- .SaveAsync
- SettingsWindowStructureTests
- HtmlPreviewSessionTests
- FocusRegion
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
- Folio.Core.Workspace
- PlacementRect
- CommandTests
- SnapRunner
- dependencies
- .Snapshot
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- HistoryStoreTests
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- PrintJobChoicesTests
- IpcMessages.cs
- waitRendered
- JumpListService
- Pipeline
- mapDraw.ts
- AutosaveService
- decisions/README.md
- SettingsStore
- .OpenAndTabsAsync
- ChangeMonitorEngine
- .WriteSettings
- transport.ts
- .FetchTextAsync
- properties
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- FolioLoggingTests
- FindInFilesViewModelTests
- UiStallSampler
- SettingsNavigationTests
- highlight.ts
- ForegroundWatcher
- HistoryViewKind
- SessionRestoreTests
- EngineHarness
- snapshots.spec.ts
- UserStyleStoreTests
- .RunMs
- AutomationHost
- .ForegroundIsOurs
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
- blocks.ts
- properties
- LowIntegrity
- TransferRef
- HistoryView
- HistoryCaptureTests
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
- ShellIntegrationFollowerTests
- .LoadAsync
- WindowCapture
- FolioMcpToolsTests
- ThemeInfo
- enum
- .StartAsync
- TabColor
- FolioApp
- BootstrapperTests
- HistoryPanelViewModelTests
- ExternalChangeServiceTests
- version
- WindowsRegistryAccess
- BridgeSessionHostEditRaceTests
- properties
- .FetchAsync
- TabColorTests
- .Serialize
- BannerScene
- .Register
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
- ActivityFeedViewModel
- HostEditRebaseTests
- Program
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- WorkspaceTreeViewItem
- ShellIntegrationTests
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
- LatexPreviewSessionTests
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- .EnsureInstalledAsync
- reload.spec.ts
- Window
- ConfirmScreenTests
- properties
- WelcomeViewModel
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
- LatexCompileResult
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
- ActivityFeedViewModelTests
- 0181. A folder on the command line says folders open in a later version
- PreviewHandlerObject
- UserControl
- TempDirectory
- ContentPolicy
- QuickOpenViewModelTests
- ResourceDictionary
- Folio.Snap
- BridgeSessionReopenRaceTests
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- src/main.ts
- QuietStart
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- WindowPlacementStoreTests
- PreviewHandlerProcessTests
- WorkspaceTreeLister
- .HasVisibleChild
- TectonicLogParser
- PdfViewChannel
- tokenizeAbbrDefinition
- CommandPaletteTests
- Folio.UiTests
- TestWorkspace
- ObservableObject
- DefaultViewModeTests
- Folio.Core.Settings
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- PreviewSession
- 0834-change-highlights.md
- WorkspaceFileIndex
- BridgeSessionDiffTests
- ReplaceInFilesViewModel
- QuietStartFocusTests
- IFileSystemAccess
- keyboard.ts
- GlobPattern
- WebViewHostWindow
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- ThemeService
- package.json
- properties
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- .Parse
- .Normalize
- HistoryRecorder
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
- HistoryStoreRepairTests
- IAsyncDisposable
- FuzzyMatcherTests
- FileChangeMonitorTests
- ChromeCheckTests
- DisplaySettingsTests
- .From
- 0310-chart-data-files-through-a-bridge-request.md
- 0825-replace-in-files.md
- .ResolveAllowedAsync
- UiLatencyProbe
- .Dispose
- Folio.Core.Preview
- InstanceIdentityTests
- MarkdownHelpers
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- NativeTests
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .ReadAllBytes
- HtmlPreviewView
- .NewDocument
- csv/table.ts
- SettingCardAutomationPeer
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- patch.ts
- PaneWindow
- FolderWatchTests
- BridgeSessionHistoryViewTests
- WpfClipboard
- CommandPaletteFilter
- StaLoop
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- changeMarks.ts
- .Run
- .WithServerAsync
- CopyRichTextTests
- DisplayCheckTests
- HtmlExportTests
- ClipboardImageBlockTests
- WhatChanged
- UiaDriver
- AppPaths
- HtmlPreviewTests
- BridgeTestPage
- GcPauseRecorder
- LatexSources
- DefaultAppViewModelTests
- PdfViewTests
- Performance
- ActivationChokePointTests
- .Create
- csv/README.md
- ExternalChangeService
- CrashDiagnosticsTests
- FolioCommand
- ShellActivation
- .StartAsync
- ExportResources
- PrimaryShell
- Win32ClipboardWriter
- Win32ClipboardReader
- .Write
- EditorHostContext
- Folio.Core.Ipc
- FollowModeViewModel
- SettingCard
- IShellItem
- IFileOperation
- .CopyFixtures
- CancellationToken
- ReplaceUndoRun
- TemplatePartNames
- TabColorTests
- RenderProbe
- DocumentChangeStateMachineTests
- .RewriteAsync
- DiffView
- RequestBlocker
- IDefaultAppsLauncher
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- markdown/table.ts
- mermaidElk.ts
- mermaidKatex.ts
- UserControl
- ExportCss
- PdfExportFileTests
- AutosaveStatusTests
- EncodingAndLineEndingTests
- micromark-util-resolve-all
- UserContentScriptsTests
- InterfaceScaling
- unified
- IRegistryAccess
- topojson-client
- diffView.ts
- DocumentTabControl
- InstallLayoutTests
- 2. Proposed design
- LatexBuildFolderPruner
- PreserveSig
- richCopy.test.ts
- SettingsWindow
- topojson-client.d.ts
- ClipboardHolder
- TestEnvironment
- UpdateOffer
- Task
- DisplayProtocolTests
- .A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture
- Window
- .Open
- FakeConfirmation
- WelcomeInstallInfo
- outlinePanel.ts
- BridgeSessionZoomTests
- e2e/preview.spec.ts
- ScrollSync
- BrowserFreezer
- RemoteAddressGuard
- SemanticVersion
- TestUpdateService
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- FakeFileSystem
- TestApp
- NativeMethods
- DocumentFolderFilesLoadTests
- 0342. Polling fallback and poll-only network and WSL paths
- RecoveryNoticeViewModel
- AutosaveStatusViewModel
- PreviewContentPolicy
- Folio.PreviewHandler.Interop
- nodes.ts
- .EnumerateCore
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- Decision
- ThreadCpuClock
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- DefaultAppViewModel
- Native
- FakeUpdateService
- .Check
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- SnapCommandStepTests
- .Replace_preview_and_summary_render_with_named_rows_and_live_regions
- Folio.Core.Clipboard
- WorkspaceFileIndexTests
- TextDocument
- TestOutputLogger
- DefaultViewMode
- themes.spec.ts
- VelopackUpdateService
- CommandPaletteViewModel
- navigate.ts
- outline/extract.ts
- BackgroundPrimaryProcess
- .Parse
- UpdateDownloadTests
- RecentStoreOptions
- TectonicCompiler
- Button
- styleContrast.ts
- PrintExportTests
- UiaAudit
- UninstallCleanupTests
- UserControl
- NativeClipboard
- ContentZoomTests
- ShellRecycleBin
- IWorkspaceFileSystem
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second
- 0824-find-and-replace-in-the-open-document.md
- ResourceDictionary
- RecordingTransport
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- DialogService
- Task
- .HostFor
- Folio.PreviewHandler.Tests.Infrastructure
- history.spec.ts
- 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle
- 0532. view.reveal selects a range: optional endLine and endColumn
- syntaxMathText.ts
- PreviewWebView
- TabColorService
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- PrintSettingsTests
- .StartAsync
- FileAssociations
- BridgeSessionFocusTests
- 0513. Reopening the page from Core reads and folds the page's text first
- FocusRegionsTests
- DefaultAppTests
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
- BridgeReceiveMemoryTests
- FakeDispatcher
- .RunIntegrationHook
- .TryNormalize
- LauncherProcessTests
- AppPagePolicy
- Build Spec: Folio, a Windows document viewer/editor
- FakeReporter
- csvReload.spec.ts
- .Convert
- Monaco
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view
- index.ts
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- HtmlDocumentExportTests
- required
- AutomationPopups
- Task
- .Post
- Program
- ChromeGuardTests
- UserControl
- ActivityPanelTests
- UserControl
- IShellItem
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- 0835. Activity feed and follow mode: what changed in the open folder, and following the file being written
- EditorHarness
- required
- EventLog
- .Dispose
- .RunAsync
- SessionJson
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- IClipboard
- 6. Bridge v1 protocol
- fragment.ts
- DefaultAppBannerTests
- .Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects
- .Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- ActivityPanel
- UpdateDownloadViewModel
- 0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view
- .FitTo
- DisplayEndpoint
- M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)
- 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme
- .Compute
- FindInFilesPanel
- UserControl
- VisibleWhen
- UpdateFeed
- OwnedWindowCaptureTests
- Folio.slnx
- StalledTimerClock
- UserCssLayer
- DisplayProtocol
- 0816. Framework images are paged in off the UI thread after startup
- ResultsTree
- .UntilAsync
- 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB
- PageList
- Releasing Folio
- 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text
- changeMarks.spec.ts
- .ConnectAsync
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- .Build
- .RunAsync
- Contributing to Folio
- DocumentLoadThreadPoolTests
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- ConsoleAndDialogReporter
- FakeWatcher
- Folio user guide
- TabColorStore
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- FakeTime
- Folio 0.9.7 beta
- PreviewTheme
- Window
- Folio
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- IDialogService
- htmlDocumentExport.spec.ts
- Folio.Core.Paths
- PathPolicy
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- .ListIn
- 0292. What a document may configure in Mermaid
- ProcessIntegrity
- WindowsAssociationQuery
- 0712. MCP tool schemas and error shapes
- SettingsWindowLoadTests
- Folio.Core.Integration
- urlPolicy.ts
- .ReadTextAsync
- M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)
- bridge/protocol.ts
- Program
- HistorySettingsTests
- 0721. Associations and the PATH entry point into `current\`, Velopack's stable location
- pdfView.spec.ts
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- Built-in MCP server (folio-8mi)
- TextBlock
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size
- 0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors
- UpdateDownloadBar
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH
- .GetFileInformationByHandle
- 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings
- ReleaseConfigurationTests
- Folio.Snap.csproj
- Folio.ViewModels.csproj
- 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside
- Parsers
- 0822-release-notes-in-the-update-flow.md
- 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper
- IDisposable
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
- M9 Local history  (status: in progress; sections below are per task)
- UserContentFiles
- ThemeCustomCssPayload
- Security policy
- render
- JitMethodMap
- Folio.UiTests.csproj
- Code signing policy
- DocumentFolderFilesTests
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- HistoryStoreLock
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- 0216. Interim preview link and image policy until sanitization and remote content land
- QueryBox
- 0714. Display commands never take the foreground
- Folio.App.Wpf.csproj
- enum
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- WelcomeWindowTests
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- NarrowSearchBox
- PanePeer
- .A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones
- .SeedAsync
- 0818. Free code signing through the SignPath Foundation
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- Folio.PreviewHandler.Tests.csproj
- ReleaseNotesViewer
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- syntaxMark.ts
- 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user
- 0320. Render-complete waits for the images of the render
- .MakeNonActivating
- diff.spec.ts
- DocumentObserver
- plates/README.md
- Form
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- 0221. Line-ending conversion and the page's model EOL
- 0390. Raw HTML with an author background and no colour gets a contrasting text colour
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- 0831. The UI latency probe keeps a foreground sample in flight at all times
- 0808. Settings window: pages, search, Changed filter and reset to default
- Folio 0.9.3 beta
- Folio 0.9.4 beta
- .TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched
- LatexBuildFolderPrunerTests
- 0833. Local history: a version of a document each time it changes, kept in Folio's data folder
- Header
- Reset
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- UserControl
- WorkspaceTreeView
- definitions
- Root
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- 0817. Snap runs under a temporary drive letter
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- 0807. Large preview patches run in time slices; a first render shows its top while the rest is built
- Folio 0.9.5 beta
- 0542. Quick Open without a folder: recent files and Open Folder
- Make Folio the default (folio-4x5.14)
- .Show
- FolioWindowScale
- RegionAutomationPeer
- Changelog
- ContentScroll
- ItemPeer
- NavColumn
- LatexProblemList
- FolioSettings
- BackgroundPrimaryLaunchTests
- Self-contained HTML export (folio-u6y.2)
- BridgeRecords.g.cs
- 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1
- DefaultAppsTests
- .RetryUntilStoppedAsync
- UserControl
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- ChangeMarksChromeTests
- ApplyReplaceButton
- ShellRecycleBinTests
- M1 Shell  (status: gate passed, tag m1, 2026-12-10)
- Velopack packaging (folio-4x5.1)
- SummaryList
- HistoryPanelTests
- Folio.Core.Documents
- LargeDocumentTests
- hast-util-from-html
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- FakeFeedHost
- 0826. Update download progress: a bar under the menu, with Cancel
- 0341. Self-save suppression: registration before the write, no time window after it
- ChoiceGroupPanel
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- IpcException
- 0235. Content policy bridge messages and the page's typed `request()`
- 0131. BridgeSession: how Core and the editor page stay in step
- Folio 0.9.0 beta
- 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported
- IAutomationSurface
- FormatInfo
- EditorFocusTests
- 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows
- 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source
- mdast-util-math
- ActivityFeedUiTests
- Progress
- 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped
- micromark-extension-math
- micromark-util-character
- AutomationProtocol
- FakeTimeProvider
- remark-parse
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- Zoom and interface size (folio-4x5.16)
- Explorer preview pane (folio-4x5.4)
- File associations (folio-4x5.2)
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio
- winget manifest for Folio
- Folio 0.9.1 beta
- 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP
- ChangeMarksSettingsTests
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- .Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)
- 0322. Snapshot baselines are compared in CI with a tolerance
- Folio 0.9.6 beta
- mdast-util-definition-list
- List
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- 0543. Quick Open command, shortcut and window
- ShellExternalLauncher
- 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel
- hast-util-to-html
- 0601. HTML export images: page tokens, embedded by the host under the preview's own rules
- sources/README.md
- 0819. Folio on winget
- monaco-editor
- 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request
- Host
- 0801. Performance budgets for v1 and how they are measured
- Folio 0.9.2 beta
- Breadcrumb
- Folio 0.9.8 beta
- vite.pdfview.config.ts
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- StatusZoomButton
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- EditorHostOptions
- WelcomeWindow
- Node
- 0713. Render report: a `render.report` bridge request read from the preview DOM
- ChangeMarkCommandTests
- .Diagnose
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- .Describe
- 0026. Persistence: settings roaming, state and caches local, one override for tests
- Kind
- Peer
- 0133. One build id, stamped into Folio.exe and the editor bundle
- BridgeConstants.g.cs
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- FakeQuery
- WpfUiDispatcher
- github-slugger
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- .render
- 5. WebView2 process model
- 0810. A launch that cannot reach or become the primary says why when nobody can see stderr
- .MoveRegionFocusAsync
- 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts
- AutomationPeer
- 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download
- 0720. Per-user file associations and "Open with Folio": registered, never made the default
- 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page
- mdast-util-to-hast
- micromark-util-symbol
- remark-gfm
- shiki
- vega-interpreter
- vega-lite
- yaml
- 0832. SharedFile.ReadUpToAsync opens, reads and closes on one thread; atomic writes wait out a momentary hold
- .Index
- 0200. LaTeX is out of the initial release
- 0201. LaTeX is back in scope
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0324. The host confirms the page's render state before a capture
- 0332. The map scope allowlist
- 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows
- 0540. Quick Open scoring: subsequence match, best alignment, filename over folder
- 0611. Print the export document in a hidden, locked-down WebView2
- 0805. The HTML view's live reload pauses above the preview limit
- 0829. Old LaTeX build folders are pruned at startup
- Export to PDF and Print (folio-u6y.1)
- Description
- Print and PDF of HTML documents (folio-hgo)
- Folio 0.9.9 beta
- tasks.node.test.ts
- CommandPaletteWindowPresenter.cs
- 0132. Every save first flushes the page and checks the LF hash
- 0182. Prune the recent list after first paint, on the thread pool
- 0253. Table view: scroll sync by source line, off while sorted
- 0282. When a task checkbox is clickable, and how it behaves
- 0283. Task toggle tests: what is covered where
- 0525. Opening a folder: the window's workspace, or a new window
- 0612. Print and PDF scope: Markdown only for 1.0 work so far
- 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates
- 0827. Window tests and screenshots stop clearly when the displays sleep
- 0828. The .tex file-association toggle returns
- Intermittent ViewModels tests (folio-hks)
- First-run Welcome and opt-in PATH (folio-4x5.12)
- .PdfFillColours
- DefaultAppNotice
- CommandIds.cs
- RecordingLauncher
- Knob
- PART_ContentHost
- katex

## God Nodes (most connected - your core abstractions)
1. `Window` - 293 edges
2. `DocumentTabViewModel` - 223 edges
3. `BridgeSession` - 148 edges
4. `AppViewModel` - 141 edges
5. `Folio.Core.Documents` - 125 edges
6. `TextDocument` - 123 edges
7. `HtmlPreviewView` - 114 edges
8. `Folio.ViewModels.Shell` - 106 edges
9. `Folio.Core.Settings` - 96 edges
10. `WindowViewModel` - 92 edges

## Surprising Connections (you probably didn't know these)
- `BridgeTestPage` --references--> `DiffOpenPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `BridgeTestPage` --references--> `ClipboardRichSelectionPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `Fixture` --references--> `List`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/EditorKeyboardTests.cs → src/Folio.App.Wpf/Controls/LatexErrorPanel.xaml
- `RecordingLauncher` --references--> `List`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/HtmlPreviewTests.cs → src/Folio.App.Wpf/Controls/LatexErrorPanel.xaml

## Import Cycles
- None detected.

## Communities (978 total, 51 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.07
Nodes (27): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+19 more)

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
Cohesion: 0.11
Nodes (13): GeneratedRegex, IEnumerable, int, IReadOnlyList, Regex, Uri, ReleaseNotes, VersionNotes (+5 more)

### Community 7 - "generate-large.mjs"
Cohesion: 0.06
Nodes (35): Article, ADR-0807, Observed, cache, dir, generateDocument(), generateMarkdown(), percentile() (+27 more)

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

### Community 24 - "LatexPrintExportTests"
Cohesion: 0.12
Nodes (17): Printer, byte, Dictionary, DocumentTabViewModel, Fact, FakeBuild, FakeBuilds, FakeDialogs (+9 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "README.md"
Cohesion: 0.20
Nodes (5): Agent instructions, Artwork, Development and test only (not shipped), License rule, Third-Party Notices

### Community 27 - "SettingsChangedEventArgs"
Cohesion: 0.13
Nodes (13): SettingsChangedEventArgs, Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func (+5 more)

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "explorerPreview/main.ts"
Cohesion: 0.04
Nodes (48): ADR-0266, app, asyncBlocks, codeTools, notice, pane, preview, rendered() (+40 more)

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
Cohesion: 0.06
Nodes (22): ActivationWindow, ItemCollection, bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet (+14 more)

### Community 48 - "HistoryStore"
Cohesion: 0.06
Nodes (35): IndexLine, IndexState, byte, DateTimeOffset, JsonElement, ReadOnlySpan, HistoryIndex, IndexLine (+27 more)

### Community 49 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 50 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 51 - "HtmlFindViewModel"
Cohesion: 0.06
Nodes (27): Actions, Pane, Query, KeyEventArgs, KeyEventArgs, HtmlFindEventArgs, HtmlFindEventArgs, string (+19 more)

### Community 52 - "HistoryRecorderTests"
Cohesion: 0.09
Nodes (23): ScriptedStore, DateTimeOffset, ReadOnlyMemory, HistoryListResult, HistoryMaintenanceStatus, HistoryReadResult, HistoryReadStatus, HistoryRecordRequest (+15 more)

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

### Community 57 - "PrintDocumentView"
Cohesion: 0.05
Nodes (38): COMException, CancellationToken, Task, Action, bool, byte, CancellationToken, CoreWebView2 (+30 more)

### Community 58 - "HistoryPanelViewModel"
Cohesion: 0.07
Nodes (24): LoadedVersion, SelectionChangedEventArgs, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string, HistoryPanel (+16 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (7): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionTests

### Community 60 - ".Run"
Cohesion: 0.07
Nodes (21): Folio.Setup, IReadOnlyList, Answer, Bootstrapper, IConfirmation, IReporter, ISetupRunner, int (+13 more)

### Community 61 - "CurrentUserPipe"
Cohesion: 0.04
Nodes (59): ConnectedPair, GenericAce, MandatoryLabel, PipeSecurity, SafeAccessTokenHandle, SecurityAttributes, ServerProcess, CancellationToken (+51 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (40): MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange, ThemeInfo (+32 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (42): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+34 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.11
Nodes (5): Fact, InlineData, string, Theory, CommandLineParserTests

### Community 65 - "DisplayHost"
Cohesion: 0.13
Nodes (16): CancellationToken, Dispatcher, Func, IEnumerable, ILogger, IReadOnlyList, MainWindow, Shell (+8 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.06
Nodes (38): IncomingPayload, PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel (+30 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (28): Payload, ValueTask, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion (+20 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "TabEditor"
Cohesion: 0.03
Nodes (47): Adopted, ColumnDefinition, Created, Grid, SpareEditor, EditorHostPanel, bool, Dictionary (+39 more)

### Community 70 - "client.ts"
Cohesion: 0.03
Nodes (108): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+100 more)

### Community 71 - "PdfPreviewView"
Cohesion: 0.03
Nodes (53): CoreWebView2ContextMenuItem, CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState (+45 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.05
Nodes (37): Document, Dispatcher, ILogger, string, Task, TimeSpan, ShellSession, RecoveredBuffer (+29 more)

### Community 73 - ".TryDelete"
Cohesion: 0.21
Nodes (10): CancellationToken, Exception, FileStream, int, ReadOnlySpan, AtomicWriter, DocumentSaveException, SaveFailureReason (+2 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (26): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, Lock, Task (+18 more)

### Community 75 - "session.ts"
Cohesion: 0.03
Nodes (70): ADR-0050, ADR-0122, fromMonacoChanges(), ChangeMarksCountPayload, ChangeOrigin, CommandInvokePayload, DiffStatePayload, DocApplyEditsPayload (+62 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.06
Nodes (31): DateOnly, ILoggerProvider, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, DateTimeOffset (+23 more)

### Community 77 - "editing.ts"
Cohesion: 0.10
Nodes (35): ADR-0241, MarkdownHelperHost, ADR-0240, Anchor, assemble(), carries(), comparePos(), DraftEdit (+27 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.15
Nodes (11): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, Task, Theory (+3 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.16
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.12
Nodes (13): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+5 more)

### Community 81 - ".Find"
Cohesion: 0.10
Nodes (19): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, AutomationElement, CancellationToken (+11 more)

### Community 82 - "EditorWebView"
Cohesion: 0.04
Nodes (52): Decorator, Uri, CoreWebView2Environment, Dispatcher, Func, Lock, string, Task (+44 more)

### Community 83 - "DocumentEncoding"
Cohesion: 0.08
Nodes (26): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlyMemory, ReadOnlySpan, DocumentCodec (+18 more)

### Community 84 - "BridgeSession"
Cohesion: 0.04
Nodes (45): CorePush, EditorActionEventArgs, OutlineToggleEventArgs, Page, PageEdit, ChangeMarksCountPayload, CommandInvokePayload, DiffStatePayload (+37 more)

### Community 85 - "pdfview/protocol.ts"
Cohesion: 0.06
Nodes (50): channel(), start(), ADR-0203, WebViewChannel, clamp01(), clampPosition(), PageBox, readPosition() (+42 more)

### Community 86 - "toHast.ts"
Cohesion: 0.12
Nodes (25): collectHeadings(), abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations() (+17 more)

### Community 87 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.11
Nodes (12): CancellationToken, Task, OpenDocumentResult, Fact, Task, DisplayOpenActivationTests, DocumentTabViewModel, Fact (+4 more)

### Community 89 - "SessionStore"
Cohesion: 0.04
Nodes (59): int, IReadOnlyDictionary, HotExitReference, SessionModel, SessionTab, SessionWindow, TabViewState, bool (+51 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.11
Nodes (11): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair (+3 more)

### Community 91 - "preview.ts"
Cohesion: 0.02
Nodes (113): RenderCompletedPayload, RenderReportProblem, TaskToggleOutcome, TaskToggleRequest, ADR-0280, DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled() (+105 more)

### Community 92 - ".CreateStore"
Cohesion: 0.09
Nodes (43): AsyncLocal, Buffer, Expect, Scenario, SessionRestoreResult, CancellationToken, Fact, Task (+35 more)

### Community 93 - "LatexPreviewSession"
Cohesion: 0.05
Nodes (30): LatexPreviewSession, IEnumerable, IReadOnlyList, LatexDiagnosticItem, bool, byte, CancellationToken, CancellationTokenSource (+22 more)

### Community 94 - "FolioActivationWatcher"
Cohesion: 0.09
Nodes (19): GuiThreadInfo, LastInputInfo, bool, DateTime, Dictionary, HashSet, int, LibraryImport (+11 more)

### Community 95 - "ReleaseNotesFlowTests"
Cohesion: 0.20
Nodes (5): Fact, RecordingLauncher, string, Task, ReleaseNotesFlowTests

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "SnapDrive"
Cohesion: 0.11
Nodes (12): Fact, PathGuardTests, HashSet, IEnumerable, PathGuard, bool, Func, LibraryImport (+4 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.12
Nodes (8): ReadOnlyMemory, EncodedDocument, Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - "asyncBlocks.ts"
Cohesion: 0.03
Nodes (85): AsyncBlockCounts, AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild() (+77 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.06
Nodes (23): AsyncRelayCommand, bool, CultureInfo, DefaultAppViewModel, Dictionary, double, EventArgs, IAsyncRelayCommand (+15 more)

### Community 101 - "Window"
Cohesion: 0.01
Nodes (275): AllowRemoteContent, AskToMakeDefault, AutoReloadWhenClean, AutosaveDelayError, AutosaveDelayText, AutosaveEnabled, CanOpenSettingsFolder, CanOpenStylesheet (+267 more)

### Community 102 - "CrashHandler"
Cohesion: 0.06
Nodes (23): DispatcherUnhandledExceptionEventArgs, LoggerFactory, DateTimeOffset, Exception, Func, ILogger, int, string (+15 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (17): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, long (+9 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.18
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Fact, IEnumerable, ITestOutputHelper, string (+5 more)

### Community 105 - "RenderReport"
Cohesion: 0.12
Nodes (15): RenderReport, CancellationToken, Task, CancellationToken, Task, RenderReports, CancellationToken, DocumentTabViewModel (+7 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.13
Nodes (14): ChoiceOption, ChoiceRequest, ConfirmRequest, OpenFileRequest, SaveFileRequest, UnsavedChangesChoice, UnsavedDocument, IReadOnlyList (+6 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.12
Nodes (10): IReadOnlyList, Column, Line, LfText, Fact, InlineData, Theory, TextDocumentEditTests (+2 more)

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.03
Nodes (48): LatexCompiledPdf, ReadOnlySpan, WordCounter, DocumentTabViewModel, bool, CancellationToken, Column, Exception (+40 more)

### Community 109 - "ViewMode"
Cohesion: 0.06
Nodes (29): ViewMode, createEditorFind(), FindControllerLike, FindStateLike, MONACO_FIND_IDS, ADR-0824, EditorFindTarget, FindCommand (+21 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.16
Nodes (11): CancellationToken, Task, DocumentFile, ReadOnlyMemory, SaveResult, ISelfSaveRegistry, CancellationToken, Fact (+3 more)

### Community 112 - "SettingsWindowStructureTests"
Cohesion: 0.14
Nodes (11): double, SettingsLayout, Action, DependencyObject, Fact, IEnumerable, InlineData, Theory (+3 more)

### Community 113 - "HtmlPreviewSessionTests"
Cohesion: 0.16
Nodes (14): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, long, Path (+6 more)

### Community 114 - "FocusRegion"
Cohesion: 0.15
Nodes (12): CancellationToken, Task, DocumentTabViewModel, IReadOnlyDictionary, IReadOnlyList, string, WindowViewModel, FocusLayout (+4 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.03
Nodes (65): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+57 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.09
Nodes (17): RelayCommand, ExternalChangeActions, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand (+9 more)

### Community 117 - "AppViewModel"
Cohesion: 0.02
Nodes (65): AutomationHost, DisplayHost, SettingsWindowInfo, Dispatcher, ILogger, MethodImpl, string, TestCrashCommands (+57 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "FileChangeMonitor"
Cohesion: 0.05
Nodes (41): Exclude, Input, ChangeEvent, CancellationTokenSource, Channel, ChannelReader, Exception, Func (+33 more)

### Community 120 - "docId"
Cohesion: 0.06
Nodes (39): docId, headingIndex, line, state, DocFlushPayload, DocGetTextPayload, ViewRevealPreviewPayload, ViewStatePayload (+31 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.12
Nodes (19): Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func (+11 more)

### Community 122 - "exporter.test.ts"
Cohesion: 0.06
Nodes (49): blobToDataUrl(), buildStylesheet(), escapeStyleText(), ExportStyles, externalUrls(), inlineFonts(), isDataUrl(), neutralizeUserCss() (+41 more)

### Community 123 - ".Add"
Cohesion: 0.11
Nodes (19): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+11 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.14
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "Folio.Core.Workspace"
Cohesion: 0.20
Nodes (5): Folio.Core.Workspace, Folio.Core.Tests.Workspace, IOException, RecycleBinException, WorkspaceOperationException

### Community 127 - "PlacementRect"
Cohesion: 0.07
Nodes (25): PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint, UnmanagedCallersOnly (+17 more)

### Community 128 - "CommandTests"
Cohesion: 0.15
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.13
Nodes (17): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, Action, CancellationToken (+9 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (35): dompurify, gemoji, hast-util-sanitize, mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+27 more)

### Community 131 - ".Snapshot"
Cohesion: 0.15
Nodes (7): Fact, string, FileAssociationsTests, IEnumerable, IReadOnlyList, SortedDictionary, InMemoryRegistry

### Community 132 - "SpareEditorTests"
Cohesion: 0.13
Nodes (13): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+5 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.06
Nodes (25): PreviewHeadingRevealEventArgs, CoreWebView2AcceleratorKeyPressedEventArgs, bool, byte, DocumentChangedEventArgs, DocumentTabViewModel, double, EventArgs (+17 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (20): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+12 more)

### Community 135 - "HistoryStoreTests"
Cohesion: 0.16
Nodes (10): Task, CancellationToken, DateTimeOffset, Fact, FakeTimeProvider, InlineData, string, Task (+2 more)

### Community 136 - "NativeMethods"
Cohesion: 0.08
Nodes (18): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+10 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.12
Nodes (10): int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.16
Nodes (15): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, string, TimeProvider, DocumentChangeStateMachine (+7 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - "IpcMessages.cs"
Cohesion: 0.06
Nodes (45): AutomationId, CommandId, AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Name, Task (+37 more)

### Community 142 - "waitRendered"
Cohesion: 0.01
Nodes (142): ADR-0017, ADR-0090, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload, DocOpenPayload, ExportHtmlPayload (+134 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (16): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+8 more)

### Community 144 - "Pipeline"
Cohesion: 0.16
Nodes (8): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, TimeSpan, ChangePipelineTests, Pipeline

### Community 145 - "mapDraw.ts"
Cohesion: 0.06
Nodes (45): RFC-7946, SVG_NAMESPACE, buildMapSvg(), Cached, Lru, MapBlocks, MapBlocksOptions, MapDrawApi (+37 more)

### Community 146 - "AutosaveService"
Cohesion: 0.14
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (92): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision, 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify) (+84 more)

### Community 148 - "SettingsStore"
Cohesion: 0.05
Nodes (39): FileRead, JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode (+31 more)

### Community 149 - ".OpenAndTabsAsync"
Cohesion: 0.07
Nodes (31): Folio.Perf, DateTimeOffset, IReadOnlyDictionary, IReadOnlyList, Process, Regex, string, Task (+23 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (26): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+18 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.10
Nodes (10): Func, Fact, SettingsResetTests, Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir (+2 more)

### Community 152 - "transport.ts"
Cohesion: 0.19
Nodes (8): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), findWebView(), MessageListener, WebView2Transport, WebViewObject

### Community 153 - ".FetchTextAsync"
Cohesion: 0.10
Nodes (19): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, Uri (+11 more)

### Community 154 - "properties"
Cohesion: 0.06
Nodes (35): description, $ref, description, type, DocSetOptionsPayload, description, properties, required (+27 more)

### Community 155 - "0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot"
Cohesion: 0.29
Nodes (7): 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Amendment (folio-72m.24): restore-notice shots, Consequences, Context, Decision, References

### Community 156 - "FolioLoggingTests"
Cohesion: 0.28
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "FindInFilesViewModelTests"
Cohesion: 0.21
Nodes (9): CountingDispatcher, FakeHost, CancellationToken, Fact, Func, Task, TimeProvider, TimeSpan (+1 more)

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (19): Competitors, ReadyThreads, Stall, bool, byte, Dictionary, DllImport, double (+11 more)

### Community 159 - "SettingsNavigationTests"
Cohesion: 0.14
Nodes (6): Fact, Func, InlineData, Task, Theory, SettingsNavigationTests

### Community 160 - "highlight.ts"
Cohesion: 0.03
Nodes (8): ADR-0265, ALIASES, HIGHLIGHT_MAX_LINE, LANGUAGES, Loader, THEMES, ADR-0264, ADR-0815

### Community 161 - "ForegroundWatcher"
Cohesion: 0.11
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, bool, DateTime, Dictionary, int, LibraryImport (+6 more)

### Community 162 - "HistoryViewKind"
Cohesion: 0.05
Nodes (31): HistoryViewKind, HistoryViewKindJsonConverter, HistoryViewKindWire, HistoryOpenDiffPayload, HistoryOpenResult, HistoryOpenVersionPayload, HistoryStatePayload, HistoryVersion (+23 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.24
Nodes (8): Seed, AutomationElement, CancellationToken, Fact, Task, Window, Seed, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.09
Nodes (19): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+11 more)

### Community 165 - "snapshots.spec.ts"
Cohesion: 0.05
Nodes (37): ADR-0124, ADR-0321, ADR-0323, ThemeMode, createMonacoEditorPort(), applyFolioThemes(), hexColor(), themeNameOf() (+29 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (24): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+16 more)

### Community 167 - ".RunMs"
Cohesion: 0.13
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "AutomationHost"
Cohesion: 0.14
Nodes (18): BitmapSource, CancellationToken, Func, ILogger, Image, int, MainWindow, Surface (+10 more)

### Community 169 - ".ForegroundIsOurs"
Cohesion: 0.20
Nodes (7): Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests, Fact, Task

### Community 170 - "LivePreview"
Cohesion: 0.06
Nodes (20): ContentPolicy, stepMark(), stepRun(), show(), RenderedVersion, ADR-0833, connectHost(), goToFirstChangeMark() (+12 more)

### Community 171 - "Folio.App.Wpf.Tests"
Cohesion: 0.04
Nodes (19): Folio.App.Wpf.Tests, Folio.App.Wpf.Services, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs (+11 more)

### Community 172 - "CaptureNativeMethods"
Cohesion: 0.17
Nodes (10): Int32Rect, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint (+2 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (88): ADR-0301, vegaBlocks, createDataReader(), DataReader, ChartBackend, dropUnnamedSymbolRoles(), elementsNamed(), prefixIds() (+80 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.08
Nodes (25): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+17 more)

### Community 176 - "Window"
Cohesion: 0.03
Nodes (66): App.RecoveryNotice, App.Theme, App.UpdateDownload, ChangeMarksAccessibleName, ChangeMarksDisplay, Children, DataContext.CloseTab, DataContext.Window.AutosaveStatus (+58 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.17
Nodes (13): Count, Private, Sample, Action, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - ".WriteAllBytes"
Cohesion: 0.17
Nodes (10): ICollection, Action, Exception, Func, int, ReadOnlySpan, TimeSpan, AtomicFile (+2 more)

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.07
Nodes (23): bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel, bool, DocumentTabViewModel (+15 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "blocks.ts"
Cohesion: 0.06
Nodes (38): ADR-0216, attributeOf(), blockKey(), convert(), cyrb53(), LightElement, lightOf(), LightText (+30 more)

### Community 182 - "properties"
Cohesion: 0.05
Nodes (42): baseVersion, changes, edits, highlight, keepScroll, origin, reason, $ref (+34 more)

### Community 183 - "LowIntegrity"
Cohesion: 0.13
Nodes (13): DllImport, int, IReadOnlyDictionary, IReadOnlyList, nint, Process, string, uint (+5 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "HistoryView"
Cohesion: 0.07
Nodes (21): DiffCloseReason, HistoryVersion, HistoryViewKind, hunkCaption(), RenderedVersionPort, diffStatus(), DiffStatusInput, hasPageRenderedView() (+13 more)

### Community 186 - "HistoryCaptureTests"
Cohesion: 0.17
Nodes (12): CancellationToken, Dictionary, DocumentTabViewModel, Fact, InlineData, IReadOnlyList, Task, TaskCompletionSource (+4 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.16
Nodes (12): RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, Path, RecordingLauncher, RecordingOpener (+4 more)

### Community 188 - "HtmlDocumentExport"
Cohesion: 0.15
Nodes (15): IDocument, IElement, INode, CancellationToken, Func, IHtmlDocument, int, IReadOnlyList (+7 more)

### Community 189 - "EditorHelpersTests"
Cohesion: 0.09
Nodes (14): ForwardedShortcut, IReadOnlyList, string, Gesture, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts (+6 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "HtmlNetworkPathTests"
Cohesion: 0.10
Nodes (19): Listener, Listeners, CancellationTokenSource, Dictionary, Fact, IEnumerable, InlineData, int (+11 more)

### Community 192 - "ClipboardRetryTests"
Cohesion: 0.13
Nodes (17): FakeTime, CancellationToken, Func, int, Task, TimeProvider, TimeSpan, ClipboardReadResult (+9 more)

### Community 193 - "MainWindow"
Cohesion: 0.06
Nodes (17): CancelEventArgs, GridLength, EventArgs, MainWindow, DependencyObject, FrameworkElement, IEnumerable, bool (+9 more)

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
Cohesion: 0.09
Nodes (22): Blocked, Elapsed, Ops, Renames, Action, Dictionary, IDisposable, object (+14 more)

### Community 198 - "HtmlDocumentExportTests"
Cohesion: 0.20
Nodes (10): byte, CancellationToken, Fact, Func, IHtmlDocument, InlineData, string, Task (+2 more)

### Community 199 - "SettingsCatalog"
Cohesion: 0.08
Nodes (24): CultureInfo, Func, IReadOnlyList, string, SettingInfo, SettingsCatalog, SettingsGroupInfo, SettingsPageInfo (+16 more)

### Community 200 - ".SaveNew"
Cohesion: 0.17
Nodes (12): DateTimeOffset, HashSet, int, long, ReadOnlySpan, string, ImageAssets, SavedAsset (+4 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.14
Nodes (10): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, LogLevel (+2 more)

### Community 202 - "FrameworkImageWarmup"
Cohesion: 0.10
Nodes (21): Base, MemoryBasicInformation, nuint, int, LibraryImport, long, MarshalAs, Name (+13 more)

### Community 203 - "ReplaceInFilesTests"
Cohesion: 0.20
Nodes (5): FileReplacePlan, Fact, string, Task, ReplaceInFilesTests

### Community 204 - ".BuildAsync"
Cohesion: 0.07
Nodes (29): FormattableString, ImageSource, PictureSize, Bytes, CancellationToken, Dictionary, End, GeneratedRegex (+21 more)

### Community 205 - "ReplaceInFilesViewModelTests"
Cohesion: 0.25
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

### Community 210 - "ShellIntegrationFollowerTests"
Cohesion: 0.28
Nodes (3): Fact, string, ShellIntegrationFollowerTests

### Community 211 - ".LoadAsync"
Cohesion: 0.07
Nodes (25): DocumentEncodingException, EncodingFitReport, UnrepresentableCharacter, InlineData, Task, Theory, CancellationToken, Fact (+17 more)

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

### Community 213 - "FolioMcpToolsTests"
Cohesion: 0.17
Nodes (14): CallToolResult, CancellationToken, ConcurrentQueue, Exception, Fact, HashSet, InlineData, JsonElement (+6 more)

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
Cohesion: 0.11
Nodes (16): Brush, SolidColorBrush, Dictionary, TabColorBrushes, B, double, G, int (+8 more)

### Community 218 - "FolioApp"
Cohesion: 0.06
Nodes (27): ConditionBase, Item, AutomationElement, CancellationToken, Fact, Id, MenuItem, string (+19 more)

### Community 219 - "BootstrapperTests"
Cohesion: 0.15
Nodes (10): FakeConfirmation, FakeReporter, FakeRunner, Fact, InlineData, IPayloadSource, string, Theory (+2 more)

### Community 220 - "HistoryPanelViewModelTests"
Cohesion: 0.29
Nodes (6): DocumentTabViewModel, Fact, FakePage, Task, TimeSpan, HistoryPanelViewModelTests

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "version"
Cohesion: 0.06
Nodes (36): altVersionId, length, lfSha256, version, description, $ref, DocApplyEditsResult, DocFlushResult (+28 more)

### Community 223 - "WindowsRegistryAccess"
Cohesion: 0.07
Nodes (15): RegistryKey, ILogger, ShellIntegrationStartup, RegistryData, ShellIntegrationPolicy, string, WindowsRegistryAccess, string (+7 more)

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.21
Nodes (13): Task, bool, DocumentTabViewModel, Fact, FakeChangeSource, FakeDialogs, FakeTimeProvider, Func (+5 more)

### Community 225 - "properties"
Cohesion: 0.06
Nodes (36): buildId, forwardedShortcuts, locale, page, protocolVersion, settings, theme, type (+28 more)

### Community 226 - ".FetchAsync"
Cohesion: 0.08
Nodes (27): Lazy, RemoteContentProxies, CancellationToken, Exception, HashSet, HttpClient, HttpRequestMessage, HttpResponseMessage (+19 more)

### Community 227 - "TabColorTests"
Cohesion: 0.08
Nodes (15): L, Func, string, ProjectRoot, ProjectRootKind, ProjectRootResult, IEnumerable, IReadOnlyList (+7 more)

### Community 228 - ".Serialize"
Cohesion: 0.07
Nodes (23): int, JsonElement, JsonSerializerOptions, JsonTypeInfo, ReadOnlySpan, Type, UTF8Encoding, Utf8JsonReader (+15 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (17): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+9 more)

### Community 230 - ".Register"
Cohesion: 0.22
Nodes (7): Guid, IReadOnlyList, string, ExplorerPreviewRegistration, ExplorerPreviewResult, Fact, ExplorerPreviewRegistrationTests

### Community 231 - "WindowViewModel"
Cohesion: 0.04
Nodes (31): Placement, Dispatcher, Point, Size, Vector, ITabDropShell, TabDropHandler, bool (+23 more)

### Community 232 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 233 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 234 - "UserControl"
Cohesion: 0.13
Nodes (14): CloseCommand, Offers, ShowChangesLabel, KeepMineCommand, KeepOpenAsUnsavedCommand, Notice, ReloadCommand, UserControl (+6 more)

### Community 235 - "FindInFilesEngineTests"
Cohesion: 0.27
Nodes (7): Files, Fact, InlineData, Task, Theory, TimeSpan, FindInFilesEngineTests

### Community 236 - "processor.ts"
Cohesion: 0.13
Nodes (22): AbbrDefinition, markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast() (+14 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.02
Nodes (85): ADR-0304, ADR-0306, ADR-0333, config, DIST, outDir, RECORDED_ID, SAMPLES (+77 more)

### Community 239 - ".Args"
Cohesion: 0.06
Nodes (53): Fact, Task, Fact, Task, Fact, Fact, DefaultViewModeTests, Fact (+45 more)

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

### Community 247 - "ActivityFeedViewModel"
Cohesion: 0.08
Nodes (22): bool, DateTimeOffset, Dictionary, int, ITimer, long, ObservableCollection, ReadOnlyObservableCollection (+14 more)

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
Nodes (12): ILogger, IShellChangeNotifier, string, PathSettingMigration, PathSettingMigrationOutcome, ShellIntegration, ShellIntegrationResult, ShellIntegrationRun (+4 more)

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.23
Nodes (9): CancellationToken, CancellationToken, Fact, IEnumerable, string, Task, WindowViewModel, FakeRecycleBin (+1 more)

### Community 255 - "Folio.ViewModels.QuickOpen"
Cohesion: 0.15
Nodes (9): Folio.App.Wpf.QuickOpen, Folio.ViewModels.QuickOpen, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText, QuickOpenWindowPresenter (+1 more)

### Community 256 - "FolioMcpTools"
Cohesion: 0.11
Nodes (26): IDictionary, JsonWriterOptions, McpServerOptions, DisplayViewMode, CancellationToken, ILoggerFactory, Stream, string (+18 more)

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "SetupArgumentsTests"
Cohesion: 0.17
Nodes (8): IReadOnlyList, string, SetupArguments, Fact, InlineData, LibraryImport, Theory, SetupArgumentsTests

### Community 259 - "OutlinePanel"
Cohesion: 0.16
Nodes (3): ObservedDocument, combineObservers(), OutlinePanel

### Community 260 - "SelfSaveSuppressor"
Cohesion: 0.09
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
Cohesion: 0.14
Nodes (14): TabOpener, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher, FakeTectonic (+6 more)

### Community 266 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.22
Nodes (9): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Amendment (2026-12-11, folio-8gx.7): one choke point for activation, Amendment (2026-12-11, folio-cat), Consequences, Context, Decision, References (+1 more)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - ".EnsureInstalledAsync"
Cohesion: 0.11
Nodes (20): HttpMessageHandler, Memory, MemoryStream, Release, SeekOrigin, Stream, CancellationToken, Fact (+12 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.11
Nodes (18): ANIMATED, BASE, docOpen(), emit(), FADE, lineOf(), modelText(), open() (+10 more)

### Community 270 - "Window"
Cohesion: 0.04
Nodes (45): AddToPath, CommandFolder, DoneCommand, FoldersChoice.Description, FoldersChoice.HasTag, FoldersChoice.Label, FoldersChoice.TagText, HtmlChoice.Description (+37 more)

### Community 271 - "ConfirmScreenTests"
Cohesion: 0.11
Nodes (9): Folio.Setup.Tests, IPayloadSource, ConfirmScreen, Fact, InlineData, Theory, ConfirmScreenTests, Stream (+1 more)

### Community 272 - "properties"
Cohesion: 0.07
Nodes (29): const, description, type, const, description, type, const, description (+21 more)

### Community 273 - "WelcomeViewModel"
Cohesion: 0.13
Nodes (10): Task, DefaultAppViewModel, IReadOnlyList, IRelayCommand, WelcomeViewModel, Fact, Task, TaskCompletionSource (+2 more)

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
Cohesion: 0.17
Nodes (14): Monitor, FileChange, Temp, TimeSpan, AgentWrites, CancellationToken, Fact, IDisposable (+6 more)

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

### Community 308 - "LatexCompileResult"
Cohesion: 0.05
Nodes (37): RootBuild, bool, CancellationTokenSource, DateTimeOffset, Dictionary, Handle, IEnumerable, ILogger (+29 more)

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
Cohesion: 0.05
Nodes (23): Folio.ViewModels.TabColors, Folio.ViewModels.Settings, Folio.ViewModels.Display, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Session, Folio.App.Wpf.TabColors, Folio.ViewModels.Workspace (+15 more)

### Community 314 - ".PathsIn"
Cohesion: 0.30
Nodes (4): string, ReleaseNotesFiles, Fact, ReleaseNotesFilesTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.18
Nodes (6): HashSet, WorkspaceFileOperations, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.16
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 317 - "NativeMethods"
Cohesion: 0.07
Nodes (16): PaintStruct, byte, char, Guid, int, LibraryImport, MarshalAs, nint (+8 more)

### Community 318 - "BridgeSessionReloadTests"
Cohesion: 0.31
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir, BridgeSessionReloadTests

### Community 319 - "FindInFilesViewModel"
Cohesion: 0.08
Nodes (18): bool, DocumentTabViewModel, Func, int, ITimer, Lock, object, ObservableCollection (+10 more)

### Community 320 - "0142. Host edits to a suspended editor page: verified with Monaco"
Cohesion: 0.33
Nodes (5): 0142. Host edits to a suspended editor page: verified with Monaco, Consequences, Context, Decision, References

### Community 321 - "ActivityFeedViewModelTests"
Cohesion: 0.18
Nodes (8): FileChangeKind, FileContentSnapshot, FolderEntryChange, FolderEntryChangeKind, Fact, string, Task, ActivityFeedViewModelTests

### Community 322 - "0181. A folder on the command line says folders open in a later version"
Cohesion: 0.40
Nodes (5): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References

### Community 323 - "PreviewHandlerObject"
Cohesion: 0.06
Nodes (16): Guid, int, PreserveSig, HResult, IClassFactory, IInitializeWithFile, IInitializeWithStream, IObjectWithSite (+8 more)

### Community 324 - "UserControl"
Cohesion: 0.08
Nodes (28): CanClear, CanCompareWithCurrent, CanCompareWithPrevious, CanRestore, HasItems, IsLoading, NoteText, SizeChangeText (+20 more)

### Community 325 - "TempDirectory"
Cohesion: 0.08
Nodes (14): CoreWebView2WebResourceRequestedEventArgs, Dictionary, long, string, PdfViewHosting, PdfViewRequest, PdfViewRequestKind, Lazy (+6 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - "QuickOpenViewModelTests"
Cohesion: 0.25
Nodes (8): Model, Opened, Task, Fact, Func, string, Task, QuickOpenViewModelTests

### Community 328 - "ResourceDictionary"
Cohesion: 0.12
Nodes (22): (AutomationProperties.AutomationId), IsDimmed, IsSeparated, MatchCountText, Row.IsChild, Row.IsVisible, Row.TagGlyph, Row.TagText (+14 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.18
Nodes (10): A simulated install (`simulatedInstallRoot`, ADR 0731), Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Display check (ADR 0827, folio-8gx.14), Folio.Snap, Manifest (version 1), Run, Safety (+2 more)

### Community 330 - "BridgeSessionReopenRaceTests"
Cohesion: 0.18
Nodes (14): Cause, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string, Task (+6 more)

### Community 331 - "GitIgnoreFile"
Cohesion: 0.13
Nodes (11): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, Fact, MemberData (+3 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.15
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - "src/main.ts"
Cohesion: 0.03
Nodes (85): PageRegion, PAGE_BUILD_ID, ADR-0133, createTableWorkerBackend(), changedPlacesText(), LiveAnnouncer, ADR-0834, EXPORT_STYLES (+77 more)

### Community 335 - "QuietStart"
Cohesion: 0.13
Nodes (13): int, IReadOnlyList, long, Task, TaskCompletionSource, Window, QuietStart, Fact (+5 more)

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

### Community 340 - "WindowPlacementStoreTests"
Cohesion: 0.14
Nodes (10): int, IReadOnlyList, JsonObject, object, string, WindowPlacementStore, Fact, InlineData (+2 more)

### Community 341 - "PreviewHandlerProcessTests"
Cohesion: 0.13
Nodes (19): Func, Action, DllImport, Guid, Process, StrategyBasedComWrappers, string, TimeSpan (+11 more)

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

### Community 347 - "CommandPaletteTests"
Cohesion: 0.20
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "TestWorkspace"
Cohesion: 0.15
Nodes (15): AutomationElement, CancellationToken, Dictionary, DllImport, Fact, int, MarshalAs, nint (+7 more)

### Community 350 - "ObservableObject"
Cohesion: 0.08
Nodes (17): ObservableObject, RadioButton, DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TabColorDialog (+9 more)

### Community 351 - "DefaultViewModeTests"
Cohesion: 0.23
Nodes (6): DocumentTabViewModel, Fact, InlineData, Task, Theory, DefaultViewModeTests

### Community 352 - "Folio.Core.Settings"
Cohesion: 0.06
Nodes (24): Folio.ViewModels.Search, Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.ViewModels.Focus, Folio.Core.Bridge.Protocol, Folio.ViewModels.Tests.Latex, Folio.ViewModels.Latex (+16 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "PreviewSession"
Cohesion: 0.09
Nodes (18): CancellationToken, ReadOnlySpan, PreviewContent, bool, CancellationToken, CancellationTokenSource, Exception, ILogger (+10 more)

### Community 357 - "0834-change-highlights.md"
Cohesion: 0.05
Nodes (35): 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes, Alternatives considered, Consequences, Context, Decision, 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context (+27 more)

### Community 358 - "WorkspaceFileIndex"
Cohesion: 0.13
Nodes (12): bool, CancellationTokenSource, DateTime, HashSet, int, IReadOnlyList, object, string (+4 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.31
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionDiffTests

### Community 360 - "ReplaceInFilesViewModel"
Cohesion: 0.07
Nodes (28): bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind, bool (+20 more)

### Community 361 - "QuietStartFocusTests"
Cohesion: 0.05
Nodes (30): MonitorInfo, StdioClientTransport, IReadOnlyList, Process, ProcessResult, Fact, SecurityIdentifier, ForeignPipeLaunchTests (+22 more)

### Community 362 - "IFileSystemAccess"
Cohesion: 0.11
Nodes (15): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, IFileSystemAccess, PhysicalFileSystemAccess (+7 more)

### Community 363 - "keyboard.ts"
Cohesion: 0.12
Nodes (22): ForwardedShortcut, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike, MODIFIER_CODES (+14 more)

### Community 364 - "GlobPattern"
Cohesion: 0.10
Nodes (13): Regex, string, StringBuilder, TimeSpan, GlobPattern, IEnumerable, int, IReadOnlyList (+5 more)

### Community 365 - "WebViewHostWindow"
Cohesion: 0.11
Nodes (13): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+5 more)

### Community 366 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 367 - "ThemeService"
Cohesion: 0.07
Nodes (24): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+16 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "properties"
Cohesion: 0.07
Nodes (28): content, displayName, languageId, newLineEol, readOnly, type, DocGetTextResult, DocOpenPayload (+20 more)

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
Cohesion: 0.18
Nodes (10): DirectoryInfo, Dictionary, FileSystemInfo, HashSet, IReadOnlyDictionary, long, DocumentFileContent, DocumentFileProblem (+2 more)

### Community 377 - "HistoryRecorder"
Cohesion: 0.05
Nodes (34): Pending, HistorySettings, HistoryRecordStatus, bool, CancellationToken, CancellationTokenSource, ILogger, int (+26 more)

### Community 378 - "UserControl"
Cohesion: 0.05
Nodes (41): CanReplace, CheckedCount, DetailText, ErrorText, Exclude, Include, Inserted, IsChecked (+33 more)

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
Nodes (40): IProgress, CancellationToken, HttpClient, ILogger, int, IProgress, string, Task (+32 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.08
Nodes (28): Gesture, bool, FrozenDictionary, FrozenSet, HashSet, Id, IEnumerable, int (+20 more)

### Community 385 - "UserContentTests"
Cohesion: 0.07
Nodes (21): Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, string, Uri (+13 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.11
Nodes (18): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func, HashSet (+10 more)

### Community 387 - "helpers.ts"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 388 - "HistoryStoreRepairTests"
Cohesion: 0.30
Nodes (7): CancellationToken, DateTimeOffset, Fact, FakeTimeProvider, string, Task, HistoryStoreRepairTests

### Community 389 - "IAsyncDisposable"
Cohesion: 0.27
Nodes (7): IAsyncDisposable, ValueTask, Shell, Fact, FakeDialogs, Task, BridgeSessionCustomCssTests

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.12
Nodes (11): CancellationToken, Func, int, IReadOnlyList, FuzzyHit, FuzzyMatch, FuzzyMatcher, FuzzyRanking (+3 more)

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.19
Nodes (10): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, Task, TimeSpan, ValueTask (+2 more)

### Community 392 - "ChromeCheckTests"
Cohesion: 0.12
Nodes (12): Pixels, double, Fact, int, ChromeCheckTests, double, Height, int (+4 more)

### Community 393 - "DisplaySettingsTests"
Cohesion: 0.10
Nodes (12): double, IReadOnlyList, ZoomLevels, bool, double, EventArgs, Lock, DisplayScale (+4 more)

### Community 394 - ".From"
Cohesion: 0.18
Nodes (10): double, HashSet, Height, Width, PdfPageLayout, PrintPageSize, Fact, InlineData (+2 more)

### Community 395 - "0310-chart-data-files-through-a-bridge-request.md"
Cohesion: 0.07
Nodes (22): 0022. Vega relative data files are read through the bridge, not CORS, Alternatives considered, Consequences, Context, Decision, References, 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47) (+14 more)

### Community 396 - "0825-replace-in-files.md"
Cohesion: 0.04
Nodes (48): 0016. Files that do not round-trip open read-only, Alternatives considered, Consequences, Context, Decision, References, 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered (+40 more)

### Community 397 - ".ResolveAllowedAsync"
Cohesion: 0.15
Nodes (13): SocketsHttpConnectionContext, CancellationToken, Stream, Task, ValueTask, CancellationToken, Fact, Func (+5 more)

### Community 398 - "UiLatencyProbe"
Cohesion: 0.10
Nodes (17): AutoResetEvent, Sampler, Stats, Action, bool, Dispatcher, DllImport, double (+9 more)

### Community 399 - ".Dispose"
Cohesion: 0.09
Nodes (14): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+6 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.06
Nodes (14): Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.Net, Folio.Core.Export, HtmlViewActivityKind, string (+6 more)

### Community 401 - "InstanceIdentityTests"
Cohesion: 0.38
Nodes (3): Fact, string, InstanceIdentityTests

### Community 402 - "MarkdownHelpers"
Cohesion: 0.23
Nodes (4): hasImage(), linesOf(), MarkdownHelpers, EditPlan

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.04
Nodes (64): JsonConverter, JsonSerializerOptions, Type, Utf8JsonReader, Utf8JsonWriter, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire (+56 more)

### Community 404 - "scripts"
Cohesion: 0.20
Nodes (10): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+2 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.15
Nodes (9): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, Queue (+1 more)

### Community 406 - "NativeTests"
Cohesion: 0.15
Nodes (9): Exit, ISetupRunner, Fact, Stderr, Stdout, string, TimeSpan, NativeTests (+1 more)

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - ".ReadAllBytes"
Cohesion: 0.15
Nodes (9): FileSnapshot, CancellationToken, FileShare, SafeFileHandle, Task, SharedFile, Fact, Task (+1 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.03
Nodes (49): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2Find, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, DependencyPropertyChangedEventArgs, Action (+41 more)

### Community 410 - ".NewDocument"
Cohesion: 0.12
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 411 - "csv/table.ts"
Cohesion: 0.05
Nodes (54): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+46 more)

### Community 412 - "SettingCardAutomationPeer"
Cohesion: 0.10
Nodes (8): FrameworkElementAutomationPeer, AutomationControlType, BannerPeer, AutomationControlType, BannerPeer, AutomationControlType, ChoiceGroupAutomationPeer, SettingCardAutomationPeer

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
Nodes (176): ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue(), CLOBBER_PREFIX (+168 more)

### Community 417 - "PaneWindow"
Cohesion: 0.10
Nodes (14): RECT, BitmapSource, Color, Dispatcher, DllImport, Height, int, IntPtr (+6 more)

### Community 418 - "FolderWatchTests"
Cohesion: 0.37
Nodes (4): Fact, Func, string, FolderWatchTests

### Community 419 - "BridgeSessionHistoryViewTests"
Cohesion: 0.31
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionHistoryViewTests

### Community 420 - "WpfClipboard"
Cohesion: 0.18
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

### Community 424 - "changeMarks.ts"
Cohesion: 0.09
Nodes (22): ChangeMarksMode, BlockLines, ChangeMarkTracker, ChangeMarkTrackerOptions, compare(), DEFAULT_CHANGE_MARKS_MODE, EMPTY_MARKS, endOfInserted() (+14 more)

### Community 425 - ".Run"
Cohesion: 0.09
Nodes (18): BitmapDecoder, BitmapPalette, PixelFormat, BitmapSource, Fact, ClipboardDibToPngTests, DependencyObject, FrameworkElement (+10 more)

### Community 426 - ".WithServerAsync"
Cohesion: 0.36
Nodes (6): CancellationToken, Fact, Func, McpClient, Task, FolioMcpServerTests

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
Cohesion: 0.15
Nodes (11): ReadOnlySpan, byte, ReadOnlySpan, PngBlock, byte, Fact, InlineData, Offset (+3 more)

### Community 431 - "WhatChanged"
Cohesion: 0.09
Nodes (9): HostChangeListener, ReloadInfo, ADR-0352, ADR-0821, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup (+1 more)

### Community 432 - "UiaDriver"
Cohesion: 0.10
Nodes (20): Application, ILogger, string, App, SnapElement, AutomationElement, CancellationToken, Func (+12 more)

### Community 433 - "AppPaths"
Cohesion: 0.12
Nodes (13): ILogger, CancellationToken, ILogger, STAThread, Program, Func, string, AutomationLaunchPolicy (+5 more)

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.12
Nodes (22): string, Uri, UserContentHost, Editor, Fact, Func, Html, IReadOnlyList (+14 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.14
Nodes (14): CancellationToken, ConcurrentDictionary, ConcurrentQueue, Dictionary, Func, int, IReadOnlyList, JsonTypeInfo (+6 more)

### Community 436 - "GcPauseRecorder"
Cohesion: 0.13
Nodes (11): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, object, string (+3 more)

### Community 437 - "LatexSources"
Cohesion: 0.15
Nodes (8): GeneratedRegex, int, IReadOnlyList, ReadOnlySpan, Regex, LatexSources, Fact, LatexSourcesTests

### Community 438 - "DefaultAppViewModelTests"
Cohesion: 0.23
Nodes (7): FakeQuery, Fact, InlineData, RecordingLauncher, string, Theory, DefaultAppViewModelTests

### Community 439 - "PdfViewTests"
Cohesion: 0.12
Nodes (20): Pdf, KeyEventArgs, ListBox, MouseButtonEventArgs, string, LatexErrorPanel, DependencyObject, Editor (+12 more)

### Community 440 - "Performance"
Cohesion: 0.12
Nodes (16): Budgets and results (Release, all 24 logical processors), Fewer cores (folio-fh3), Host receive path (folio-8gx.10, ADR 0806), How to rerun, Known issues and follow-ups, Machine and build, Memory (private bytes; Folio plus its WebView2 processes), New tabs and tab switches (one window, a second launch forwards a 4 KiB or 100 KiB file) (+8 more)

### Community 441 - "ActivationChokePointTests"
Cohesion: 0.18
Nodes (7): ForegroundGrant, Func, Fact, InlineData, Regex, Theory, ActivationChokePointTests

### Community 442 - ".Create"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, PrintSettingsViewModelTests

### Community 444 - "ExternalChangeService"
Cohesion: 0.13
Nodes (13): TimeSpan, DocumentChangeOptions, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func, HashSet (+5 more)

### Community 445 - "CrashDiagnosticsTests"
Cohesion: 0.13
Nodes (12): int, string, StringBuilder, UTF8Encoding, CrashReport, CrashReportInfo, Exception, Fact (+4 more)

### Community 446 - "FolioCommand"
Cohesion: 0.09
Nodes (17): EventArgs, ICommand, DelegateCommand, RecentChangedEventArgs, CancellationToken, Exception, Func, string (+9 more)

### Community 447 - "ShellActivation"
Cohesion: 0.11
Nodes (12): ShowPlan, Action, bool, IDisposable, int, Window, ForegroundGrant, NoQuiet (+4 more)

### Community 448 - ".StartAsync"
Cohesion: 0.11
Nodes (24): DocGetTextResult, Fact, string, Task, ContentPolicyTests, Func, Task, TimeSpan (+16 more)

### Community 449 - "ExportResources"
Cohesion: 0.16
Nodes (15): Charset, CancellationToken, Css, Dictionary, HashSet, IReadOnlyList, long, string (+7 more)

### Community 450 - "PrimaryShell"
Cohesion: 0.09
Nodes (18): bool, CancellationToken, DispatcherTimer, ILogger, int, IReadOnlyCollection, IReadOnlyList, Lock (+10 more)

### Community 451 - "Win32ClipboardWriter"
Cohesion: 0.19
Nodes (8): int, IReadOnlyList, LibraryImport, MarshalAs, nint, uint, ClipboardBlock, Win32ClipboardWriter

### Community 452 - "Win32ClipboardReader"
Cohesion: 0.15
Nodes (9): RawImage, Func, int, LibraryImport, MarshalAs, uint, Win32ClipboardReader, ClipboardAttempt (+1 more)

### Community 453 - ".Write"
Cohesion: 0.19
Nodes (8): Action, TimeSpan, DllImport, Fact, IntPtr, MarshalAs, string, HtmlExportFileTests

### Community 454 - "EditorHostContext"
Cohesion: 0.13
Nodes (12): LatexServices, EditorSettings, ThemeInfo, bool, double, int, object, string (+4 more)

### Community 455 - "Folio.Core.Ipc"
Cohesion: 0.05
Nodes (20): Folio.Snap.Tests, Folio.Core.Tests.Ipc, Folio.Core.Tests.Mcp, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Mcp, Folio.Core.CommandLine, Folio.Core.Ipc (+12 more)

### Community 456 - "FollowModeViewModel"
Cohesion: 0.09
Nodes (15): IReadOnlyList, Task, bool, DateTimeOffset, int, ITimer, string, Task (+7 more)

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
Cohesion: 0.11
Nodes (14): Console, Log, Fact, string, Task, LatexRealCompileTests, SortedDictionary, LatexTestData (+6 more)

### Community 461 - "CancellationToken"
Cohesion: 0.10
Nodes (17): CancellationToken, Task, TimeSpan, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened (+9 more)

### Community 462 - "ReplaceUndoRun"
Cohesion: 0.06
Nodes (30): PlanItem, PlanResult, IReadOnlyList, ReadOnlySpan, ReplaceInFilesApplier, FileFingerprint, FileReplaceOutcome, FileReplaceResult (+22 more)

### Community 463 - "TemplatePartNames"
Cohesion: 0.23
Nodes (6): SizeChangedEventArgs, bool, ButtonBase, DependencyObject, Dictionary, TemplatePartNames

### Community 464 - "TabColorTests"
Cohesion: 0.09
Nodes (19): ContextMenu, ContextMenuEventArgs, string, TabContextMenu, Item, ButtonBase, Color, DependencyObject (+11 more)

### Community 465 - "RenderProbe"
Cohesion: 0.10
Nodes (18): BitmapInfoHeader, Centre, Share, ProbeReading, byte, int, IReadOnlyList, LibraryImport (+10 more)

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.14
Nodes (8): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, string, TimeSpan, DocumentChangeStateMachineTests, MachineHarness

### Community 467 - ".RewriteAsync"
Cohesion: 0.23
Nodes (10): Import, Seen, Css, Fact, Func, InlineData, Task, Theory (+2 more)

### Community 468 - "DiffView"
Cohesion: 0.13
Nodes (4): DiffKind, DiffOpenPayload, DiffOpenResult, DiffView

### Community 469 - "RequestBlocker"
Cohesion: 0.08
Nodes (18): Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs (+10 more)

### Community 470 - "IDefaultAppsLauncher"
Cohesion: 0.12
Nodes (11): Uri, DefaultAppStartup, ShellDefaultAppsLauncher, TestAssociationQuery, TestDefaultAppsLauncher, Uri, IDefaultAppsLauncher, Uri (+3 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.05
Nodes (38): HoldAt, JsonSerializerContext, BridgeJsonContext, IpcJsonContext, Dictionary, GeneratedRegex, int, IReadOnlyDictionary (+30 more)

### Community 474 - "markdown/table.ts"
Cohesion: 0.15
Nodes (27): Pos, SelectionLike, Alignment, alignmentOf(), cellSpans(), delimiterCell(), displayWidth(), findTable() (+19 more)

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "UserControl"
Cohesion: 0.06
Nodes (34): CanShowChanges, ChangesNote, CountText, FilterText, Follow.Announcement, Follow.IsOn, IsEmpty, IsOpenInTab (+26 more)

### Community 478 - "ExportCss"
Cohesion: 0.15
Nodes (11): Descriptors, End, Func, IEnumerable, IReadOnlyList, string, StringBuilder, Task (+3 more)

### Community 479 - "PdfExportFileTests"
Cohesion: 0.18
Nodes (8): byte, DllImport, Fact, InlineData, IntPtr, string, Theory, PdfExportFileTests

### Community 480 - "AutosaveStatusTests"
Cohesion: 0.23
Nodes (9): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests (+1 more)

### Community 481 - "EncodingAndLineEndingTests"
Cohesion: 0.13
Nodes (10): Label, Encoding, Id, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task (+2 more)

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.20
Nodes (8): int, string, UserContentScripts, Fact, InlineData, string, Theory, UserContentScriptsTests

### Community 484 - "InterfaceScaling"
Cohesion: 0.20
Nodes (9): Folio.App.Wpf.Display, DependencyProperty, double, Lock, Window, BaseSize, InterfaceScaling, Fact (+1 more)

### Community 486 - "IRegistryAccess"
Cohesion: 0.12
Nodes (12): IRegistryAccess, RegistryValueType, IReadOnlyList, string, PathList, UserPath, UserPathChange, Fact (+4 more)

### Community 488 - "diffView.ts"
Cohesion: 0.11
Nodes (23): ADR-0354, hunkAtLine(), hunkEdit(), hunkEdits(), hunkLine(), isInsertionAtSamePoint(), LineChange, LineSource (+15 more)

### Community 493 - "DocumentTabControl"
Cohesion: 0.05
Nodes (41): Adorner, DpiScale, DrawingContext, MouseEventArgs, bool, DependencyObject, DependencyProperty, double (+33 more)

### Community 494 - "InstallLayoutTests"
Cohesion: 0.12
Nodes (10): ILogger, Func, IReadOnlyList, string, InstallLayout, Fact, InlineData, string (+2 more)

### Community 495 - "2. Proposed design"
Cohesion: 0.10
Nodes (19): 1.1 Inventory, 1.2 Problems, 1. What is there today, 2.10 New things this proposal adds (all small, all optional to approve separately), 2.1 Layout, 2.2 Pages, groups and order, 2.3 Naming and description rules, 2.4 Controls (+11 more)

### Community 496 - "LatexBuildFolderPruner"
Cohesion: 0.10
Nodes (19): Outcome, CancellationToken, DateTime, EnumerationOptions, FileSystemInfo, Func, GeneratedRegex, HashSet (+11 more)

### Community 498 - "richCopy.test.ts"
Cohesion: 0.03
Nodes (85): ClipboardRichSelectionResult, ExportImage, RichClipboardImage, CleanedSelection, cleanSelection(), CODE_FONT_CLASSES, codeTokenStyle(), finish() (+77 more)

### Community 499 - "SettingsWindow"
Cohesion: 0.15
Nodes (7): DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TextBox, SettingsWindow

### Community 501 - "ClipboardHolder"
Cohesion: 0.12
Nodes (16): DllImport, Exception, ManualResetEventSlim, MarshalAs, nint, Stopwatch, Thread, TimeSpan (+8 more)

### Community 502 - "TestEnvironment"
Cohesion: 0.09
Nodes (11): EditorTabOrderTests, Fact, Task, EditorWebViewTests, TestEnvironment, Fact, int, Task (+3 more)

### Community 503 - "UpdateOffer"
Cohesion: 0.18
Nodes (13): Action, CancellationToken, IReadOnlyList, Task, IUpdateService, UpdateOffer, AppViewModel, bool (+5 more)

### Community 504 - "Task"
Cohesion: 0.23
Nodes (9): DocumentTabViewModel, Fact, string, Tab, Task, Window, WindowViewModel, ActivityFeedShowChangesTests (+1 more)

### Community 505 - "DisplayProtocolTests"
Cohesion: 0.05
Nodes (50): CancellationToken, IReadOnlyList, JsonTypeInfo, Task, TimeSpan, DisplayClient, CancellationToken, IReadOnlyList (+42 more)

### Community 506 - ".A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture"
Cohesion: 0.17
Nodes (9): ClipboardRichSelectionResult, RichClipboardImage, DependencyObject, Fact, IEnumerable, string, Task, RichClipboardPasteTests (+1 more)

### Community 507 - "Window"
Cohesion: 0.05
Nodes (46): CanExpand, Color, Visible, DisplayColor, ExpandName, HasPath, IsAutomatic, IsFile (+38 more)

### Community 508 - ".Open"
Cohesion: 0.21
Nodes (12): Call, CancellationToken, Fact, Func, IProgress, IReadOnlyList, Task, TaskCompletionSource (+4 more)

### Community 509 - "FakeConfirmation"
Cohesion: 0.18
Nodes (10): IConfirmation, Answer, ConfirmScreen, IReadOnlyList, FakeConfirmation, Answer, ConfirmScreen, IReadOnlyList (+2 more)

### Community 510 - "WelcomeInstallInfo"
Cohesion: 0.21
Nodes (8): string, FirstRunWelcome, WelcomeInstallInfo, Fact, InlineData, string, Theory, FirstRunWelcomeTests

### Community 511 - "outlinePanel.ts"
Cohesion: 0.15
Nodes (14): OutlineEntry, OutlineKind, OutlineResult, OUTLINE_DEBOUNCE_MS, OUTLINE_STORAGE_KEY, OutlinePanelOptions, readOpen(), ADR-0530 (+6 more)

### Community 512 - "BridgeSessionZoomTests"
Cohesion: 0.31
Nodes (7): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionZoomTests

### Community 513 - "e2e/preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 514 - "ScrollSync"
Cohesion: 0.10
Nodes (8): EditorScrollSurface, Expectation, ScrollSurface, ScrollSync, ScrollSyncOptions, Side, ADR-0217, FakeSurface

### Community 515 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 516 - "RemoteAddressGuard"
Cohesion: 0.14
Nodes (14): HttpRequestException, SocketsHttpHandler, Func, IPAddress, IReadOnlyCollection, Lock, long, ReadOnlySpan (+6 more)

### Community 517 - "SemanticVersion"
Cohesion: 0.11
Nodes (9): IComparable, IEquatable, string, LastRunVersionStore, GeneratedRegex, Regex, string, SemanticVersion (+1 more)

### Community 518 - "TestUpdateService"
Cohesion: 0.09
Nodes (19): Action, bool, CancellationToken, Func, ILogger, int, string, Task (+11 more)

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "FakeFileSystem"
Cohesion: 0.09
Nodes (9): Action, CancellationToken, DateTime, Dictionary, Func, IReadOnlyList, long, FakeFile (+1 more)

### Community 521 - "TestApp"
Cohesion: 0.21
Nodes (10): RepoA, RepoB, T, DocumentTabViewModel, Fact, Task, WindowViewModel, TabColorTests (+2 more)

### Community 522 - "NativeMethods"
Cohesion: 0.08
Nodes (20): Folio.Cli, Folio.Cli.Tests, string, LauncherCommandLine, int, LibraryImport, MarshalAs, nint (+12 more)

### Community 523 - "DocumentFolderFilesLoadTests"
Cohesion: 0.20
Nodes (7): byte, Fact, InlineData, string, Task, Theory, DocumentFolderFilesLoadTests

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 525 - "RecoveryNoticeViewModel"
Cohesion: 0.19
Nodes (8): Func, IRelayCommand, Task, RecoveryNoticeKind, RecoveryNoticeViewModel, Fact, string, RecoveryNoticeViewModelTests

### Community 526 - "AutosaveStatusViewModel"
Cohesion: 0.19
Nodes (7): AppViewModel, bool, EventArgs, PropertyChangedEventArgs, string, WindowViewModel, AutosaveStatusViewModel

### Community 527 - "PreviewContentPolicy"
Cohesion: 0.10
Nodes (16): PageMessagesBefore, Policy, DocumentTabViewModel, Task, IContentPolicyTarget, IDocumentLinkOpener, PreviewContentPolicy, Uri (+8 more)

### Community 528 - "Folio.PreviewHandler.Interop"
Cohesion: 0.06
Nodes (19): Folio.PreviewHandler, Folio.PreviewHandler.Interop, Options, CancellationToken, Guid, long, nint, uint (+11 more)

### Community 529 - "nodes.ts"
Cohesion: 0.10
Nodes (22): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+14 more)

### Community 530 - ".EnumerateCore"
Cohesion: 0.14
Nodes (12): CancellationToken, IEnumerable, int, IReadOnlyList, long, Prefix, Rules, WorkspaceDefaults (+4 more)

### Community 531 - "0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports"
Cohesion: 0.33
Nodes (6): 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports, Alternatives considered, Consequences, Context, Decision, References

### Community 532 - "Decision"
Cohesion: 0.12
Nodes (17): 0800. Crash handler: unsaved buffers survive a crash, the next start says so, Amendment 1 (2026-12-12, folio-8gx.12): buffers get their final name only after the session commit, Consequences, Context, Crash flush (`SessionStore.FlushForCrash`), Crash report (`Core/Diagnostics/CrashReport.cs`), Decision, Decision (+9 more)

### Community 533 - "ThreadCpuClock"
Cohesion: 0.11
Nodes (12): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock, long, Task, uint (+4 more)

### Community 534 - "0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules"
Cohesion: 0.29
Nodes (6): 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules, Alternatives considered, Consequences, Context, Decision, References

### Community 535 - "0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins"
Cohesion: 0.29
Nodes (6): 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins, Alternatives considered, Consequences, Context, Decision, References

### Community 536 - "DefaultAppViewModel"
Cohesion: 0.18
Nodes (6): bool, ILogger, IReadOnlyList, IRelayCommand, string, DefaultAppViewModel

### Community 537 - "Native"
Cohesion: 0.19
Nodes (10): ProcessEntry32, char, Dictionary, int, LibraryImport, MarshalAs, nint, uint (+2 more)

### Community 538 - "FakeUpdateService"
Cohesion: 0.09
Nodes (15): ExitWrites, GatedDownload, Offer, Restart, Offering, Action, CancellationToken, DocumentTabViewModel (+7 more)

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

### Community 543 - "Folio.Core.Clipboard"
Cohesion: 0.13
Nodes (9): Folio.Core.Tests.Clipboard, Folio.Core.Clipboard, ReadOnlySpan, ClipboardEncoding, int, uint, DibFile, Fact (+1 more)

### Community 544 - "WorkspaceFileIndexTests"
Cohesion: 0.30
Nodes (7): CancellationToken, Task, CancellationToken, Fact, Task, TimeSpan, WorkspaceFileIndexTests

### Community 545 - "TextDocument"
Cohesion: 0.06
Nodes (28): Encoder, IncrementalHash, DiskComparison, DiskComparisonResult, DiskState, ReadOnlyReason, LineEnding, LineEndingCounts (+20 more)

### Community 546 - "TestOutputLogger"
Cohesion: 0.17
Nodes (9): ILogger, EventId, Exception, Func, IDisposable, ITestOutputHelper, LogLevel, Stopwatch (+1 more)

### Community 547 - "DefaultViewMode"
Cohesion: 0.26
Nodes (5): DefaultViewMode, Fact, InlineData, Theory, ViewSettingsTests

### Community 548 - "themes.spec.ts"
Cohesion: 0.14
Nodes (7): FIXTURES, open(), payload(), ADR-0234, ADR-0270, ADR-0272, ADR-0815

### Community 549 - "VelopackUpdateService"
Cohesion: 0.12
Nodes (15): Action, bool, CancellationToken, ILogger, Lock, Task, VelopackAsset, VelopackUpdateService (+7 more)

### Community 550 - "CommandPaletteViewModel"
Cohesion: 0.18
Nodes (7): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, Theory, FakePalettePresenter

### Community 551 - "navigate.ts"
Cohesion: 0.17
Nodes (11): outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0406, ADR-0531 (+3 more)

### Community 552 - "outline/extract.ts"
Cohesion: 0.23
Nodes (13): collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings(), markdownHeadings(), MAX_OUTLINE_CHARS (+5 more)

### Community 553 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, short, uint (+4 more)

### Community 554 - ".Parse"
Cohesion: 0.18
Nodes (8): InlineValue, char, IReadOnlyList, Name, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 555 - "UpdateDownloadTests"
Cohesion: 0.17
Nodes (9): CancellationToken, Action, CancellationToken, Exception, Fact, Task, TaskCompletionSource, GatedDownload (+1 more)

### Community 556 - "RecentStoreOptions"
Cohesion: 0.22
Nodes (8): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentDiagnosticCode, RecentStoreOptions

### Community 557 - "TectonicCompiler"
Cohesion: 0.13
Nodes (15): CancellationToken, ILogger, IProgress, IReadOnlyList, string, Task, TimeProvider, TimeSpan (+7 more)

### Community 558 - "Button"
Cohesion: 0.18
Nodes (13): CanPreviewReplace, HasRoot, Replace.CanUndo, Replace.IsPlanning, CancelPlanningButton, CancelPreviewButton, CloseButton, DoneButton (+5 more)

### Community 559 - "styleContrast.ts"
Cohesion: 0.26
Nodes (12): clamp(), component(), functional(), hex(), linear(), luminance(), NAMED, parseToken() (+4 more)

### Community 560 - "PrintExportTests"
Cohesion: 0.13
Nodes (13): FakePrinter, byte, CancellationToken, DocumentTabViewModel, Fact, FakePage, InlineData, string (+5 more)

### Community 561 - "UiaAudit"
Cohesion: 0.20
Nodes (9): Report, AutomationElement, ControlType, HashSet, IEnumerable, int, string, Report (+1 more)

### Community 562 - "UninstallCleanupTests"
Cohesion: 0.23
Nodes (7): Action, TimeSpan, UninstallCleanup, UninstallCleanupResult, Dictionary, Fact, UninstallCleanupTests

### Community 563 - "UserControl"
Cohesion: 0.09
Nodes (15): DetailsLabel, HasDetails, RevealError, ShowDetailsCommand, UserControl, VisibleWhen, Detail, DismissCommand (+7 more)

### Community 564 - "NativeClipboard"
Cohesion: 0.32
Nodes (6): DllImport, IntPtr, MarshalAs, uint, NativeClipboard, UIntPtr

### Community 565 - "ContentZoomTests"
Cohesion: 0.10
Nodes (8): EditorViewState, ViewStatePayload, string, EditorViewStates, DocumentTabViewModel, Fact, Task, ContentZoomTests

### Community 566 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 567 - "IWorkspaceFileSystem"
Cohesion: 0.07
Nodes (16): EnumerationOptions, IEnumerable, IWorkspaceFileSystem, PhysicalWorkspaceFileSystem, WorkspaceEntry, Action, ConcurrentQueue, IEnumerable (+8 more)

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
Cohesion: 0.03
Nodes (71): 0025. Core owns keybindings; the page forwards app shortcuts, Alternatives considered, Consequences, Context, Decision, References, 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys, Alternatives considered (+63 more)

### Community 572 - "ResourceDictionary"
Cohesion: 0.24
Nodes (10): EffectiveColor, Chrome, ColorStripe, Glyph, Label, ResourceDictionary, SelectedBar, Background (+2 more)

### Community 573 - "RecordingTransport"
Cohesion: 0.06
Nodes (31): Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan, ValueTask, BridgeDiagnostic, BridgeDiagnosticLevel (+23 more)

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "DialogService"
Cohesion: 0.19
Nodes (9): IReadOnlyList, object, TextBox, ShellDialog, IReadOnlyList, Task, DialogService, FileTypeFilter (+1 more)

### Community 576 - "Task"
Cohesion: 0.33
Nodes (5): Fact, InlineData, Task, Theory, UpdateCoordinatorTests

### Community 577 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 578 - "Folio.PreviewHandler.Tests.Infrastructure"
Cohesion: 0.10
Nodes (10): Folio.PreviewHandler.Tests.Infrastructure, Folio.PreviewHandler.Tests, DllImport, Lazy, uint, ComSecurity, Dispatcher, Thread (+2 more)

### Community 579 - "history.spec.ts"
Cohesion: 0.15
Nodes (9): liveText(), NEWER, OLDER, open(), openDiff(), request(), ADR-0833, version() (+1 more)

### Community 580 - "0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle"
Cohesion: 0.29
Nodes (6): 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences, Context, Decision, References

### Community 581 - "0532. view.reveal selects a range: optional endLine and endColumn"
Cohesion: 0.29
Nodes (6): 0532. view.reveal selects a range: optional endLine and endColumn, Alternatives considered, Consequences, Context, Decision, References

### Community 582 - "syntaxMathText.ts"
Cohesion: 0.29
Nodes (10): eventAt(), mathTextConstruct, resolveMathText(), tokenizeMathText(), between(), data(), sequenceClose(), sequenceOpen() (+2 more)

### Community 583 - "PreviewWebView"
Cohesion: 0.07
Nodes (21): CoreWebView2WebResourceResponse, CoreWebView2Environment, DateTime, HashSet, ILogger, ILoggerFactory, Task, TimeSpan (+13 more)

### Community 584 - "TabColorService"
Cohesion: 0.10
Nodes (15): Dictionary, IEnumerable, IReadOnlyDictionary, object, RepositoryColors, TabColorResolution, TabColorSource, bool (+7 more)

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "PrintSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, PrintSettingsTests

### Community 587 - ".StartAsync"
Cohesion: 0.26
Nodes (9): Live, CancellationToken, Fact, Func, IDisposable, Task, TimeSpan, ChangePipelineIntegrationTests (+1 more)

### Community 588 - "FileAssociations"
Cohesion: 0.23
Nodes (5): IReadOnlyList, string, FileAssociations, FileTypeRegistration, RegistryEntry

### Community 589 - "BridgeSessionFocusTests"
Cohesion: 0.32
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionFocusTests

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "FocusRegionsTests"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Task, Theory, FocusRegionsTests

### Community 592 - "DefaultAppTests"
Cohesion: 0.39
Nodes (4): AutomationElement, Fact, Window, DefaultAppTests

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
Nodes (5): Fact, InlineData, Theory, XNamespace, MenuAccessKeyTests

### Community 601 - "Folio.UiTests"
Cohesion: 0.03
Nodes (38): Folio.UiTests, CancellationToken, string, Window, ChangeMarksTests, TimeSpan, CopyRichTextTests, TimeSpan (+30 more)

### Community 602 - "AutomationCaptureTests"
Cohesion: 0.15
Nodes (11): BitmapSource, Int32Rect, IReadOnlyList, NativeRect, CaptureOverlay, WindowCapture, BitmapSource, Color (+3 more)

### Community 603 - "BridgeReceiveMemoryTests"
Cohesion: 0.15
Nodes (10): Frames, IAsyncLifetime, PayloadChars, Fact, ITestOutputHelper, MethodImpl, string, Task (+2 more)

### Community 604 - "FakeDispatcher"
Cohesion: 0.26
Nodes (6): Action, CountingDispatcher, Action, Lock, Queue, FakeDispatcher

### Community 605 - ".RunIntegrationHook"
Cohesion: 0.39
Nodes (4): Action, VelopackStartup, Task, VelopackApp

### Community 606 - ".TryNormalize"
Cohesion: 0.22
Nodes (7): char, HashSet, DisplayPaths, Fact, InlineData, Theory, DisplayPathsTests

### Community 607 - "LauncherProcessTests"
Cohesion: 0.20
Nodes (9): ProcessStartInfo, Fact, Name, Result, string, TimeSpan, LauncherProcessTests, Result (+1 more)

### Community 608 - "AppPagePolicy"
Cohesion: 0.19
Nodes (7): string, AppPagePolicy, WebMessageVerdict, Fact, InlineData, Theory, AppPagePolicyTests

### Community 609 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.08
Nodes (26): 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats, 5.10 General (+18 more)

### Community 610 - "FakeReporter"
Cohesion: 0.22
Nodes (5): IReporter, ShowDialog, Message, FakeReporter, SilentReporter

### Community 611 - "csvReload.spec.ts"
Cohesion: 0.13
Nodes (10): ANIMATED, FADE, open(), REDUCED, reload(), request(), ADR-0352, ADR-0353 (+2 more)

### Community 612 - ".Convert"
Cohesion: 0.38
Nodes (4): IMultiValueConverter, CultureInfo, Type, TabColorBrushConverter

### Community 613 - "Monaco"
Cohesion: 0.08
Nodes (25): ADR-0281, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage (+17 more)

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - "0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view"
Cohesion: 0.29
Nodes (7): 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view, Consequences, Context, Decision, Not verified, References, Tests

### Community 616 - "index.ts"
Cohesion: 0.19
Nodes (16): ParseResult, ADR-0030, FrontMatter, HeadingInfo, readFrontMatter(), addTaskMarkers(), checkboxOf(), planTaskToggle() (+8 more)

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.22
Nodes (8): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Amendment (2026-12-11, folio-00c), Amendment 2 (2026-12-11, folio-00c: the remaining stall was one layout pass, not the deliveries), Context, Decision, Measured, References

### Community 618 - "HtmlDocumentExportTests"
Cohesion: 0.27
Nodes (8): byte, DocumentTabViewModel, Fact, SaveFileRequest, string, Task, TestApp, HtmlDocumentExportTests

### Community 619 - "required"
Cohesion: 0.18
Nodes (11): chunkChars, defaultTimeoutMs, maxConcurrentTransfers, maxIdLength, maxMessageBytes, maxTransferChars, transferIdleTimeoutMs, ProtocolConstants (+3 more)

### Community 620 - "AutomationPopups"
Cohesion: 0.20
Nodes (7): Popup, DependencyObject, FrameworkElement, UIElement, Window, AutomationPopups, ToolTip

### Community 621 - "Task"
Cohesion: 0.15
Nodes (9): FakeAutomation, Fact, InlineData, string, Task, Theory, ValueTask, AutomationDisabledTests (+1 more)

### Community 622 - ".Post"
Cohesion: 0.07
Nodes (20): bool, double, Guid, ILogger, LibraryImport, string, UserPreferenceChangedEventArgs, WindowsTextScale (+12 more)

### Community 623 - "Program"
Cohesion: 0.33
Nodes (5): IReadOnlyList, string, Task, TimeSpan, Program

### Community 624 - "ChromeGuardTests"
Cohesion: 0.27
Nodes (7): Fact, int, Task, ChromeGuardTests, Action, Func, Task

### Community 625 - "UserControl"
Cohesion: 0.10
Nodes (15): CheckAgainCommand, DontAskAgainCommand, IsOffer, IsWaiting, MakeDefaultCommand, NoticeDetail, NoticeMessage, UserControl (+7 more)

### Community 626 - "ActivityPanelTests"
Cohesion: 0.14
Nodes (11): DependencyObject, Dictionary, Fact, FrameworkElement, InlineData, string, Task, Theory (+3 more)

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

### Community 633 - "0835. Activity feed and follow mode: what changed in the open folder, and following the file being written"
Cohesion: 0.11
Nodes (19): 0835. Activity feed and follow mode: what changed in the open folder, and following the file being written, Addendum 2026-12-17: the model (folio-d64.3.1, Accepted (revisit)), Addendum 2026-12-17: the panel, shortcut, scroll signal and first-change action (folio-d64.3.2, folio-d64.3.3, Accepted (revisit)), Alternatives considered, Announcements, API for the panel, Commands and the shortcut, Consequences (+11 more)

### Community 634 - "EditorHarness"
Cohesion: 0.18
Nodes (11): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+3 more)

### Community 635 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 636 - "EventLog"
Cohesion: 0.16
Nodes (10): IReadOnlyList, object, EventLog, Fact, Task, TimeSpan, SuspensionTests, Fact (+2 more)

### Community 638 - ".RunAsync"
Cohesion: 0.19
Nodes (13): Action, CancellationToken, Task, ExternalProcessExit, ExternalProcessRunner, ExternalProcessStart, IExternalProcessRunner, StreamReader (+5 more)

### Community 639 - "SessionJson"
Cohesion: 0.15
Nodes (8): JsonNode, JsonObject, JsonSerializerOptions, ReadOnlySpan, string, SessionJson, TimeSpan, FileChangeMonitorOptions

### Community 640 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 641 - "IClipboard"
Cohesion: 0.18
Nodes (9): Task, TimeSpan, ClipboardImage, ClipboardRichText, ClipboardUnavailableException, IClipboard, IOException, Task (+1 more)

### Community 642 - "6. Bridge v1 protocol"
Cohesion: 0.15
Nodes (13): 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613), 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622), 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734), 6.1 Transport, 6.2 Envelope, 6.3 Versioning and compatibility, 6.4 Origin checks (both ends), 6.5 Size limits and chunking (+5 more)

### Community 643 - "fragment.ts"
Cohesion: 0.36
Nodes (7): findFragmentHeading(), FragmentRevealDeps, FragmentTarget, matchFragment(), revealFragment(), ADR-0284, doc

### Community 644 - "DefaultAppBannerTests"
Cohesion: 0.20
Nodes (7): DependencyObject, Dictionary, Fact, FrameworkElement, string, DefaultAppBannerTests, OtherApp

### Community 645 - ".Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects"
Cohesion: 0.13
Nodes (11): PngServer, CoreWebView2Settings, CancellationTokenSource, Fact, int, IPAddress, string, Task (+3 more)

### Community 646 - ".Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again"
Cohesion: 0.33
Nodes (5): Rectangle, Fact, int, Window, SettingsWindowPlacementTests

### Community 647 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 648 - "ActivityPanel"
Cohesion: 0.14
Nodes (9): AutomationPeer, DependencyObject, DependencyPropertyChangedEventArgs, DispatcherTimer, KeyEventArgs, MouseButtonEventArgs, string, TimeSpan (+1 more)

### Community 649 - "UpdateDownloadViewModel"
Cohesion: 0.16
Nodes (6): bool, CancellationTokenSource, int, IRelayCommand, UpdateDownloadState, UpdateDownloadViewModel

### Community 650 - "0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view"
Cohesion: 0.25
Nodes (8): 0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view, Amendment 2026-12-16 (2): waiting for the layout, not only the viewer (folio-l3a), Amendment 2026-12-16: waiting for the PDF viewer, Consequences, Context, Decision, Not verified (revisit triggers), References

### Community 651 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 652 - "DisplayEndpoint"
Cohesion: 0.25
Nodes (6): CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, DisplayEndpoint

### Community 653 - "M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.08
Nodes (24): Built, Built, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id), Deferred (each item: what, why, Beads id) (+16 more)

### Community 654 - "0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme"
Cohesion: 0.11
Nodes (16): 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures, Consequences, Context, Decision, Not verified, 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme, Consequences, Context (+8 more)

### Community 655 - ".Compute"
Cohesion: 0.17
Nodes (10): Folio.Core.Tests, CancellationToken, ReadOnlySpan, Stream, Task, ContentHash, Fact, string (+2 more)

### Community 656 - "FindInFilesPanel"
Cohesion: 0.14
Nodes (6): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string, FindInFilesPanel

### Community 657 - "UserControl"
Cohesion: 0.15
Nodes (12): CancelCommand, IsDownloading, IsFinished, Percent, PercentText, ShowsProgress, Progress, UserControl (+4 more)

### Community 658 - "VisibleWhen"
Cohesion: 0.08
Nodes (28): CloseTab, DataContext.Window.IsActivityPanelOpen, DataContext.Window.ShowsWorkspaceTree, HistoryPanel, IsOpen, Window.ActiveTab, Window.ActivityFeed, Window.FindInFiles (+20 more)

### Community 659 - "UpdateFeed"
Cohesion: 0.18
Nodes (9): GeneratedRegex, Regex, string, Uri, UpdateFeed, Fact, InlineData, Theory (+1 more)

### Community 660 - "OwnedWindowCaptureTests"
Cohesion: 0.21
Nodes (7): double, Fact, Func, int, string, Task, OwnedWindowCaptureTests

### Community 661 - "Folio.slnx"
Cohesion: 0.14
Nodes (12): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2 (+4 more)

### Community 662 - "StalledTimerClock"
Cohesion: 0.20
Nodes (7): ITimer, long, TimerCallback, TimeSpan, ValueTask, NeverTimer, StalledTimerClock

### Community 663 - "UserCssLayer"
Cohesion: 0.14
Nodes (5): ADR-0271, ADR-0272, UserCssLayer, FakeSheet, ThrowingSheet

### Community 664 - "DisplayProtocol"
Cohesion: 0.31
Nodes (6): int, string, TimeSpan, DisplayProtocol, ErrorCodes, MessageTypes

### Community 665 - "0816. Framework images are paged in off the UI thread after startup"
Cohesion: 0.25
Nodes (7): 0816. Framework images are paged in off the UI thread after startup, Alternatives considered, Consequences, Context, Decision, Diagnostics, References

### Community 666 - "ResultsTree"
Cohesion: 0.33
Nodes (6): Files, Replace.IsActive, Replace.PreviewFiles, PreviewTree, ResultsTree, WorkspaceTreeView

### Community 667 - ".UntilAsync"
Cohesion: 0.19
Nodes (10): BlockingCollection, Action, Thread, TestUiThread, DocumentTabViewModel, Fact, FakeDialogs, Task (+2 more)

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

### Community 672 - "changeMarks.spec.ts"
Cohesion: 0.15
Nodes (11): BASE, emit(), lengthOf(), lineOf(), open(), replaceLine(), replaceParagraph(), request() (+3 more)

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
Cohesion: 0.06
Nodes (38): CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, SemaphoreSlim, Task, TimeSpan, WebViewDocumentPrinter (+30 more)

### Community 677 - "Contributing to Folio"
Cohesion: 0.25
Nodes (8): Before you write code, Conduct, Contributing to Folio, Licensing of contributions, Pull request checklist, Run the checks, The rules for a pull request, Ways to help

### Community 678 - "DocumentLoadThreadPoolTests"
Cohesion: 0.27
Nodes (7): CancellationToken, Fact, Func, int, Task, TimeSpan, DocumentLoadThreadPoolTests

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.29
Nodes (7): 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Alternatives considered, Consequences, Context, Decision, References, Tests

### Community 680 - "ConsoleAndDialogReporter"
Cohesion: 0.47
Nodes (3): bool, ConsoleAndDialogReporter, TextWriter

### Community 681 - "FakeWatcher"
Cohesion: 0.22
Nodes (6): Action, Dictionary, IDisposable, ValueTask, FakeWatcher, Unwatch

### Community 682 - "Folio user guide"
Cohesion: 0.11
Nodes (18): Accessibility, Activity and Follow, Change marks, Diff view, Export, print and copy, File Explorer preview pane, Find and Replace, Folders, Quick Open, Find in Files and outline (+10 more)

### Community 683 - "TabColorStore"
Cohesion: 0.10
Nodes (16): TabColorRule, Action, bool, Dictionary, Exception, IEnumerable, int, IReadOnlyList (+8 more)

### Community 684 - "0520. Workspace tree: what it lists, how it filters, and how it follows the active tab"
Cohesion: 0.33
Nodes (5): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References

### Community 685 - "FakeTime"
Cohesion: 0.17
Nodes (10): CancellationToken, TimeSpan, FakeTime, DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime (+2 more)

### Community 686 - "Folio 0.9.7 beta"
Cohesion: 0.29
Nodes (6): Changed, Fixed, Folio 0.9.7 beta, Good to know, Install, New

### Community 687 - "PreviewTheme"
Cohesion: 0.18
Nodes (7): B, G, R, string, PreviewTheme, InlineData, Theory

### Community 688 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+7 more)

### Community 689 - "Folio"
Cohesion: 0.12
Nodes (17): Build from source, Command line, Documentation, Download, Folio, How this was built, Keyboard shortcuts, Known limits (+9 more)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.08
Nodes (26): Built, Built, Built, Built, Copy rendered selection as rich text (folio-u6y.3), Decisions, Decisions, Decisions (ADR links, owner decisions) (+18 more)

### Community 692 - "IDialogService"
Cohesion: 0.19
Nodes (9): CancellationToken, IReadOnlyList, Task, CancellationToken, IReadOnlyList, Task, IReadOnlyList, Task (+1 more)

### Community 694 - "Folio.Core.Paths"
Cohesion: 0.08
Nodes (15): Folio.Core.Diagnostics, Folio.Core.Tests.TabColors, Folio.Core.Tests.Diagnostics, Folio.Core.Paths, Folio.Core.History, Folio.Core.Tests.Logging, Folio.Core.Logging, Folio.ViewModels.History (+7 more)

### Community 695 - "PathPolicy"
Cohesion: 0.24
Nodes (4): PathPolicy, StringComparer, InlineData, Theory

### Community 696 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 697 - ".ListIn"
Cohesion: 0.42
Nodes (3): Fact, IReadOnlyList, WorkspaceTreeListerTests

### Community 698 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 699 - "ProcessIntegrity"
Cohesion: 0.26
Nodes (5): int, LibraryImport, MarshalAs, uint, ProcessIntegrity

### Community 700 - "WindowsAssociationQuery"
Cohesion: 0.31
Nodes (4): int, LibraryImport, uint, WindowsAssociationQuery

### Community 701 - "0712. MCP tool schemas and error shapes"
Cohesion: 0.40
Nodes (4): 0712. MCP tool schemas and error shapes, Consequences, Context, Decision

### Community 702 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 703 - "Folio.Core.Integration"
Cohesion: 0.04
Nodes (29): Folio.ViewModels.Integration, Folio.App.Wpf.Updates, Folio.Core.Tests.Integration, Folio.ViewModels.Updates, Folio.Core.Updates, Folio.Core.Tests.Updates, Folio.Core.Integration, Folio.Core.Tests.Settings (+21 more)

### Community 704 - "urlPolicy.ts"
Cohesion: 0.11
Nodes (26): DATA_EXTENSIONS, dataError(), DataRequest, DataUrlDecision, decideDataUrl(), isFolioHost(), shown(), ADR-0234 (+18 more)

### Community 705 - ".ReadTextAsync"
Cohesion: 0.19
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 706 - "M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)"
Cohesion: 0.03
Nodes (58): Accessibility pass (folio-8gx.2), Automatic reload test (folio-efz), Clipboard busy (folio-9om), Clipboard writes without a freeze (folio-264), Code signing preparation (folio-uuf), Concurrent waiting launches test: pipe connects held the thread pool (folio-n1f), Crash handler (folio-8gx.3), Dark PDF page colour (folio-eat) (+50 more)

### Community 707 - "bridge/protocol.ts"
Cohesion: 0.03
Nodes (94): ADR-0024, ADR-0244, ADR-0407, ADR-0825, ApplyEditsReason, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload (+86 more)

### Community 708 - "Program"
Cohesion: 0.33
Nodes (4): Folio.Cli.TestEditor, LibraryImport, string, Program

### Community 709 - "HistorySettingsTests"
Cohesion: 0.28
Nodes (4): Fact, InlineData, Theory, HistorySettingsTests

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

### Community 714 - "TextBlock"
Cohesion: 0.20
Nodes (10): Row.Glyph, Row.Label, Glyph, Icon, Label, State, Title, Glyph (+2 more)

### Community 715 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 716 - "0734. Content zoom for every view of a tab, interface size for the shell, Windows text size"
Cohesion: 0.20
Nodes (9): 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size, 1. Content zoom: one zoom per tab, for every view of it, 2. Interface size, 3. Windows text size, 4. Settings window, Consequences, Context, Decision (+1 more)

### Community 717 - "0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors"
Cohesion: 0.22
Nodes (9): 0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors, Alternatives considered, Automatic repository colors (setting, per run, never saved), Consequences, Context, Decision, Dialog (the only editing UI), Model (Core, `Folio.Core.TabColors`) (+1 more)

### Community 718 - "UpdateDownloadBar"
Cohesion: 0.14
Nodes (7): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, BarPeer, UpdateDownloadBar

### Community 719 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 720 - "0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH"
Cohesion: 0.25
Nodes (7): 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH, Alternatives considered, Amendment (2026-12-11, folio-4x5.12, owner decision q15), Consequences, Context, Decision, References

### Community 721 - ".GetFileInformationByHandle"
Cohesion: 0.20
Nodes (10): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+2 more)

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

### Community 727 - "Parsers"
Cohesion: 0.36
Nodes (3): JsonElement, Parsers, TryParse

### Community 728 - "0822-release-notes-in-the-update-flow.md"
Cohesion: 0.05
Nodes (33): 0180. The Windows read-only attribute is file state, shown from the first paint, Consequences, Context, Decision, References, 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks, Alternatives considered, Consequences (+25 more)

### Community 729 - "0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper"
Cohesion: 0.29
Nodes (6): 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper, Alternatives considered, Consequences, Context, Decision, References

### Community 730 - "IDisposable"
Cohesion: 0.08
Nodes (18): IDisposable, Action, ValueTask, Nothing, NoWatcher, Channel, ChannelReader, FakeWatch (+10 more)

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
Nodes (31): Background primary never takes focus (folio-cat), Built, Built, Built, Built, Built, Built, Decisions (+23 more)

### Community 741 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 742 - "M9 Local history  (status: in progress; sections below are per task)"
Cohesion: 0.17
Nodes (12): Activity feed model and follow-mode guards (folio-d64.3.1), Activity panel, follow wiring, UI test and screenshots (folio-d64.3.2, folio-d64.3.3), Change marks in the page (folio-d64.2.1), Change marks in the shell (folio-d64.2.2), Document loads no longer hold the file across thread-pool waits (folio-jj3), Flaky: slicedRender longest task over 400 ms on CI (folio-kwn), History panel, restore and settings (folio-d64.1.4), History store hardening: blob repair and unknown index lines (folio-d64.1.6) (+4 more)

### Community 743 - "UserContentFiles"
Cohesion: 0.13
Nodes (9): IReadOnlyDictionary, Dictionary, IEnumerable, IEnumerator, KeyValuePair, long, string, AnyType (+1 more)

### Community 744 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 745 - "Security policy"
Cohesion: 0.33
Nodes (6): Known and out of scope, Reporting a vulnerability, Security policy, Supported versions, What counts, What to expect

### Community 746 - "render"
Cohesion: 0.40
Nodes (5): main(), Image, Path, Renders Folio's icons from the SVG sources in assets/brand to multi-size .ico…, render()

### Community 747 - "JitMethodMap"
Cohesion: 0.14
Nodes (9): EventListener, bool, EventKeywords, EventSource, EventWrittenEventArgs, int, ModuleInitializer, object (+1 more)

### Community 748 - "Folio.UiTests.csproj"
Cohesion: 0.33
Nodes (5): net10.0-windows, FlaUI.Core, FlaUI.UIA3, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 749 - "Code signing policy"
Cohesion: 0.33
Nodes (6): Code signing policy, How a release is signed, Privacy, Reporting a problem, Team roles, What is signed

### Community 750 - "DocumentFolderFilesTests"
Cohesion: 0.25
Nodes (6): byte, Fact, InlineData, string, Theory, DocumentFolderFilesTests

### Community 751 - "0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content"
Cohesion: 0.40
Nodes (4): 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content, Consequences, Context, Decision

### Community 752 - "HistoryStoreLock"
Cohesion: 0.29
Nodes (5): CancellationToken, FileStream, Task, TimeSpan, HistoryStoreLock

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

### Community 761 - "WelcomeWindowTests"
Cohesion: 0.32
Nodes (6): Fact, JsonNode, string, TimeSpan, Window, WelcomeWindowTests

### Community 762 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 763 - "NarrowSearchBox"
Cohesion: 0.67
Nodes (4): SearchText, NarrowSearchBox, SearchBox, TextBox

### Community 764 - "PanePeer"
Cohesion: 0.15
Nodes (7): AutomationControlType, PanePeer, AutomationControlType, PanePeer, AutomationControlType, PanePeer, UserControlAutomationPeer

### Community 765 - ".A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones"
Cohesion: 0.23
Nodes (7): AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan, WorkspaceTreeTests

### Community 766 - ".SeedAsync"
Cohesion: 0.36
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

### Community 767 - "0818. Free code signing through the SignPath Foundation"
Cohesion: 0.33
Nodes (5): 0818. Free code signing through the SignPath Foundation, Consequences, Context, Decision, Update 2026-12-12

### Community 769 - "0284. A relative link's `#fragment` reveals the heading, through `editor.action`"
Cohesion: 0.40
Nodes (4): 0284. A relative link's `#fragment` reveals the heading, through `editor.action`, Consequences, Context, Decision

### Community 770 - "Folio.PreviewHandler.Tests.csproj"
Cohesion: 0.18
Nodes (8): net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 771 - "ReleaseNotesViewer"
Cohesion: 0.28
Nodes (6): bool, Func, string, Task, Uri, ReleaseNotesViewer

### Community 772 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 773 - "syntaxMark.ts"
Cohesion: 0.19
Nodes (11): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+3 more)

### Community 774 - "0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user"
Cohesion: 0.11
Nodes (17): 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user, Alternatives considered, Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity, Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme, Consequences, Context, Decision, Decision (+9 more)

### Community 775 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 776 - ".MakeNonActivating"
Cohesion: 0.11
Nodes (14): Fixture, MouseButton, Fact, UIElement, DocumentTabControlTests, DllImport, int, IntPtr (+6 more)

### Community 777 - "diff.spec.ts"
Cohesion: 0.19
Nodes (7): BUFFER, DISK, modelText(), open(), openDiff(), request(), ADR-0350

### Community 780 - "Form"
Cohesion: 0.67
Nodes (3): IsEditable, Form, StackPanel

### Community 781 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 782 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 783 - "0390. Raw HTML with an author background and no colour gets a contrasting text colour"
Cohesion: 0.40
Nodes (4): 0390. Raw HTML with an author background and no colour gets a contrasting text colour, Consequences, Context, Decision

### Community 784 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 785 - "0831. The UI latency probe keeps a foreground sample in flight at all times"
Cohesion: 0.29
Nodes (6): 0831. The UI latency probe keeps a foreground sample in flight at all times, Consequences, Context, Decision, Measurements, References

### Community 786 - "0808. Settings window: pages, search, Changed filter and reset to default"
Cohesion: 0.40
Nodes (4): 0808. Settings window: pages, search, Changed filter and reset to default, Consequences, Context, Decision

### Community 787 - "Folio 0.9.3 beta"
Cohesion: 0.50
Nodes (3): Folio 0.9.3 beta, Install, New

### Community 788 - "Folio 0.9.4 beta"
Cohesion: 0.50
Nodes (3): Fixed, Folio 0.9.4 beta, Install

### Community 789 - ".TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched"
Cohesion: 0.29
Nodes (6): Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests, Trait

### Community 790 - "LatexBuildFolderPrunerTests"
Cohesion: 0.12
Nodes (14): CancellationToken, FileStream, Task, TimeProvider, TimeSpan, CacheFileLock, DateTimeOffset, Fact (+6 more)

### Community 791 - "0833. Local history: a version of a document each time it changes, kept in Folio's data folder"
Cohesion: 0.13
Nodes (15): 0833. Local history: a version of a document each time it changes, kept in Folio's data folder, Addendum (2026-12-16, folio-d64.1.1): store locking, record/collect ordering, and details of the store, Addendum (2026-12-16, folio-d64.1.2): capture points, the queue and its backpressure, maintenance cadence, Addendum (2026-12-16, folio-d64.1.4): the History panel, restore, settings, Addendum (2026-12-17, folio-d64.1.6): existing blobs are checked before they are trusted; unknown index lines are kept, Addendum: read-only version views in the page (folio-d64.1.3), Alternatives considered, Consequences (+7 more)

### Community 792 - "Header"
Cohesion: 0.67
Nodes (3): Header, NavPane, DockPanel

### Community 793 - "Reset"
Cohesion: 0.33
Nodes (6): Row.IsChanged, Row.ResetCommand, Row.ResetName, Row.ResetToolTip, Reset, Button

### Community 794 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 795 - "UserControl"
Cohesion: 0.18
Nodes (10): AutomationName, CanJump, DiagnosticsSummary, IsError, Location, Summary, UserControl, Detail (+2 more)

### Community 796 - "WorkspaceTreeView"
Cohesion: 0.20
Nodes (5): DependencyProperty, ICommand, KeyEventArgs, WorkspaceTreeView, TreeView

### Community 797 - "definitions"
Cohesion: 0.05
Nodes (42): crlf, dark, fade, highContrast, host, lf, light, raw (+34 more)

### Community 798 - "Root"
Cohesion: 0.67
Nodes (3): Root, TopBar, Grid

### Community 799 - "0331. Maps: static, inline data only, properties as plain text, checked input with limits"
Cohesion: 0.40
Nodes (4): 0331. Maps: static, inline data only, properties as plain text, checked input with limits, Consequences, Context, Decision

### Community 800 - "0817. Snap runs under a temporary drive letter"
Cohesion: 0.40
Nodes (4): 0817. Snap runs under a temporary drive letter, Consequences, Context, Decision

### Community 801 - "0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host"
Cohesion: 0.33
Nodes (5): 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host, Alternatives rejected, Consequences, Context, Decision

### Community 802 - "0807. Large preview patches run in time slices; a first render shows its top while the rest is built"
Cohesion: 0.33
Nodes (5): 0807. Large preview patches run in time slices; a first render shows its top while the rest is built, Addendum (folio-kwn, 2026-12-17): the frame that ends a long first render, Consequences, Context, Decision

### Community 803 - "Folio 0.9.5 beta"
Cohesion: 0.50
Nodes (3): Fixed, Folio 0.9.5 beta, Install

### Community 804 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 805 - "Make Folio the default (folio-4x5.14)"
Cohesion: 0.40
Nodes (5): Built, Make Folio the default (folio-4x5.14), Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests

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
Cohesion: 0.07
Nodes (30): [0.9.0] - 2026-12-12, [0.9.1] - 2026-12-13, [0.9.2] - 2026-12-13, [0.9.3] - 2026-12-13, [0.9.4] - 2026-12-13, [0.9.5] - 2026-12-13, [0.9.6] - 2026-12-14, [0.9.7] - 2026-12-16 (+22 more)

### Community 811 - "ItemPeer"
Cohesion: 0.20
Nodes (7): IInvokeProvider, ListBoxItemAutomationPeer, PatternInterface, ItemPeer, PatternInterface, DataItemPeer, TreeViewDataItemAutomationPeer

### Community 813 - "LatexProblemList"
Cohesion: 0.20
Nodes (7): ListBox, ListBoxAutomationPeer, AutomationPeer, Func, ItemAutomationPeer, LatexProblemList, ListPeer

### Community 814 - "FolioSettings"
Cohesion: 0.15
Nodes (21): NumericParse, double, int, long, AutosaveSettings, DisplaySettings, EditorSettings, FileAssociationSettings (+13 more)

### Community 815 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.09
Nodes (16): int, IReadOnlyList, string, JumpListMapper, IEnumerable, IReadOnlyCollection, IReadOnlyList, KeyValuePair (+8 more)

### Community 816 - "Self-contained HTML export (folio-u6y.2)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-u6y.2 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Self-contained HTML export (folio-u6y.2)

### Community 817 - "BridgeRecords.g.cs"
Cohesion: 0.05
Nodes (42): IReadOnlyList, BridgeTextEdits, IReadOnlyDictionary, IReadOnlyList, ClipboardRichSelectionPayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload (+34 more)

### Community 818 - "0711. Display commands on the instance pipe: an additive "display" capability on protocol v1"
Cohesion: 0.40
Nodes (4): 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1, Consequences, Context, Decision

### Community 819 - "DefaultAppsTests"
Cohesion: 0.21
Nodes (6): Dictionary, Fact, string, SupportedOSPlatform, DefaultAppsTests, FakeAssociationQuery

### Community 820 - ".RetryUntilStoppedAsync"
Cohesion: 0.43
Nodes (5): CancellationToken, Fact, Task, TimeSpan, PipeConnectThreadPoolTests

### Community 821 - "UserControl"
Cohesion: 0.22
Nodes (7): DependencyObject, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, UIElement, LatexBuildBar, UserControl

### Community 822 - "M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M2 results, Known issues, M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)

### Community 823 - "ChangeMarksChromeTests"
Cohesion: 0.29
Nodes (5): Fact, XElement, XNamespace, ChangeMarksChromeTests, XDocument

### Community 824 - "ApplyReplaceButton"
Cohesion: 0.67
Nodes (3): Replace.CanApply, Replace.TotalsText, ApplyReplaceButton

### Community 825 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 826 - "M1 Shell  (status: gate passed, tag m1, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M1 results, Known issues, M1 Shell  (status: gate passed, tag m1, 2026-12-10)

### Community 827 - "Velopack packaging (folio-4x5.1)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred (each item: what, why, Beads id), Known issues, Results (worktree agent run; the orchestrator has not re-run them), Velopack packaging (folio-4x5.1)

### Community 828 - "SummaryList"
Cohesion: 0.67
Nodes (3): Replace.Summary, SummaryList, ListBox

### Community 829 - "HistoryPanelTests"
Cohesion: 0.18
Nodes (8): DependencyObject, Dictionary, Fact, FrameworkElement, InlineData, string, Theory, HistoryPanelTests

### Community 830 - "Folio.Core.Documents"
Cohesion: 0.04
Nodes (28): Folio.Core.Tests.Changes, Folio.Core.Tests.IO, Folio.Core.Tests.Session, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Search, Folio.Core.Tests.Latex, Folio.Core.Latex (+20 more)

### Community 831 - "LargeDocumentTests"
Cohesion: 0.18
Nodes (7): double, Fact, InlineData, int, Task, Theory, LargeDocumentTests

### Community 833 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 834 - "FakeFeedHost"
Cohesion: 0.23
Nodes (6): Dictionary, DocumentTabViewModel, HashSet, int, TaskCompletionSource, FakeFeedHost

### Community 835 - "0826. Update download progress: a bar under the menu, with Cancel"
Cohesion: 0.29
Nodes (6): 0826. Update download progress: a bar under the menu, with Cancel, Alternatives considered, Consequences, Context, Decision, References

### Community 836 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 837 - "ChoiceGroupPanel"
Cohesion: 0.18
Nodes (7): AutomationPeer, ChoiceGroupPanel, SettingText, SettingTextAutomationPeer, TextBlock, TextBlockAutomationPeer, WrapPanel

### Community 838 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 839 - "IpcException"
Cohesion: 0.25
Nodes (10): AutomationConnectionRefusedException, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException (+2 more)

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

### Community 844 - "IAutomationSurface"
Cohesion: 0.11
Nodes (16): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+8 more)

### Community 845 - "FormatInfo"
Cohesion: 0.22
Nodes (5): FrozenDictionary, IReadOnlyList, FormatInfo, FormatKind, OpenViewMode

### Community 846 - "EditorFocusTests"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 847 - "0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace"
Cohesion: 0.33
Nodes (5): 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace, Consequences, Context, Decision, References

### Community 848 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 849 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 850 - "0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows"
Cohesion: 0.40
Nodes (4): 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows, Consequences, Context, Decision

### Community 851 - "0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source"
Cohesion: 0.33
Nodes (5): 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source, Alternatives rejected, Consequences, Context, Decision

### Community 853 - "ActivityFeedUiTests"
Cohesion: 0.22
Nodes (6): AutomationElement, CancellationToken, Func, TimeSpan, Window, ActivityFeedUiTests

### Community 854 - "Progress"
Cohesion: 0.10
Nodes (20): Blockers, Built, Built, Built, Decisions, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (+12 more)

### Community 855 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 858 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 859 - "FakeTimeProvider"
Cohesion: 0.25
Nodes (6): DateTimeOffset, ITimer, TimerCallback, TimeSpan, FakeTimeProvider, FakeTimer

### Community 861 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.20
Nodes (10): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Amendment 2026-12-12 (folio-64r), Amendment 2026-12-16 (folio-s67), Amendment 2026-12-17 (folio-jj3), Consequences, Context, Decision (+2 more)

### Community 862 - "Zoom and interface size (folio-4x5.16)"
Cohesion: 0.40
Nodes (5): Built, Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests, Zoom and interface size (folio-4x5.16)

### Community 863 - "Explorer preview pane (folio-4x5.4)"
Cohesion: 0.29
Nodes (7): Built, Explorer preview pane (folio-4x5.4), Low integrity fix (folio-4x5.18, ADR 0736 amendment 1), Not verified, Preview follows Windows' light/dark mode (folio-4x5.19, ADR 0736 amendment 2), Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 864 - "File associations (folio-4x5.2)"
Cohesion: 0.40
Nodes (5): Built, Decisions, Deferred, File associations (folio-4x5.2), Known issues

### Community 865 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 866 - "0252. Table view: parse in a worker, cap rows, reuse the preview's render state"
Cohesion: 0.40
Nodes (4): 0252. Table view: parse in a worker, cap rows, reuse the preview's render state, Alternatives considered, Consequences, Decision

### Community 867 - "0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio"
Cohesion: 0.40
Nodes (4): 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio, Consequences, Context, Decision

### Community 868 - "winget manifest for Folio"
Cohesion: 0.50
Nodes (3): Submit it (owner, manual), Update it for a new release, winget manifest for Folio

### Community 869 - "Folio 0.9.1 beta"
Cohesion: 0.40
Nodes (4): Also, Folio 0.9.1 beta, Install, Security

### Community 870 - "0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP"
Cohesion: 0.33
Nodes (5): 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP, Consequences, Context, Decision, Owner decision (2026-12-10)

### Community 871 - "ChangeMarksSettingsTests"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, ChangeMarksSettingsTests

### Community 872 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

### Community 873 - ".Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts"
Cohesion: 0.31
Nodes (5): AutomationElement, Fact, string, Window, HtmlPreviewUiTests

### Community 874 - "0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`"
Cohesion: 0.40
Nodes (4): 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`, Consequences, Context, Decision

### Community 875 - "0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)"
Cohesion: 0.40
Nodes (4): 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813), Consequences, Context, Decision

### Community 876 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 877 - "Folio 0.9.6 beta"
Cohesion: 0.40
Nodes (4): Fixed in 0.9.5, working from this update on, Folio 0.9.6 beta, Install, New

### Community 879 - "List"
Cohesion: 0.13
Nodes (13): Diagnostics, Body, Head, List, TcpClient, CancellationTokenSource, Func, Task (+5 more)

### Community 880 - "0346. Deleted files: a 3 s grace window, renamed away is deleted"
Cohesion: 0.40
Nodes (4): 0346. Deleted files: a 3 s grace window, renamed away is deleted, Consequences, Context, Decision

### Community 881 - "0347. A reload never discards input: applied in the page first, taken into Core from the echo"
Cohesion: 0.40
Nodes (4): 0347. A reload never discards input: applied in the page first, taken into Core from the echo, Consequences, Context, Decision

### Community 882 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 883 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 885 - "0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel"
Cohesion: 0.33
Nodes (5): 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel, Consequences, Context, Decision, References

### Community 887 - "0601. HTML export images: page tokens, embedded by the host under the preview's own rules"
Cohesion: 0.33
Nodes (5): 0601. HTML export images: page tokens, embedded by the host under the preview's own rules, Consequences, Context, Decision, Not verified

### Community 889 - "0819. Folio on winget"
Cohesion: 0.33
Nodes (5): 0819. Folio on winget, Consequences, Context, Decision, Findings (2026-12-12)

### Community 891 - "0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request"
Cohesion: 0.40
Nodes (5): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified

### Community 893 - "Host"
Cohesion: 0.25
Nodes (4): Func, IDisposable, IReadOnlyList, Host

### Community 894 - "0801. Performance budgets for v1 and how they are measured"
Cohesion: 0.40
Nodes (4): 0801. Performance budgets for v1 and how they are measured, Consequences, Context, Decision

### Community 895 - "Folio 0.9.2 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.2 beta, Install, New

### Community 896 - "Breadcrumb"
Cohesion: 0.25
Nodes (8): DataContext.IsFiltering, Row.Breadcrumb, Row.HasTag, Row.UnavailableReason, Breadcrumb, Tag, Unavailable, VisibleWhen

### Community 897 - "Folio 0.9.8 beta"
Cohesion: 0.40
Nodes (4): Fixed, Folio 0.9.8 beta, Good to know, Install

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

### Community 902 - "StatusZoomButton"
Cohesion: 0.25
Nodes (8): EncodingDisplay, IsZoomed, LineEndingDisplay, ZoomDisplay, StatusEncodingButton, StatusLineEndingButton, StatusZoomButton, Button

### Community 903 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 904 - "EditorHostOptions"
Cohesion: 0.32
Nodes (6): Func, int, string, TimeSpan, EditorHostOptions, ViewLabel

### Community 905 - "WelcomeWindow"
Cohesion: 0.29
Nodes (5): EventArgs, RoutedEventArgs, WelcomeWindow, TaskCompletionSource, WelcomeWindowPresenter

### Community 906 - "Node"
Cohesion: 0.40
Nodes (4): INotifyPropertyChanged, bool, IReadOnlyList, Node

### Community 907 - "0713. Render report: a `render.report` bridge request read from the preview DOM"
Cohesion: 0.40
Nodes (4): 0713. Render report: a `render.report` bridge request read from the preview DOM, Consequences, Context, Decision

### Community 908 - "ChangeMarkCommandTests"
Cohesion: 0.36
Nodes (3): Fact, Task, ChangeMarkCommandTests

### Community 909 - ".Diagnose"
Cohesion: 0.29
Nodes (5): CheckBox, AutomationElement, string, Window, TaskListTests

### Community 910 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 911 - ".Describe"
Cohesion: 0.33
Nodes (5): Detail, Control, Text, DocumentTabViewModel, ContentPresenter

### Community 912 - "0026. Persistence: settings roaming, state and caches local, one override for tests"
Cohesion: 0.29
Nodes (6): 0026. Persistence: settings roaming, state and caches local, one override for tests, Alternatives considered, Consequences, Context, Decision, References

### Community 913 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 914 - "Peer"
Cohesion: 0.40
Nodes (4): ItemAutomationPeer, Peer, TreeViewAutomationPeer, TreeViewItemAutomationPeer

### Community 915 - "0133. One build id, stamped into Folio.exe and the editor bundle"
Cohesion: 0.50
Nodes (3): 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision

### Community 917 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 919 - "WpfUiDispatcher"
Cohesion: 0.33
Nodes (3): Action, Task, WpfUiDispatcher

### Community 921 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 922 - ".render"
Cohesion: 0.38
Nodes (6): codeElement(), fontClasses(), lineElement(), plainCode(), splitLines(), tokenElement()

### Community 923 - "5. WebView2 process model"
Cohesion: 0.33
Nodes (6): 5.1 Two environments, two user data folders, 5.2 Virtual host names, 5.3 Locking down app pages (implemented in `folio-7aq.2`, ADR 0090; tests `LockdownTests`, `AppPagePolicyTests`, `RecoveryTests`), 5.4 Pooled vs per-tab WebView2: recommendation per-tab, lazily created, 5.5 User-content environment details (M4, `folio-7kw.6`), 5. WebView2 process model

### Community 924 - "0810. A launch that cannot reach or become the primary says why when nobody can see stderr"
Cohesion: 0.40
Nodes (4): 0810. A launch that cannot reach or become the primary says why when nobody can see stderr, Consequences, Context, Decision

### Community 925 - ".MoveRegionFocusAsync"
Cohesion: 0.29
Nodes (5): Task, CancellationToken, PageRegionsAnswer, Task, RegionFocusRequest

### Community 926 - "0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts"
Cohesion: 0.33
Nodes (6): 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts, Alternatives considered, Consequences, Context, Decision, References

### Community 928 - "0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download"
Cohesion: 0.33
Nodes (6): 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download, Alternatives considered, Consequences, Context, Decision, References

### Community 929 - "0720. Per-user file associations and "Open with Folio": registered, never made the default"
Cohesion: 0.33
Nodes (6): 0720. Per-user file associations and "Open with Folio": registered, never made the default, Alternatives considered, Consequences, Context, Decision, References

### Community 930 - "0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page"
Cohesion: 0.33
Nodes (6): 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page, Alternatives considered, Consequences, Context, Decision, References

### Community 940 - "0832. SharedFile.ReadUpToAsync opens, reads and closes on one thread; atomic writes wait out a momentary hold"
Cohesion: 0.33
Nodes (6): 0832. SharedFile.ReadUpToAsync opens, reads and closes on one thread; atomic writes wait out a momentary hold, Amendment 2026-12-17 (folio-jj3): document loads, on a dedicated thread, Consequences, Context, Decision, Revisit

### Community 941 - ".Index"
Cohesion: 0.40
Nodes (4): DependencyObject, Dictionary, Fact, WelcomeWindowLoadTests

### Community 942 - "0200. LaTeX is out of the initial release"
Cohesion: 0.40
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 943 - "0201. LaTeX is back in scope"
Cohesion: 0.40
Nodes (5): 0201. LaTeX is back in scope, Consequences, Context, Decision, References

### Community 944 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 945 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 946 - "0332. The map scope allowlist"
Cohesion: 0.40
Nodes (4): 0332. The map scope allowlist, Consequences, Context, Decision

### Community 947 - "0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows"
Cohesion: 0.40
Nodes (4): 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows, Consequences, Context, Decision

### Community 948 - "0540. Quick Open scoring: subsequence match, best alignment, filename over folder"
Cohesion: 0.40
Nodes (5): 0540. Quick Open scoring: subsequence match, best alignment, filename over folder, Consequences, Context, Decision, References

### Community 949 - "0611. Print the export document in a hidden, locked-down WebView2"
Cohesion: 0.40
Nodes (5): 0611. Print the export document in a hidden, locked-down WebView2, Consequences, Context, Decision, Not verified

### Community 950 - "0805. The HTML view's live reload pauses above the preview limit"
Cohesion: 0.40
Nodes (4): 0805. The HTML view's live reload pauses above the preview limit, Consequences, Context, Decision

### Community 951 - "0829. Old LaTeX build folders are pruned at startup"
Cohesion: 0.40
Nodes (5): 0829. Old LaTeX build folders are pruned at startup, Alternatives considered, Consequences, Context, Decision

### Community 952 - "Export to PDF and Print (folio-u6y.1)"
Cohesion: 0.40
Nodes (5): Built, Deferred (Beads follow-ups, discovered from folio-u6y.1), Export to PDF and Print (folio-u6y.1), Known issues, Results (2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 953 - "Description"
Cohesion: 0.67
Nodes (3): Row.Description, Description, SettingText

### Community 954 - "Print and PDF of HTML documents (folio-hgo)"
Cohesion: 0.40
Nodes (5): Built, Decisions, Deferred, Known issues, Print and PDF of HTML documents (folio-hgo)

### Community 955 - "Folio 0.9.9 beta"
Cohesion: 0.40
Nodes (4): Fixed, Folio 0.9.9 beta, Install, New

### Community 956 - "tasks.node.test.ts"
Cohesion: 0.50
Nodes (4): Box, boxes(), markers(), ADR-0280

### Community 958 - "0132. Every save first flushes the page and checks the LF hash"
Cohesion: 0.50
Nodes (3): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision

### Community 959 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.50
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 960 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 961 - "0282. When a task checkbox is clickable, and how it behaves"
Cohesion: 0.50
Nodes (3): 0282. When a task checkbox is clickable, and how it behaves, Consequence, Decision

### Community 962 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 963 - "0525. Opening a folder: the window's workspace, or a new window"
Cohesion: 0.50
Nodes (4): 0525. Opening a folder: the window's workspace, or a new window, Context, Decision, References

### Community 964 - "0612. Print and PDF scope: Markdown only for 1.0 work so far"
Cohesion: 0.50
Nodes (4): 0612. Print and PDF scope: Markdown only for 1.0 work so far, Consequences, Context, Decision

### Community 965 - "0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates"
Cohesion: 0.50
Nodes (4): 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates, Consequences, Context, Decision

### Community 966 - "0827. Window tests and screenshots stop clearly when the displays sleep"
Cohesion: 0.50
Nodes (4): 0827. Window tests and screenshots stop clearly when the displays sleep, Context, Decision, Verification and limits

### Community 967 - "0828. The .tex file-association toggle returns"
Cohesion: 0.50
Nodes (4): 0828. The .tex file-association toggle returns, Consequences, Context, Decision

### Community 968 - "Intermittent ViewModels tests (folio-hks)"
Cohesion: 0.50
Nodes (4): Built, Intermittent ViewModels tests (folio-hks), Known issues, Results (worktree agent run; the orchestrator has not re-run them)

### Community 969 - "First-run Welcome and opt-in PATH (folio-4x5.12)"
Cohesion: 0.50
Nodes (4): Built, First-run Welcome and opt-in PATH (folio-4x5.12), Not verified yet, Results (worktree agent run; the orchestrator has not re-run them)

### Community 970 - ".PdfFillColours"
Cohesion: 0.50
Nodes (3): B, G, R

### Community 971 - "DefaultAppNotice"
Cohesion: 0.67
Nodes (3): App.DefaultApp, DefaultAppNotice, DefaultAppBanner

## Knowledge Gaps
- **4061 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+4056 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **51 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `List` connect `List` to `RecoveryNoticeViewModel`, `PreviewContentPolicy`, `LatexPrintExportTests`, `Native`, `FakeUpdateService`, `SettingsChangedEventArgs`, `WorkspaceFileIndexTests`, `TextDocument`, `CommandPaletteViewModel`, `EditorKeyboard`, `HistoryStore`, `PrintExportTests`, `HtmlFindViewModel`, `HistoryRecorderTests`, `PrintDocumentView`, `.RunAsync`, `RecordingTransport`, `TabEditor`, `PdfPreviewView`, `.TryDelete`, `FindInFilesRun`, `BridgeEndpointTests`, `BridgeSession`, `SessionStore`, `BridgeReceiveMemoryTests`, `FolioActivationWatcher`, `ReleaseNotesFlowTests`, `FakeReporter`, `SettingsViewModel`, `RecentStore`, `HtmlDocumentExportTests`, `FakeDialogs`, `DocumentTabViewModel`, `.Post`, `ChromeGuardTests`, `HtmlPreviewSessionTests`, `AppViewModel`, `FileChangeMonitor`, `EventLog`, `.RunAsync`, `SessionJson`, `UiThreadMonitor`, `HistoryStoreTests`, `DocumentChangeStateMachine`, `JumpListService`, `Pipeline`, `SettingsStore`, `OwnedWindowCaptureTests`, `ChangeMonitorEngine`, `.OpenAndTabsAsync`, `UiStallSampler`, `.ConnectAsync`, `ForegroundWatcher`, `HistoryViewKind`, `EngineHarness`, `.RunAsync`, `UserStyleStoreTests`, `AutomationHost`, `CaptureNativeMethods`, `FakeTime`, `.ListIn`, `BridgeSessionContentTests`, `HtmlDocumentExport`, `.ComputeEdits`, `HtmlDocumentExportTests`, `SettingsCatalog`, `RecordingLoggerFactory`, `FrameworkImageWarmup`, `.Harness`, `FolioApp`, `IDisposable`, `WindowsRegistryAccess`, `FakeWindowManager`, `.FetchAsync`, `WindowViewModel`, `JitMethodMap`, `FindInFilesEngineTests`, `WorkspaceViewModelTests`, `SelfSaveSuppressor`, `LatexPreviewSessionTests`, `WelcomeViewModel`, `UserControl`, `.StartAsync`, `BackgroundPrimaryLaunchTests`, `LatexCompileResult`, `FindInFilesViewModel`, `ActivityFeedViewModelTests`, `FakeFeedHost`, `QuickOpenViewModelTests`, `QuietStart`, `.HasVisibleChild`, `TectonicLogParser`, `FakeTimeProvider`, `ObservableObject`, `WorkspaceFileIndex`, `BridgeSessionDiffTests`, `ReplaceInFilesViewModel`, `GlobPattern`, `HistoryRecorder`, `TextSearcher`, `QuickOpenViewModel`, `FuzzyMatcherTests`, `FileChangeMonitorTests`, `IWorkspaceShell`, `HtmlPreviewView`, `FolderWatchTests`, `BridgeSessionHistoryViewTests`, `UiaDriver`, `HtmlPreviewTests`, `BridgeTestPage`, `GcPauseRecorder`, `ExportResources`, `.PdfFillColours`, `RecordingLauncher`, `ReplaceUndoRun`, `DocumentChangeStateMachineTests`, `.RewriteAsync`, `IDefaultAppsLauncher`, `AutosaveStatusTests`, `InterfaceScaling`, `Task`, `.Open`?**
  _High betweenness centrality (0.091) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `HtmlPreviewSession`, `.NewDocument`, `.MoveRegionFocusAsync`, `TextDocument`, `HistoryViewKind`, `CopyRichTextTests`, `HtmlExportTests`, `PrintExportTests`, `HtmlPreviewTests`, `HtmlFindViewModel`, `IDialogService`, `HistoryRecorderTests`, `ContentZoomTests`, `Folio.Core.Paths`, `PdfViewTests`, `Folio.ViewModels.Shell`, `HistoryPanelViewModel`, `BridgeSessionContentTests`, `FolioCommand`, `DialogService`, `Folio.Core.Documents`, `DisplayHost`, `PrimaryShell`, `MainWindow`, `TabEditor`, `TabColorService`, `FormatInfo`, `TabColorTests`, `.ApplyEdits`, `EditorWebView`, `DocumentEncoding`, `BridgeSession`, `.OpenDocumentAsync`, `SessionStore`, `TabColor`, `LatexPreviewSession`, `ObservableObject`, `Folio.Core.Settings`, `EncodingAndLineEndingTests`, `BridgeSessionHostEditRaceTests`, `BannerScene`, `WindowViewModel`, `TabEditorTests`, `RenderReport`, `DocumentTabControl`, `.Post`, `.SaveAsync`, `ExternalChangeViewModel`, `AppViewModel`, `HistoryRecorder`, `Host`?**
  _High betweenness centrality (0.038) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `BridgeSessionZoomTests`, `IAsyncDisposable`, `PreviewContentPolicy`, `BridgeEnums.g.cs`, `.UntilAsync`, `TextDocument`, `HistoryViewKind`, `BridgeSessionHistoryViewTests`, `CopyRichTextTests`, `HtmlExportTests`, `BridgeRecords.g.cs`, `IDialogService`, `ContentZoomTests`, `BridgeSessionContentTests`, `.RunAsync`, `BridgeSessionReloadTests`, `PasteImageTests`, `BridgeEndpoint`, `TabEditor`, `EditorHostContext`, `BridgeSessionReopenRaceTests`, `BridgeSessionFocusTests`, `IDisposable`, `Folio.Core.Settings`, `BridgeSessionHostEditRaceTests`, `BridgeSessionDiffTests`, `RenderReport`, `.ApplyEdits`, `.Post`, `List`, `FocusRegion`, `AppViewModel`?**
  _High betweenness centrality (0.036) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _4061 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.07407407407407407 - nodes in this community are weakly interconnected._
- **Should `Folio for AI agents: `folio mcp`` be split into smaller, more focused modules?**
  _Cohesion score 0.125 - nodes in this community are weakly interconnected._
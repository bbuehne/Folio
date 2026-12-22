# Graph Report - Folio  (2026-12-21)

## Corpus Check
- 1920 files · ~1,868,037 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 30354 nodes · 73907 edges · 1167 communities (1117 shown, 50 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 6702 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `664b7b9a`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- 0841-extensions-are-out-of-process-connectors.md
- SnapIntegrationTests
- compilerOptions
- Folio.slnx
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
- 0004. Pin the .NET SDK with global.json (10.0.405 since 2026-12-20, latestPatch, no prerelease)
- 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)
- 0006. Keep the fixture corpus byte-exact in git and in editors
- 0010. Velopack packId must not be "Folio"; uninstall clears only the cache
- SyncTexReaderTests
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
- HistoryRecorder
- 0027. Single-instance identity includes user, data dir and elevation
- 0028. Folio.Snap drives the app over the instance pipe behind --automation
- 0029. Layering is enforced by target frameworks and a reflection test
- 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range
- PdfPrintRulesTests
- HistoryPanelViewModel
- .RunAsync
- .Run
- CurrentUserPipe
- monacoAdapter.ts
- .StartAsync
- .Fails
- DisplayHost
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- TabEditor
- client.ts
- PdfPreviewView
- SessionCoordinator
- ProjectIdentityTests
- FindInFilesRun
- bridge/protocol.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- .AddFile
- .ApplyEdits
- .Args
- EditorWebView
- DocumentEncoding
- BridgeSession
- pdfview/protocol.ts
- index.ts
- .Create
- .OpenDocumentAsync
- SessionStore
- SnapStepTests
- preview.ts
- .RestoreAsync
- LatexPreviewSession
- FolioActivationWatcher
- ReleaseNotesFlowTests
- properties
- SnapDrive
- .Encode
- asyncBlocks.ts
- SettingsViewModel
- Window
- AppPaths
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
- FocusRegionsTests
- BridgeMessages
- ExternalChangeViewModel
- AppViewModel
- CommandPaletteWindow
- WatchLane
- docId
- WebViewBridgeTransport
- exporter.test.ts
- .Add
- JumpListTests
- .Resolve
- InboxProtocolTests
- PlacementRect
- CommandRegistry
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
- .HandleAsync
- waitRendered
- JumpListService
- Pipeline
- mapDraw.ts
- AutosaveService
- decisions/README.md
- List
- .OpenAndTabsAsync
- ChangeMonitorEngine
- .WriteSettings
- transport.ts
- .FetchTextAsync
- properties
- .RunAsync
- FolioLoggingTests
- FindInFilesViewModel
- UiStallSampler
- SettingsNavigationTests
- highlight.ts
- ForegroundWatcher
- InboxHistoryStore
- SessionRestoreTests
- EngineHarness
- .ConnectAsync
- UserStyleStoreTests
- .RunMs
- AutomationHost
- .ForegroundIsOurs
- LivePreview
- Folio.ViewModels.Shell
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
- HistoryView
- HistoryCaptureTests
- BridgeSessionContentTests
- HtmlDocumentExport
- EditorHelpersTests
- PasteImageTests
- IDisposable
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
- RichClipboardTests
- ReplaceInFilesViewModelTests
- HtmlLivePrintTests
- NativeStack
- .OpenDirtyReadOnlyAsync
- .Extract
- ShellIntegrationFollower
- .LoadAsync
- WindowCapture
- FolioMcpToolsTests
- ThemeInfo
- enum
- .StartAsync
- TabColor
- AccessibilityAuditTests
- BootstrapperTests
- HistoryPanelViewModelTests
- ExternalChangeServiceTests
- version
- WindowsRegistryAccess
- BridgeSessionHostEditRaceTests
- required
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
- Task
- gen-bridge.ts
- mermaidConfig.ts
- .WaitForTabs
- TextRange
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
- WorkspaceTreeView
- .Seed
- WorkspaceViewModelTests
- Folio.Core.Workspace
- FolioMcpTools
- .TryNormalize
- SetupArgumentsTests
- OutlinePanel
- SelfSaveSuppressor
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- LatexPreviewSessionTests
- InboxViewModelTests
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- .EnsureInstalledAsync
- reload.spec.ts
- MarkdownLinkScanner
- ConfirmScreenTests
- properties
- FakePage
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
- FileChangeMonitor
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
- 0854. Text typed into the page reaches Core, also when opening, closing or saving goes wrong
- 0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker
- 0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host"
- RootBuild
- 0124. Editor page: render-complete signal, themes, settings and read-only
- 0140. Tab drag: reorder, tear off, move between windows
- 0141. A moved tab's old editor hands over its last edits before it is disposed
- 0165. Command palette in the WPF shell
- Folio.Core.Documents
- .PathsIn
- WorkspaceFileOperationsTests
- .Resolve
- NativeMethods
- BridgeSessionReloadTests
- editCommands.ts
- 0142. Host edits to a suspended editor page: verified with Monaco
- ActivityFeedViewModelTests
- 0525. Opening a folder: the window's workspace, or a new window
- PreviewHandlerObject
- UserControl
- .Classify
- ContentPolicy
- .OpenFolderAsync
- ResourceDictionary
- Folio.Snap
- IAsyncDisposable
- .EnumerateCore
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
- TabColorDialog
- DefaultViewModeTests
- Folio.Core.Bridge.Protocol
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- PreviewHandlerUnitTests
- 0834. Lasting change marks: keep, navigate and count what an outside write changed
- .WhenIdleAsync
- BridgeSessionDiffTests
- ReplaceInFilesViewModel
- .FindChild
- PlaceCalls
- keyboard.ts
- GlobPattern
- WebViewHostWindow
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- .CreateKeyBindings
- package.json
- properties
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- .Build
- OtherSpellingTests
- HistoryCapture
- UserControl
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- SessionStoreKillPointTests
- 0217. Bidirectional scroll sync and preview scroll preservation
- LatexEngineViewModel
- EditorKeyRouterTests
- UserContentTests
- QuickOpenViewModel
- parse
- HistoryStoreRepairTests
- .Normalize
- FuzzyMatcherTests
- FileChangeMonitorTests
- ChromeCheckTests
- DisplaySettingsTests
- .From
- 0022. Vega relative data files are read through the bridge, not CORS
- Decision
- .ResolveAllowedAsync
- UiLatencyProbe
- .Dispose
- Folio.Core.Preview
- .P
- WatchModeTests
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- NativeTests
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- UserControl
- HtmlPreviewView
- InboxItemViewModel
- csv/table.ts
- FrameworkElementAutomationPeer
- ModeIconButtonTests
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- patch.ts
- PaneWindow
- FolderWatchTests
- BridgeSessionHistoryViewTests
- WpfClipboard
- FolioCommand
- StaLoop
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- changeMarks.ts
- ClipboardDibToPngTests
- .WithServerAsync
- CopyRichTextTests
- DisplayCheckTests
- HtmlExportTests
- ClipboardImageBlockTests
- WhatChanged
- UiaDriver
- AutomationPolicyTests
- HtmlPreviewTests
- BridgeTestPage
- .ReadIsolatedAsync
- LatexSources
- DefaultAppViewModelTests
- PdfViewTests
- Performance
- ActivationChokePointTests
- .Create
- csv/README.md
- capture/main.ts
- CrashDiagnosticsTests
- SessionBridgeCodecTests
- ShellActivation
- .StartAsync
- ExportResources
- SessionBridgeCodec
- Win32ClipboardWriter
- Win32ClipboardReader
- .Write
- EditorHostContext
- Folio.Core.Ipc
- FollowModeViewModel
- NumberField
- IShellItem
- IFileOperation
- .CopyFixtures
- Task
- ReplaceUndoRun
- TemplatePartNames
- TabColorTests
- RenderProbe
- .Changed
- .RewriteAsync
- .BuildAsync
- RequestBlocker
- IDefaultAppsLauncher
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- CommandLineParserTests
- mermaidElk.ts
- mermaidKatex.ts
- UserControl
- ExportCss
- vite.config.ts
- FakeTimeProvider
- SessionMessage
- micromark-util-resolve-all
- UserContentScriptsTests
- InterfaceScaling
- unified
- IRegistryAccess
- topojson-client
- PrimaryShell
- TabDragTests
- InstallLayoutTests
- 2. Proposed design
- LogTemplatePrivacyTests
- PreserveSig
- richCopy.test.ts
- SettingsWindow
- topojson-client.d.ts
- ClipboardHolder
- .Dispose
- UpdateOffer
- .GetUtcNow
- FakeDisplay
- WebViewDocumentPrinter
- Window
- LatexBuildServiceTests
- FakeConfirmation
- HelpMenuTests
- ObservableObject
- BridgeSessionZoomTests
- e2e/preview.spec.ts
- ScrollSync
- BrowserFreezer
- ShellSession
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
- WebViewCaptureView
- ComStream
- processor.ts
- HistoryViewKind
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- Decision
- GcPauseRecorder
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- DefaultAppViewModel
- Native
- EditCommand
- .Check
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- SnapCommandStepTests
- .Replace_preview_and_summary_render_with_named_rows_and_live_regions
- Folio.Core.Clipboard
- WatchModeChromeTests
- TextDocument
- TestOutputLogger
- ViewSettingsTests
- PreviewBlockPicturesTests
- VelopackUpdateService
- EncodingAndLineEndingTests
- navigate.ts
- outline/extract.ts
- BackgroundPrimaryProcess
- .Parse
- UpdateDownloadTests
- RecentStoreOptions
- LatexPrintExportTests
- UndoReplaceButton
- sanitize.ts
- PrintExportTests
- Concept: a two-way link between Folio and Claude sessions
- UninstallCleanupTests
- UserControl
- NativeClipboard
- ContentZoomTests
- ShellRecycleBin
- IWorkspaceFileSystem
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0857. A link in an HTML document asks before it opens the browser or mail program
- Decision
- ResourceDictionary
- BridgeMessageType
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- ShellDialog
- FakeUpdateService
- .HostFor
- Folio.PreviewHandler.Tests.Infrastructure
- history.spec.ts
- 0845. Link checker and backlinks across the workspace folder
- 0532. view.reveal selects a range: optional endLine and endColumn
- syntaxMathText.ts
- PreviewSession
- TabColorService
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- PrintSettingsTests
- .StartAsync
- FileAssociations
- IUiDispatcher
- LatexSyncTexSessionTests
- SystemProxySettings
- IEditorPageLink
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
- .ReadAllAsync
- DocumentAppendTests
- .Run
- Build Spec: Folio, a Windows document viewer/editor
- FakeReporter
- csvReload.spec.ts
- BlockCaptureSurface
- themes.spec.ts
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view
- ProblemsPanelViewModel
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- .Choose
- ScreenshotConsent
- .Interface_size_150_percent_scales_the_window_live_and_ui_automation_still_finds_the_controls
- .Ask
- WindowsTextScale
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
- ServedFileWatch
- WinRtToastPlatform
- InboxPanelTests
- .Dispose
- .RunAsync
- PdfText
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- IClipboard
- 6. Bridge v1 protocol
- fragment.ts
- DefaultAppBannerTests
- .Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects
- .Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again
- Task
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
- Folio.Cli.Tests.csproj
- RemoteResourceProxyTests
- OutsideChangeUndoTests
- DisplayProtocol
- 0816. Framework images are paged in off the UI thread after startup
- ResultsTree
- .Attach
- 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB
- PageList
- Releasing Folio
- 0623. Copy as Rich Text of HTML documents: the host reads the isolated view's selection with a fixed script and cleans it itself
- changeMarks.spec.ts
- IpcChannel
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- .Build
- .RunAsync
- Contributing to Folio
- DocumentLoadThreadPoolTests
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- ConsoleAndDialogReporter
- FileChangeMonitorDependencyWatcher
- Folio user guide
- TabColorStoreOptions
- SidePanelLayoutPlannerTests
- .IsLight
- Folio 0.9.7 beta
- .Two_agent_writes_are_listed_compared_and_the_opened_version_restored_as_an_unsaved_change
- LinkIndex
- Folio
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- EditCommandTests
- htmlDocumentExport.spec.ts
- Folio.Core.Paths
- PathPolicy
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- .NewIdentity
- 0292. What a document may configure in Mermaid
- LinkScannerBoundsTests
- WindowsAssociationQuery
- 0712. MCP tool schemas and error shapes
- SettingsWindowLoadTests
- Folio.Core.Settings
- urlPolicy.ts
- CommandTests
- M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)
- .SaveAsync
- Program
- SessionCoordinatorTests
- 0721. Associations and the PATH entry point into `current\`, Velopack's stable location
- pdfView.spec.ts
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- Built-in MCP server (folio-8mi)
- UserControl
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0114. No-activate mode: automation and UI test runs never take the foreground
- WatchModeCommandTests
- UserControl
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH
- .Parse
- 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings
- ReleaseConfigurationTests
- Folio.Snap.csproj
- Folio.Architecture.Tests.csproj
- 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside
- AtomicWriter
- 0702. Update checks: on request, opt-in at startup, never in test or automation runs
- 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper
- ExternalChangeService
- PrintSettleTests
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
- AnyType
- ThemeCustomCssPayload
- Security policy
- render
- JitMethodMap
- Folio.UiTests.csproj
- LinkIndexTests
- .Harness
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- HistoryStoreLock
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- 0216. Interim preview link and image policy until sanitization and remote content land
- QueryBox
- 0714. Display commands never take the foreground
- Folio.App.Wpf.Tests.csproj
- enum
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- FolioApp
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- NarrowSearchBox
- ProblemsPanel
- WorkspaceTreeTests
- .SeedAsync
- 0818. Free code signing through the SignPath Foundation
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- Folio.PreviewHandler.Tests.csproj
- IpcMessages.cs
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- .Register
- 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user
- 0320. Render-complete waits for the images of the render
- .Scan
- WorkspaceListingFailureTests
- DocumentTabControl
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
- .Evaluate
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- UserControl
- HtmlDocumentExportTests
- definitions
- Root
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- 0817. Snap runs under a temporary drive letter
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- 0807. Large preview patches run in time slices; a first render shows its top while the rest is built
- Folio 0.9.5 beta
- 0542. Quick Open without a folder: recent files and Open Folder
- .MigrateLegacyWatchMode
- .Show
- FolioWindowScale
- Region
- Changelog
- ContentScroll
- DataItemPeer
- NavColumn
- LatexProblemList
- FolioSettings
- BackgroundPrimaryLaunchTests
- ITaskbarAttention
- BridgeRecords.g.cs
- KnownFolders
- DefaultAppsTests
- .Each_named_bar_is_in_the_automation_tree
- InboxToastTests
- HelpDocumentsTests
- ChangeMarksChromeTests
- Button
- ShellRecycleBinTests
- .ParsePayload
- Velopack packaging (folio-4x5.1)
- SummaryList
- .WithBytes
- Folio.Core.Watching
- SessionJson
- hast-util-from-html
- WorkspaceFileIndex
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
- 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback
- 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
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
- 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks
- .Locate
- remark-parse
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- Zoom and interface size (folio-4x5.16)
- HtmlSelectionCleanerTests
- 0703. Updates are applied only after the exit flow; never at startup, never a forced restart
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio
- winget manifest for Folio
- Folio 0.9.1 beta
- 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP
- ChangeMarksSettingsTests
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- enum
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)
- 0322. Snapshot baselines are compared in CI with a tolerance
- Folio 0.9.6 beta
- mdast-util-definition-list
- LoopbackHttpServer
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- 0543. Quick Open command, shortcut and window
- enum
- 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel
- hast-util-to-html
- 0601. HTML export images: page tokens, embedded by the host under the preview's own rules
- sources/README.md
- 0819. Folio on winget
- monaco-editor
- DisplayProtocolTests
- Host
- 0801. Performance budgets for v1 and how they are measured
- Folio 0.9.2 beta
- .Map
- Folio 0.9.8 beta
- vite.pdfview.config.ts
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- StatusInboxButton
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- ILatexBuildService
- UserControl
- Problems
- 0713. Render report: a `render.report` bridge request read from the preview DOM
- ChangeMarkCommandTests
- HtmlCopyRichTextTests
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- 0016. Files that do not round-trip open read-only
- 0026. Persistence: settings roaming, state and caches local, one override for tests
- Kind
- Peer
- 0133. One build id, stamped into Folio.exe and the editor bundle
- 0340. File change monitor: watcher, coalescer, probe, events
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- FakeQuery
- 0838. Per-tab watch mode: Static, Monitored or Live
- github-slugger
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- LiveAnnounce
- .Parse
- 0810. A launch that cannot reach or become the primary says why when nobody can see stderr
- .MoveRegionFocusAsync
- 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts
- InboxNotifications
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
- UserControl
- 0200. LaTeX is out of the initial release
- 0201. LaTeX is back in scope
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0324. The host confirms the page's render state before a capture
- 0332. The map scope allowlist
- 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows
- folio on PATH (folio-4x5.3)
- 0611. Print the export document in a hidden, locked-down WebView2
- 0805. The HTML view's live reload pauses above the preview limit
- 0829. Old LaTeX build folders are pruned at startup
- Folio 0.9.11 beta
- .NewWindow
- .Encode
- Folio 0.9.9 beta
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- .From
- 0182. Prune the recent list after first paint, on the thread pool
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- 0282. When a task checkbox is clickable, and how it behaves
- 0321. Playwright snapshot tests over the fixtures
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- 0360. The change banner and the tab marker
- 0828. The .tex file-association toggle returns
- 0508. The folders Find in Files skips stay a constant for now (no settings key)
- 0804. HTML files above the preview limit open in the raw view
- 0806. The host reads chunked page payloads as UTF-8 without pooled buffers
- PdfView
- TextSearcher
- .Only_the_selected_tab_shows_the_accent_bar
- BridgeSessionOpenFailureTests
- 0222. Status bar: word count, render status and clickable items
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- 0323. Snapshots neutralize charts with relative data (temporary)
- 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting
- 0510. Host edits converge on the page and rebase past a racing keystroke
- 0523. Live tree updates: one folder watch per workspace, routed by root
- 0839. Text and config file associations
- nodes.ts
- .ReadAllBytes
- Folio 0.9.10 beta
- PackSchemeRegistration.cs
- HtmlServedFilesTests
- properties
- SessionEndHandler
- HtmlSelectionCleaner
- BridgeSessionEditTests
- ProblemsPanelViewModelTests
- viewer.ts
- ListSyncTests
- Writer
- mermaid
- TaskbarAttention
- ProblemsPanelTests
- .Fit
- .Create
- focusRegions.ts
- MenuStructureTests
- BlockPicture
- outlinePanel.ts
- PdfExportFileTests
- .ConnectAsync
- ListsKeepTheirPlaceTests
- SkippedFolderEntryTests
- Task
- .FocusRegionNow
- InboxToast
- ThemeService
- .DecideSessionEnd
- latex.ts
- HeldStream
- ScreenshotPermissionBar
- InboxSessionStatusTests
- StringListEditorViewModel
- LiveTextGuardTests
- TimeProvider
- SaveGuardTests
- ChildrenWatchTests
- Folio.App.Wpf.Notifications
- TabStripTarget
- FollowEndTests
- ClipboardText
- .GetFileInformationByHandle
- FakePlatform
- .WriteSessionAsync
- NameOnDisk
- .Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing
- DefaultAppTests
- InboxPanel
- .Post
- .Flush
- reveal.test.ts
- EncodingFixtureTests
- DocumentFolderFilesTests
- FakeFolderWatcher
- UiaAudit
- ListFocusKeeper
- .A_click_goes_through_the_UI_thread_into_the_launch_path_and_stops_after_dispose
- .TryNormalize
- .WriteAndRestoreAsync
- DocFlushResult
- .SendAsync
- HtmlClipboardRtf
- Parsers
- .Leaves
- ProcessIntegrity
- tasks.ts
- sync.ts
- diff.spec.ts
- InboxPanelStatusTests
- RecentFoldersTests
- ScreenshotPermissionPromptTests
- SessionPermissionPromptTests
- HtmlClipboardText
- Amendment (owner answer q55, 2026-12-18; built in folio-2wu): `screenshot` with per-session consent
- 0844. Inbox panel, notifications, answer history and the connector switch
- AutomationPopups
- .Update
- InboxPanelCorrectionTests
- ExcludingHost
- ReportExpander
- 3. Needs
- Position
- required
- JsonSerializerOptions
- ScreenshotPermissionPromptViewModel
- RoutedEventArgs
- 0849. Print and PDF of scripted HTML pages: the isolated view prints its own page, after a bounded settle
- Getting started with Folio
- ListLogger
- .Compose
- TabInsertionAdorner
- 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does
- 0846. Append-aware reload of a growing file, and Follow end
- pdfview/main.ts
- InboxToastActivation
- HighlightedText
- .IsDown
- HashCursor
- .An_outside_write_shows_the_count_and_View_Next_change_and_Clear_change_marks_work
- FakeFolderWatcher
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- 0821. F6 region cycling and the Tab order
- 0842. Platform targets: macOS desktop and an iOS companion; every feature states its platforms
- 0843. Every wait in the shell tests is bounded; CI dumps a test host that hangs
- 0848. SyncTeX forward and inverse search
- 0851. Edit menu: Undo, Redo, Cut, Copy, Paste and Select All routed to the focused surface
- 0858. Files are watched per drive or share, so a place that does not answer holds up only its own files
- 0859. The side panels share the window's width with the document
- 0860. Status texts are announced through one mechanism
- EventArgs
- .ShellRenderedAsync
- LatexErrorPanel
- ViewMode
- Builder
- AutomationProtocol
- Folio.Setup.Tests.csproj
- outlinePanel.test.ts
- .A_folder_whose_listing_failed_says_so_in_the_name_a_screen_reader_reads
- HtmlSelectionCleanerBoundsTests
- TempTree
- ExportPdfTests
- ExpandButton
- 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys
- 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate
- 0847. Project identity: one normalized root path, shared with CC-Docket, the docket server and Minuit
- 0853. A save never destroys a version of the file that Folio did not see
- 0855. Hot-exit buffers that cannot be read are kept, and a failed backup is retried and shown
- 0856. When Windows signs out, restarts or shuts down, unsaved text is written first or the user is asked
- Menu reorganisation: review and plan (folio-tdo)
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- .InsertionSlot
- PreviewContextMenu
- StuckThread
- .RetryUntilStoppedAsync
- SlotKeyComparer
- 0025. Core owns keybindings; the page forwards app shortcuts
- 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge
- 0820. HTML view: Chromium itself connects nowhere (browser arguments on the user-content environment)
- 0852. Local WebView2 runs check the integrated-GPU pin
- Folio for AI agents: `folio mcp`
- Copy rendered selection as rich text (folio-u6y.3)
- Folio 0.9.12 beta
- Folio 0.9.13 beta
- Folio 0.9.14 beta
- Folio 0.9.15 beta
- DocumentTabControlAutomationPeer
- IpcProtocol
- DocumentObserver
- FakeSurface
- EditMessageTests
- SegmentList
- sluggerParity.test.ts
- 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places
- 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page
- 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view
- 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures
- 0710-built-in-mcp-server.md
- 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1
- 0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor
- 0822. Release notes in the update flow
- 0841. Extensions are out-of-process connectors, not in-process plugins
- Make Folio the default (folio-4x5.14)
- .CaptureComposed
- BridgeException
- .Parse
- Folio.ViewModels.Tests.csproj
- 0245. Minimal page-to-host request helper
- 0253. Table view: scroll sync by source line, off while sorted
- 0281. A task toggle is one Monaco edit, verified against the buffer
- 0283. Task toggle tests: what is covered where
- 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility
- 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- 0612. Print and PDF scope: Markdown only for 1.0 work so far
- 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates
- 0811. A dark document prints one colour edge to edge: `@page { background }`, not margin-to-padding
- 0813. Document-folder images are read into memory and closed before the response is set
- 0815. Accessibility rules the tests enforce, and what may be exempted
- Separator
- Viewport
- Slash

## God Nodes (most connected - your core abstractions)
1. `Window` - 327 edges
2. `DocumentTabViewModel` - 273 edges
3. `BridgeSession` - 179 edges
4. `AppViewModel` - 169 edges
5. `Folio.Core.Documents` - 154 edges
6. `Folio.Core.Paths` - 153 edges
7. `Folio.ViewModels.Shell` - 152 edges
8. `TextDocument` - 144 edges
9. `HtmlPreviewView` - 134 edges
10. `Folio.Core.Settings` - 118 edges

## Surprising Connections (you probably didn't know these)
- `BridgeTestPage` --references--> `DiffOpenPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `BridgeTestPage` --references--> `ClipboardRichSelectionPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `UiaDriver` --references--> `Application`  [EXTRACTED]
  tools/Folio.Snap/UiaDriver.cs → src/Folio.App.Wpf/App.xaml
- `FakeSurface` --implements--> `IAutomationSurface`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/AutomationCaptureTests.cs → src/Folio.App.Wpf/Automation/AutomationSurfaces.cs

## Import Cycles
- None detected.

## Communities (1167 total, 50 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.06
Nodes (33): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+25 more)

### Community 2 - "0841-extensions-are-out-of-process-connectors.md"
Cohesion: 0.09
Nodes (22): 0840. Claude session bridge: protocol, `folio bridge` and the `inbox` pipe capability, Alternatives considered, Choices that depend on the owner's open questions (concept section 7), Consequences, Context, Decision, Platforms, References (+14 more)

### Community 3 - "SnapIntegrationTests"
Cohesion: 0.08
Nodes (21): ExitCode, ImageStats, CancellationToken, Dictionary, Fact, JsonElement, McpClient, Task (+13 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 5 - "Folio.slnx"
Cohesion: 0.18
Nodes (9): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.Extensions.TimeProvider.Testing, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk, net10.0 (+1 more)

### Community 6 - "ReleaseNotesTests"
Cohesion: 0.10
Nodes (14): GeneratedRegex, IEnumerable, int, IReadOnlyList, Regex, Uri, ReleaseNotes, VersionNotes (+6 more)

### Community 7 - "generate-large.mjs"
Cohesion: 0.06
Nodes (36): Article, ADR-0807, Observed, cache, dir, generateDocument(), generateMarkdown(), percentile() (+28 more)

### Community 8 - "devDependencies"
Cohesion: 0.05
Nodes (37): ajv, @axe-core/playwright, eslint, @eslint/js, globals, happy-dom, jsdom, micromark-util-types (+29 more)

### Community 9 - "Folio: standing rules for agents"
Cohesion: 0.12
Nodes (17): Agent Context Profiles, Beads (bd 1.2.2), Beads Issue Tracker, Build and test, Commits, File preservation (SPEC 5.3, 9.9), Folio: standing rules for agents, Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes) (+9 more)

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
Cohesion: 0.24
Nodes (9): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+1 more)

### Community 14 - "agent-sim"
Cohesion: 0.22
Nodes (8): agent-sim, Content mutations (`--mutation`), Output, Safety, Save patterns (`--pattern`), Tests, Timing, Windows behaviour (observed, Windows 11, Node 24)

### Community 15 - "Beads"
Cohesion: 0.29
Nodes (6): Beads, Core CLI Workflow, First Step, Preferred Route, Rules, What Belongs In Beads

### Community 16 - "NNNN. Title in plain words"
Cohesion: 0.25
Nodes (7): Alternatives considered, Consequences, Context, Decision, NNNN. Title in plain words, Platforms, References

### Community 17 - "0001. Record decisions as ADRs in docs/decisions"
Cohesion: 0.29
Nodes (6): 0001. Record decisions as ADRs in docs/decisions, Alternatives considered, Consequences, Context, Decision, References

### Community 18 - "0002. Repository: GitHub bbuehne/Folio, private, MIT license"
Cohesion: 0.29
Nodes (6): 0002. Repository: GitHub bbuehne/Folio, private, MIT license, Alternatives considered, Consequences, Context, Decision, References

### Community 19 - "0003. Bridge, WebView2 hosting and Monaco move into M1"
Cohesion: 0.29
Nodes (6): 0003. Bridge, WebView2 hosting and Monaco move into M1, Alternatives considered, Consequences, Context, Decision, References

### Community 20 - "0004. Pin the .NET SDK with global.json (10.0.405 since 2026-12-20, latestPatch, no prerelease)"
Cohesion: 0.29
Nodes (6): 0004. Pin the .NET SDK with global.json (10.0.405 since 2026-12-20, latestPatch, no prerelease), Alternatives considered, Consequences, Context, Decision, References

### Community 21 - "0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)"
Cohesion: 0.29
Nodes (6): 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet), Alternatives considered, Consequences, Context, Decision, References

### Community 22 - "0006. Keep the fixture corpus byte-exact in git and in editors"
Cohesion: 0.29
Nodes (6): 0006. Keep the fixture corpus byte-exact in git and in editors, Alternatives considered, Consequences, Context, Decision, References

### Community 23 - "0010. Velopack packId must not be "Folio"; uninstall clears only the cache"
Cohesion: 0.29
Nodes (6): 0010. Velopack packId must not be "Folio"; uninstall clears only the cache, Alternatives considered, Consequences, Context, Decision, References

### Community 24 - "SyncTexReaderTests"
Cohesion: 0.06
Nodes (30): Sheet, Span, bool, byte, Dictionary, double, IEnumerable, int (+22 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "README.md"
Cohesion: 0.13
Nodes (11): Agent instructions, Code signing policy, How a release is signed, Privacy, Reporting a problem, Team roles, What is signed, Artwork (+3 more)

### Community 27 - "SettingsChangedEventArgs"
Cohesion: 0.10
Nodes (16): SettingsChangedEventArgs, bool, PropertyChangedEventArgs, ConnectionsViewModel, Fact, InlineData, string, Task (+8 more)

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "explorerPreview/main.ts"
Cohesion: 0.04
Nodes (50): ADR-0266, preview, render(), app, asyncBlocks, codeTools, notice, pane (+42 more)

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
Cohesion: 0.07
Nodes (17): ItemCollection, bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, IEnumerable (+9 more)

### Community 48 - "HistoryStore"
Cohesion: 0.05
Nodes (42): IndexLine, IndexState, byte, DateTimeOffset, JsonElement, ReadOnlySpan, HistoryIndex, IndexLine (+34 more)

### Community 49 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 50 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 51 - "HtmlFindViewModel"
Cohesion: 0.06
Nodes (27): Actions, Pane, Query, KeyEventArgs, KeyEventArgs, HtmlFindEventArgs, HtmlFindEventArgs, string (+19 more)

### Community 52 - "HistoryRecorder"
Cohesion: 0.06
Nodes (40): ScriptedStore, HistoryListResult, HistoryReadResult, HistorySpaceUsed, bool, CancellationToken, CancellationTokenSource, ILogger (+32 more)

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

### Community 57 - "PdfPrintRulesTests"
Cohesion: 0.11
Nodes (12): COMException, CoreWebView2NavigationStartingEventArgs, CoreWebView2WebResourceContext, CoreWebView2WebResourceRequestedEventArgs, CoreWebView2WebResourceContext, Fact, Func, InlineData (+4 more)

### Community 58 - "HistoryPanelViewModel"
Cohesion: 0.06
Nodes (28): LoadedVersion, RestoredText, SelectionChangedEventArgs, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string (+20 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (8): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionTests, Func

### Community 60 - ".Run"
Cohesion: 0.08
Nodes (16): Folio.Setup, IReadOnlyList, Answer, Bootstrapper, IConfirmation, IReporter, ISetupRunner, int (+8 more)

### Community 61 - "CurrentUserPipe"
Cohesion: 0.05
Nodes (45): GenericAce, MandatoryLabel, SafeAccessTokenHandle, SecurityAttributes, ServerProcess, CancellationToken, int, IntPtr (+37 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.02
Nodes (49): ADR-0124, fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit (+41 more)

### Community 63 - ".StartAsync"
Cohesion: 0.06
Nodes (39): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+31 more)

### Community 65 - "DisplayHost"
Cohesion: 0.09
Nodes (25): Capture, Element, ScreenshotTarget, CancellationToken, Dispatcher, FrameworkElement, Func, IEnumerable (+17 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (35): IncomingPayload, PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel (+27 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (28): Payload, ValueTask, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion (+20 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "TabEditor"
Cohesion: 0.02
Nodes (69): Adopted, ColumnDefinition, Created, Grid, SpareEditor, BitmapSource, bool, CancellationToken (+61 more)

### Community 70 - "client.ts"
Cohesion: 0.03
Nodes (114): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+106 more)

### Community 71 - "PdfPreviewView"
Cohesion: 0.05
Nodes (34): Action, bool, Border, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment (+26 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.06
Nodes (32): BufferUnavailable, IsDirty, RecoveredBuffer, CancellationToken, int, IReadOnlyList, Task, TimeSpan (+24 more)

### Community 73 - "ProjectIdentityTests"
Cohesion: 0.09
Nodes (20): StringComparer, StringComparison, PathCase, PathIdentity, PathNormalization, PathSpelling, int, string (+12 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (26): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, Lock, Task (+18 more)

### Community 75 - "bridge/protocol.ts"
Cohesion: 0.02
Nodes (174): ADR-0024, ADR-0050, ADR-0122, ADR-0244, ADR-0407, ADR-0825, ADR-0853, ApplyEditsReason (+166 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.06
Nodes (32): DateOnly, ILoggerProvider, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, DateTimeOffset (+24 more)

### Community 77 - "editing.ts"
Cohesion: 0.05
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.15
Nodes (11): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, Task, Theory (+3 more)

### Community 79 - ".AddFile"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.12
Nodes (12): byte, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory, DocumentTabViewModelTests (+4 more)

### Community 81 - ".Args"
Cohesion: 0.06
Nodes (43): Fact, Task, Fact, Task, AutomationElement, Fact, TimeSpan, Window (+35 more)

### Community 82 - "EditorWebView"
Cohesion: 0.04
Nodes (53): ActivationWindow, Decorator, CoreWebView2Environment, Dispatcher, Func, Lock, string, Task (+45 more)

### Community 83 - "DocumentEncoding"
Cohesion: 0.09
Nodes (24): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlyMemory, ReadOnlySpan, DocumentCodec (+16 more)

### Community 84 - "BridgeSession"
Cohesion: 0.04
Nodes (50): CorePush, EditorActionEventArgs, OpenState, OutlineToggleEventArgs, PageEdit, PageTextState, ChangeMarksCountPayload, DocChangedPayload (+42 more)

### Community 85 - "pdfview/protocol.ts"
Cohesion: 0.13
Nodes (26): documentPath(), exactKeys(), Fields, isInt(), isNumberIn(), isRecord(), isTheme(), MAX_COORDINATE (+18 more)

### Community 86 - "index.ts"
Cohesion: 0.11
Nodes (32): ParseResult, ADR-0030, AbbrDefinition, Mark, Subscript, Superscript, collectHeadings(), FrontMatter (+24 more)

### Community 87 - ".Create"
Cohesion: 0.10
Nodes (10): IEnumerable, ReadOnlySpan, SettingsHarness, Fact, Func, InlineData, JsonNode, Task (+2 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.07
Nodes (14): Fact, InlineData, Task, Theory, AppViewModelTests, Fact, Task, DisplayOpenActivationTests (+6 more)

### Community 89 - "SessionStore"
Cohesion: 0.05
Nodes (51): Exception, WatchMode, HotExitReference, SessionTab, SessionWindow, bool, CancellationToken, ConditionalWeakTable (+43 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.12
Nodes (11): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair (+3 more)

### Community 91 - "preview.ts"
Cohesion: 0.03
Nodes (93): RenderCompletedPayload, RenderReportProblem, TaskToggleOutcome, TaskToggleRequest, AsyncBlockCounts, DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled() (+85 more)

### Community 92 - ".RestoreAsync"
Cohesion: 0.09
Nodes (39): CancellationToken, Fact, Task, SessionHtmlScriptsTests, CancellationToken, Fact, Task, TimeSpan (+31 more)

### Community 93 - "LatexPreviewSession"
Cohesion: 0.05
Nodes (35): LatexCompileResult, bool, byte, CancellationToken, CancellationTokenSource, DateTime, Dictionary, Document (+27 more)

### Community 94 - "FolioActivationWatcher"
Cohesion: 0.06
Nodes (29): GuiThreadInfo, LastInputInfo, StdioClientTransport, bool, CancellationToken, DateTime, Dictionary, DllImport (+21 more)

### Community 95 - "ReleaseNotesFlowTests"
Cohesion: 0.11
Nodes (13): bool, Func, string, Task, Uri, ReleaseNotesViewer, Fact, RecordingLauncher (+5 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "SnapDrive"
Cohesion: 0.11
Nodes (12): Fact, PathGuardTests, HashSet, IEnumerable, PathGuard, bool, Func, LibraryImport (+4 more)

### Community 98 - ".Encode"
Cohesion: 0.12
Nodes (8): Column, Line, Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - "asyncBlocks.ts"
Cohesion: 0.04
Nodes (61): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+53 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.04
Nodes (32): NumericParse, HistoryExclusionGroup, PropertyChangedEventArgs, SettingsViewModel, AsyncRelayCommand, bool, CultureInfo, DefaultAppViewModel (+24 more)

### Community 101 - "Window"
Cohesion: 0.01
Nodes (309): AllowRemoteContent, AskToMakeDefault, AssociateFolders, AssociateHtml, AssociateLatex, AssociateMarkdown, AssociateText, AutosaveDelayError (+301 more)

### Community 102 - "AppPaths"
Cohesion: 0.05
Nodes (36): DispatcherUnhandledExceptionEventArgs, LoggerFactory, DateTimeOffset, Exception, Func, ILogger, int, string (+28 more)

### Community 103 - "RecentStore"
Cohesion: 0.09
Nodes (22): Folders, JsonArray, Action, TimeSpan, bool, CancellationToken, Files, IEnumerable (+14 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.15
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RenderReport"
Cohesion: 0.11
Nodes (15): RenderReport, CancellationToken, Task, CancellationToken, Task, RenderReports, CancellationToken, DocumentTabViewModel (+7 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.12
Nodes (19): CancellationToken, IReadOnlyList, string, Task, SaveBatch, IReadOnlyList, Task, ChoiceOption (+11 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.19
Nodes (5): IReadOnlyList, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.02
Nodes (72): ContextMenu, ItemsControl, LatexCompiledPdf, OutsideChangeUndo, string, TabContextMenu, WatchModeMenu, WatchMode (+64 more)

### Community 109 - "ViewMode"
Cohesion: 0.06
Nodes (29): ViewMode, createEditorFind(), FindControllerLike, FindStateLike, MONACO_FIND_IDS, ADR-0824, EditorFindTarget, FindCommand (+21 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.15
Nodes (12): CancellationToken, Task, DocumentFile, ReadOnlyMemory, SaveResult, ISelfSaveRegistry, CancellationToken, Fact (+4 more)

### Community 112 - "SettingsWindowStructureTests"
Cohesion: 0.13
Nodes (11): double, SettingsLayout, Action, DependencyObject, Fact, IEnumerable, InlineData, Theory (+3 more)

### Community 113 - "HtmlPreviewSessionTests"
Cohesion: 0.13
Nodes (14): bool, DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, long (+6 more)

### Community 114 - "FocusRegionsTests"
Cohesion: 0.10
Nodes (16): CancellationToken, Task, DocumentTabViewModel, IReadOnlyDictionary, IReadOnlyList, string, WindowViewModel, FocusLayout (+8 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.03
Nodes (63): ClipboardCaptureDonePayload, ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload (+55 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.07
Nodes (19): ExternalChangeActions, ReloadRequested, AsyncRelayCommand, bool, DateTimeOffset, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand (+11 more)

### Community 117 - "AppViewModel"
Cohesion: 0.03
Nodes (39): DisplayHost, InboxHostBridge, SettingsWindowInfo, CommandPaletteWindowPresenter, QuickOpenWindowPresenter, SettingsWindowPresenter, TabColorDialogPresenter, UiThreadPriority (+31 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.08
Nodes (24): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+16 more)

### Community 119 - "WatchLane"
Cohesion: 0.06
Nodes (34): Input, Action, AddInput, bool, CancellationToken, Channel, Dictionary, Exception (+26 more)

### Community 120 - "docId"
Cohesion: 0.08
Nodes (28): docId, state, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewStatePayload, description, properties (+20 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.13
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "exporter.test.ts"
Cohesion: 0.06
Nodes (51): blobToDataUrl(), buildStylesheet(), escapeStyleText(), ExportStyles, externalUrls(), inlineFonts(), isDataUrl(), neutralizeUserCss() (+43 more)

### Community 123 - ".Add"
Cohesion: 0.11
Nodes (19): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+11 more)

### Community 124 - "JumpListTests"
Cohesion: 0.13
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.14
Nodes (13): char, GeneratedRegex, int, Regex, LinkRefusal, LinkResolver, LinkTarget, LinkTargetKind (+5 more)

### Community 126 - "InboxProtocolTests"
Cohesion: 0.12
Nodes (20): ConcurrentBag, CancellationToken, SemaphoreSlim, Task, ValueTask, InboxClient, CancellationToken, ConcurrentQueue (+12 more)

### Community 127 - "PlacementRect"
Cohesion: 0.13
Nodes (15): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+7 more)

### Community 128 - "CommandRegistry"
Cohesion: 0.07
Nodes (31): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+23 more)

### Community 129 - "SnapRunner"
Cohesion: 0.13
Nodes (17): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, Action, CancellationToken (+9 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (35): dompurify, gemoji, hast-util-sanitize, mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+27 more)

### Community 131 - ".Snapshot"
Cohesion: 0.20
Nodes (4): Fact, string, FileAssociationsTests, IReadOnlyList

### Community 132 - "SpareEditorTests"
Cohesion: 0.19
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.05
Nodes (38): PreviewHeadingRevealEventArgs, ValueTask, RichClipboardContent, CancellationToken, Func, GeneratedRegex, Regex, Task (+30 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (20): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Dictionary, Dispatcher (+12 more)

### Community 135 - "HistoryStoreTests"
Cohesion: 0.15
Nodes (10): Task, CancellationToken, DateTimeOffset, Fact, FakeTimeProvider, InlineData, string, Task (+2 more)

### Community 136 - "NativeMethods"
Cohesion: 0.10
Nodes (17): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+9 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.10
Nodes (12): IReadOnlyList, BridgeTextEdits, int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo (+4 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.13
Nodes (20): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, string, TimeProvider, DocumentChangeStateMachine (+12 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - ".HandleAsync"
Cohesion: 0.10
Nodes (23): AutomationId, CommandId, CancellationToken, Task, TimeSpan, AutomationViewMode, IAutomationHandler, CancellationToken (+15 more)

### Community 142 - "waitRendered"
Cohesion: 0.01
Nodes (176): ADR-0017, ADR-0090, ADR-0321, ADR-0323, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload (+168 more)

### Community 143 - "JumpListService"
Cohesion: 0.09
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "Pipeline"
Cohesion: 0.18
Nodes (7): DateTimeOffset, Fact, int, IReadOnlyList, TimeSpan, ChangePipelineTests, Pipeline

### Community 145 - "mapDraw.ts"
Cohesion: 0.04
Nodes (60): RFC-7946, SVG_NAMESPACE, buildMapSvg(), Cached, Lru, MapBlocks, MapBlocksOptions, MapDrawApi (+52 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.03
Nodes (34): 0240. Markdown emphasis toggle (Ctrl+B / Ctrl+I), Decision, 0241. Ctrl+K link binding and the Monaco chord prefix, Decision, 0242. Markdown link and paste-URL rules, Decision, 0243. Markdown table formatter and the editor.action event, Decision (+26 more)

### Community 148 - "List"
Cohesion: 0.05
Nodes (45): Diagnostics, SelectedDiagnostic, FileRead, ParseResult, List, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity (+37 more)

### Community 149 - ".OpenAndTabsAsync"
Cohesion: 0.07
Nodes (31): Folio.Perf, DateTimeOffset, IReadOnlyDictionary, IReadOnlyList, Process, Regex, string, Task (+23 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (26): FileEntry, FolderEntry, New, Old, Action, bool, CancellationToken, DateTime (+18 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.05
Nodes (22): Func, Fact, InlineData, Theory, HistorySettingsTests, Fact, InlineData, Theory (+14 more)

### Community 152 - "transport.ts"
Cohesion: 0.12
Nodes (10): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+2 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.07
Nodes (28): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+20 more)

### Community 154 - "properties"
Cohesion: 0.07
Nodes (31): description, $ref, description, type, properties, properties, description, $ref (+23 more)

### Community 155 - ".RunAsync"
Cohesion: 0.07
Nodes (41): ArrayBufferWriter, LineWriter, CancellationToken, Func, Task, TimeSpan, IInboxConnection, IInboxConnector (+33 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.28
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "FindInFilesViewModel"
Cohesion: 0.08
Nodes (25): CountingDispatcher, FakeHost, bool, Func, int, ITimer, Lock, object (+17 more)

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

### Community 162 - "InboxHistoryStore"
Cohesion: 0.06
Nodes (36): CancellationToken, IEnumerable, int, IReadOnlyList, JsonElement, long, ReadOnlySpan, SemaphoreSlim (+28 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.24
Nodes (8): Seed, AutomationElement, CancellationToken, Fact, Task, Window, Seed, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (19): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+11 more)

### Community 165 - ".ConnectAsync"
Cohesion: 0.07
Nodes (32): Func, TimeSpan, ValueTask, Action, bool, CancellationToken, int, IReadOnlyList (+24 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (24): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+16 more)

### Community 167 - ".RunMs"
Cohesion: 0.10
Nodes (10): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, int, GrowthHashingTests, Fact (+2 more)

### Community 168 - "AutomationHost"
Cohesion: 0.18
Nodes (12): CancellationToken, Dispatcher, Func, ILogger, int, MainWindow, Task, TaskCompletionSource (+4 more)

### Community 169 - ".ForegroundIsOurs"
Cohesion: 0.10
Nodes (16): Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests, DllImport, Fact, int (+8 more)

### Community 170 - "LivePreview"
Cohesion: 0.06
Nodes (22): ContentPolicy, RichCopyOptions, MarksState, stepMark(), stepRun(), show(), RenderedVersion, ADR-0833 (+14 more)

### Community 171 - "Folio.ViewModels.Shell"
Cohesion: 0.03
Nodes (21): Folio.App.Wpf.Tests, Folio.App.Wpf.Services, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs (+13 more)

### Community 172 - "CaptureNativeMethods"
Cohesion: 0.17
Nodes (10): Int32Rect, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint (+2 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (89): ADR-0301, vegaBlocks, createDataReader(), DataReader, ChartBackend, dropUnnamedSymbolRoles(), elementsNamed(), prefixIds() (+81 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.08
Nodes (25): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+17 more)

### Community 176 - "Window"
Cohesion: 0.02
Nodes (94): ActualWidth, App.DefaultApp, App.RecoveryNotice, App.ScreenshotPermission, App.SessionPermission, App.Theme, App.UpdateDownload, ChangeMarksAccessibleName (+86 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.17
Nodes (13): Count, Private, Sample, Action, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - ".WriteAllBytes"
Cohesion: 0.12
Nodes (15): ICollection, int, Lock, long, ReadOnlySpan, TimeProvider, KeptVersionStore, Action (+7 more)

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.06
Nodes (30): Listing, bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel, Action (+22 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "renderer.ts"
Cohesion: 0.03
Nodes (77): ADR-0216, KATEX_CLASSES, attributeOf(), Block, blockKey(), convert(), cyrb53(), keyLength() (+69 more)

### Community 182 - "properties"
Cohesion: 0.07
Nodes (29): edits, highlight, keepScroll, reason, DocApplyEditsPayload, description, properties, required (+21 more)

### Community 183 - "LowIntegrity"
Cohesion: 0.13
Nodes (13): DllImport, int, IReadOnlyDictionary, IReadOnlyList, nint, Process, string, uint (+5 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "HistoryView"
Cohesion: 0.04
Nodes (50): ADR-0354, DiffCloseReason, DiffKind, DiffOpenPayload, DiffOpenResult, HistoryOpenResult, HistoryOpenVersionPayload, HistoryVersion (+42 more)

### Community 186 - "HistoryCaptureTests"
Cohesion: 0.15
Nodes (12): CancellationToken, Dictionary, DocumentTabViewModel, Fact, InlineData, IReadOnlyList, Task, TaskCompletionSource (+4 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.14
Nodes (15): PageMessagesBefore, Policy, RecordingTarget, PreviewContentPolicy, ConcurrentQueue, Fact, FakeDialogs, IReadOnlyList (+7 more)

### Community 188 - "HtmlDocumentExport"
Cohesion: 0.16
Nodes (14): IDocument, CancellationToken, Func, IElement, IHtmlDocument, INode, int, IReadOnlyList (+6 more)

### Community 189 - "EditorHelpersTests"
Cohesion: 0.11
Nodes (12): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Column, Line, LfText (+4 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "IDisposable"
Cohesion: 0.05
Nodes (37): Exclude, IDisposable, Listener, Listeners, CancellationTokenSource, Dictionary, Fact, IEnumerable (+29 more)

### Community 192 - "ClipboardRetryTests"
Cohesion: 0.13
Nodes (17): FakeTime, CancellationToken, Func, int, Task, TimeProvider, TimeSpan, ClipboardReadResult (+9 more)

### Community 193 - "MainWindow"
Cohesion: 0.05
Nodes (22): CancelEventArgs, DragCompletedEventArgs, GridLength, HistoryPanel, ImageSource, MainWindow, PropertyChangedEventArgs, bool (+14 more)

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
Cohesion: 0.19
Nodes (10): byte, CancellationToken, Fact, Func, IHtmlDocument, InlineData, string, Task (+2 more)

### Community 199 - "SettingsCatalog"
Cohesion: 0.09
Nodes (21): CultureInfo, Func, IReadOnlyList, string, SettingInfo, SettingsCatalog, SettingsGroupInfo, SettingsPageInfo (+13 more)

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

### Community 204 - "RichClipboardTests"
Cohesion: 0.19
Nodes (8): FormattableString, byte, Fact, InlineData, string, Task, Theory, RichClipboardTests

### Community 205 - "ReplaceInFilesViewModelTests"
Cohesion: 0.22
Nodes (11): OnDisk, CancellationToken, Fact, Func, Panel, string, Task, TimeSpan (+3 more)

### Community 206 - "HtmlLivePrintTests"
Cohesion: 0.15
Nodes (18): Title, Title, byte, CancellationToken, DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher (+10 more)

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
Cohesion: 0.09
Nodes (15): ILogger, ILogger, ShellIntegrationStartup, Action, bool, Func, ILogger, object (+7 more)

### Community 211 - ".LoadAsync"
Cohesion: 0.09
Nodes (19): EncodingFitReport, CancellationToken, Fact, InlineData, Task, Theory, DocumentFileBytesTests, CancellationToken (+11 more)

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

### Community 213 - "FolioMcpToolsTests"
Cohesion: 0.15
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
Cohesion: 0.13
Nodes (13): B, double, G, int, IReadOnlyList, R, TabColor, TabColorInfo (+5 more)

### Community 218 - "AccessibilityAuditTests"
Cohesion: 0.17
Nodes (9): Item, AutomationElement, CancellationToken, Id, MenuItem, string, TimeSpan, Window (+1 more)

### Community 219 - "BootstrapperTests"
Cohesion: 0.15
Nodes (11): FakeConfirmation, FakeReporter, FakeRunner, Fact, InlineData, IPayloadSource, string, Theory (+3 more)

### Community 220 - "HistoryPanelViewModelTests"
Cohesion: 0.10
Nodes (20): HistoryVersion, PageEditOutcome, PageReplacement, byte, CancellationToken, DocumentTabViewModel, Fact, FakePage (+12 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "version"
Cohesion: 0.06
Nodes (39): altVersionId, baseVersion, changes, origin, version, description, $ref, $ref (+31 more)

### Community 223 - "WindowsRegistryAccess"
Cohesion: 0.16
Nodes (8): RegistryKey, string, WindowsRegistryAccess, string, ExplorerPreviewRegistrationRegistryTests, Fact, string, WindowsRegistryAccessTests

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.21
Nodes (13): Task, bool, DocumentTabViewModel, Fact, FakeChangeSource, FakeDialogs, FakeTimeProvider, Func (+5 more)

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - ".FetchAsync"
Cohesion: 0.06
Nodes (34): FakeConnectProxy, Lazy, RemoteContentProxies, CancellationToken, Exception, HashSet, HttpClient, HttpRequestMessage (+26 more)

### Community 227 - "TabColorTests"
Cohesion: 0.06
Nodes (21): L, IEnumerable, IReadOnlyList, TabColorRule, TabColorRules, TabColorSource, bool, Dictionary (+13 more)

### Community 228 - ".Serialize"
Cohesion: 0.09
Nodes (18): int, JsonElement, JsonTypeInfo, ReadOnlySpan, UTF8Encoding, PayloadJson, Fact, InlineData (+10 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (17): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+9 more)

### Community 230 - ".Register"
Cohesion: 0.15
Nodes (10): Guid, IReadOnlyList, string, ExplorerPreviewRegistration, ExplorerPreviewResult, Fact, ExplorerPreviewRegistrationTests, IEnumerable (+2 more)

### Community 231 - "WindowViewModel"
Cohesion: 0.03
Nodes (34): Placement, IReadOnlyList, Size, Vector, ITabDropShell, TabDropHandler, bool, Dictionary (+26 more)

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
Nodes (7): Fact, Files, InlineData, Task, Theory, TimeSpan, FindInFilesEngineTests

### Community 236 - "Task"
Cohesion: 0.12
Nodes (18): FakeConnection, FakeConnector, Harness, Pipe, CancellationToken, Channel, Exception, Fact (+10 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.03
Nodes (69): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+61 more)

### Community 239 - ".WaitForTabs"
Cohesion: 0.05
Nodes (46): ConditionBase, Fact, AutomationElement, Fact, MenuItem, string, Task, TimeSpan (+38 more)

### Community 240 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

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
Cohesion: 0.18
Nodes (10): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter, CultureInfo (+2 more)

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - ".EmbedAsync"
Cohesion: 0.12
Nodes (21): DataUrl, Bytes, CancellationToken, GeneratedRegex, IReadOnlyList, long, Problem, Regex (+13 more)

### Community 247 - "ActivityFeedViewModel"
Cohesion: 0.06
Nodes (25): bool, DateTimeOffset, Dictionary, DocumentTabViewModel, int, IReadOnlyList, ITimer, long (+17 more)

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
Cohesion: 0.14
Nodes (9): AutomationPeer, DependencyObject, DependencyProperty, ICommand, MouseButtonEventArgs, WorkspaceTreeView, WorkspaceTreeViewItem, TreeView (+1 more)

### Community 253 - ".Seed"
Cohesion: 0.12
Nodes (11): IShellChangeNotifier, string, PathSettingMigration, PathSettingMigrationOutcome, ShellIntegration, ShellIntegrationResult, ShellIntegrationRun, RecordingNotifier (+3 more)

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.21
Nodes (10): CancellationToken, CancellationToken, Fact, IEnumerable, NotifyCollectionChangedEventArgs, string, Task, WindowViewModel (+2 more)

### Community 255 - "Folio.Core.Workspace"
Cohesion: 0.08
Nodes (9): Folio.App.Wpf.QuickOpen, Folio.ViewModels.Workspace, Folio.Core.Workspace, Folio.ViewModels.QuickOpen, Folio.Core.Tests.Workspace, IOException, RemoteProxyTunnelException, RecycleBinException (+1 more)

### Community 256 - "FolioMcpTools"
Cohesion: 0.16
Nodes (19): IDictionary, JsonWriterOptions, McpServerOptions, Action, CallToolResult, CancellationToken, Exception, Func (+11 more)

### Community 257 - ".TryNormalize"
Cohesion: 0.43
Nodes (3): RecentPath, InlineData, Theory

### Community 258 - "SetupArgumentsTests"
Cohesion: 0.11
Nodes (13): int, IReadOnlyList, StringBuilder, ExitCodes, SetupCommandLine, IReadOnlyList, string, SetupArguments (+5 more)

### Community 259 - "OutlinePanel"
Cohesion: 0.15
Nodes (5): ObservedDocument, outlineKindFor(), combineObservers(), OutlinePanel, readOpen()

### Community 260 - "SelfSaveSuppressor"
Cohesion: 0.08
Nodes (20): DiskHashAtRegistration, Action, DateTimeOffset, Dictionary, Entry, int, IReadOnlyList, Lock (+12 more)

### Community 261 - "0063. Tab, window and app view model semantics"
Cohesion: 0.29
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
Cohesion: 0.09
Nodes (22): Uri, LatexCompiledPdf, Uri, RecordingLauncher, Action, Dictionary, DocumentTabViewModel, Fact (+14 more)

### Community 266 - "InboxViewModelTests"
Cohesion: 0.16
Nodes (12): FakePeer, CancellationToken, Exception, Fact, InlineData, Peer, Sink, Task (+4 more)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - ".EnsureInstalledAsync"
Cohesion: 0.11
Nodes (20): HttpMessageHandler, MemoryStream, Release, Stream, CancellationToken, Fact, HttpRequestMessage, HttpResponseMessage (+12 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.10
Nodes (19): ANIMATED, BASE, docOpen(), emit(), FADE, lineOf(), modelText(), open() (+11 more)

### Community 270 - "MarkdownLinkScanner"
Cohesion: 0.07
Nodes (27): Content, ContentLine, DocumentWork, HtmlEnd, LinkSyntax, Marker, Role, Body (+19 more)

### Community 271 - "ConfirmScreenTests"
Cohesion: 0.12
Nodes (9): Folio.Setup.Tests, IPayloadSource, ConfirmScreen, Fact, InlineData, Theory, ConfirmScreenTests, Stream (+1 more)

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - "FakePage"
Cohesion: 0.06
Nodes (33): B, byte, CancellationToken, double, Func, G, int, IReadOnlyList (+25 more)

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

### Community 287 - "FileChangeMonitor"
Cohesion: 0.05
Nodes (37): Monitor, ValueTask, ValueTask, FileChange, Action, AddInput, CancellationToken, CancellationTokenSource (+29 more)

### Community 288 - "0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file"
Cohesion: 0.29
Nodes (6): 0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file, Alternatives considered, Consequences, Context, Decision, References

### Community 289 - "0052. Settings live reload: directory watcher, debounce, hash guard"
Cohesion: 0.25
Nodes (7): 0052. Settings live reload: directory watcher, debounce, hash guard, Addendum (2026-12-21, folio-yzu.2): what counts as invalid JSON, Alternatives considered, Consequences, Context, Decision, References

### Community 290 - "0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit"
Cohesion: 0.29
Nodes (6): 0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit, Alternatives considered, Consequences, Context, Decision, References

### Community 291 - "0059. Recent path identity: normalized, case-insensitive, no disk access"
Cohesion: 0.29
Nodes (6): 0059. Recent path identity: normalized, case-insensitive, no disk access, Alternatives considered, Consequences, Context, Decision, References

### Community 292 - "0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins"
Cohesion: 0.25
Nodes (7): 0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins, Addendum (2026-12-21, folio-yzu.2): a file that could not be read is never replaced by less, Alternatives considered, Consequences, Context, Decision, References

### Community 293 - "0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry"
Cohesion: 0.29
Nodes (6): 0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry, Alternatives considered, Consequences, Context, Decision, References

### Community 294 - "0062. View model base types: CommunityToolkit.Mvvm 8.4.2"
Cohesion: 0.29
Nodes (6): 0062. View model base types: CommunityToolkit.Mvvm 8.4.2, Alternatives considered, Consequences, Context, Decision, References

### Community 295 - "0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last"
Cohesion: 0.33
Nodes (6): 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last, Alternatives considered, Consequences, Context, Decision, References

### Community 296 - "0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore"
Cohesion: 0.25
Nodes (7): 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore, Alternatives considered, Amendment (folio-5vt): the Settings window, Consequences, Context, Decision, References

### Community 297 - "0082. Turning hot exit off keeps existing buffers until the next clean exit"
Cohesion: 0.33
Nodes (6): 0082. Turning hot exit off keeps existing buffers until the next clean exit, Alternatives considered, Consequences, Context, Decision, References

### Community 298 - "0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core"
Cohesion: 0.29
Nodes (6): 0090. WebView2 app-page hosting: one lazy environment, per-tab lockdown, recovery from Core, Alternatives considered, Consequences, Context, Decision, References

### Community 299 - "0091. Messages to a suspended page: resume first, suspend again after a quiet period"
Cohesion: 0.29
Nodes (6): 0091. Messages to a suspended page: resume first, suspend again after a quiet period, Alternatives considered, Consequences, Context, Decision, References

### Community 300 - "0101. Exit with hot exit: prompt only for unprotected tabs; the last window closing is exit"
Cohesion: 0.33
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

### Community 305 - "0854. Text typed into the page reaches Core, also when opening, closing or saving goes wrong"
Cohesion: 0.08
Nodes (21): 0120. The Monaco model is a view of Core's lines: mixed EOL, versions and non-edit events, Alternatives considered, Consequences, Context, Decision, References, 0132. Every save first flushes the page and checks the LF hash, Consequences (+13 more)

### Community 306 - "0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker"
Cohesion: 0.29
Nodes (6): 0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker, Alternatives considered, Consequences, Context, Decision, References

### Community 307 - "0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host""
Cohesion: 0.29
Nodes (6): 0122. Host edits (doc.applyEdits) come back once as doc.changed with origin "host", Alternatives considered, Consequences, Context, Decision, References

### Community 308 - "RootBuild"
Cohesion: 0.06
Nodes (32): IProgress, RootBuild, bool, CancellationTokenSource, DateTime, DateTimeOffset, Dictionary, Handle (+24 more)

### Community 309 - "0124. Editor page: render-complete signal, themes, settings and read-only"
Cohesion: 0.29
Nodes (6): 0124. Editor page: render-complete signal, themes, settings and read-only, Amendment (folio-72m.26): one `view.state` when a document has opened, Consequences, Context, Decision, References

### Community 310 - "0140. Tab drag: reorder, tear off, move between windows"
Cohesion: 0.25
Nodes (7): 0140. Tab drag: reorder, tear off, move between windows, Addendum 2026-12-21: dropping on a strip that wraps onto several rows (folio-5xd.5), Consequences, Context, Decision, References, Testing (ADR 0072: no real input)

### Community 311 - "0141. A moved tab's old editor hands over its last edits before it is disposed"
Cohesion: 0.29
Nodes (6): 0141. A moved tab's old editor hands over its last edits before it is disposed, Consequences, Context, Decision, References, Tests

### Community 312 - "0165. Command palette in the WPF shell"
Cohesion: 0.29
Nodes (6): 0165. Command palette in the WPF shell, Alternatives considered, Consequences, Context, Decision, References

### Community 313 - "Folio.Core.Documents"
Cohesion: 0.04
Nodes (14): Folio.Core.Tests.Help, Folio.Core.Diagnostics, Folio.ViewModels.Search, Folio.Core.Tests.Session, Folio.ViewModels.Help, Folio.Core.Search, Folio.ViewModels.Tests, Folio.ViewModels.Session (+6 more)

### Community 314 - ".PathsIn"
Cohesion: 0.22
Nodes (6): string, LastRunVersionStore, string, ReleaseNotesFiles, Fact, ReleaseNotesFilesTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.17
Nodes (6): HashSet, WorkspaceFileOperations, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.19
Nodes (9): Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string, Theory (+1 more)

### Community 317 - "NativeMethods"
Cohesion: 0.06
Nodes (22): Options, PaintStruct, byte, char, Guid, int, LibraryImport, MarshalAs (+14 more)

### Community 318 - "BridgeSessionReloadTests"
Cohesion: 0.29
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir, BridgeSessionReloadTests

### Community 319 - "editCommands.ts"
Cohesion: 0.05
Nodes (17): EditCommand, EditPane, TextRange, compareRanges(), CopyData, EditCommandDeps, EditCommands, EditEditorPort (+9 more)

### Community 320 - "0142. Host edits to a suspended editor page: verified with Monaco"
Cohesion: 0.33
Nodes (5): 0142. Host edits to a suspended editor page: verified with Monaco, Consequences, Context, Decision, References

### Community 321 - "ActivityFeedViewModelTests"
Cohesion: 0.25
Nodes (4): Fact, string, Task, ActivityFeedViewModelTests

### Community 322 - "0525. Opening a folder: the window's workspace, or a new window"
Cohesion: 0.13
Nodes (13): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References, 0525. Opening a folder: the window's workspace, or a new window, Addendum (2026-12-18, folio-y2u.8): the workspace folder is restored with the session, Addendum (2026-12-18, folio-y2u.9): recent folders in File > Open Recent and on the jump list (+5 more)

### Community 323 - "PreviewHandlerObject"
Cohesion: 0.05
Nodes (19): Guid, int, PreserveSig, HResult, IClassFactory, IInitializeWithFile, IInitializeWithStream, IObjectWithSite (+11 more)

### Community 324 - "UserControl"
Cohesion: 0.08
Nodes (28): CanClear, CanCompareWithCurrent, CanCompareWithPrevious, CanRestore, HasItems, IsLoading, NoteText, SizeChangeText (+20 more)

### Community 325 - ".Classify"
Cohesion: 0.15
Nodes (10): CoreWebView2WebResourceRequestedEventArgs, Dictionary, long, string, PdfViewHosting, PdfViewRequest, Fact, InlineData (+2 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - ".OpenFolderAsync"
Cohesion: 0.23
Nodes (8): Model, Opened, Task, Fact, Func, string, Task, QuickOpenViewModelTests

### Community 328 - "ResourceDictionary"
Cohesion: 0.05
Nodes (51): (AutomationProperties.AutomationId), DataContext.IsFiltering, IsDimmed, IsSeparated, MatchCountText, Row.Breadcrumb, Row.Description, Row.Glyph (+43 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.17
Nodes (11): A simulated install and first run (`simulatedInstallRoot`, `simulatedFirstRun`, ADR 0731), Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Display check (ADR 0827, folio-8gx.14), Folio.Snap, GPU pin check (ADR 0852, folio-wax), Manifest (version 1), Run (+3 more)

### Community 330 - "IAsyncDisposable"
Cohesion: 0.18
Nodes (15): Cause, IAsyncDisposable, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string (+7 more)

### Community 331 - ".EnumerateCore"
Cohesion: 0.08
Nodes (15): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, CancellationToken, IEnumerable (+7 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.15
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - "src/main.ts"
Cohesion: 0.02
Nodes (77): PAGE_BUILD_ID, ADR-0133, resolveEditPane(), changedPlacesText(), LiveAnnouncer, ADR-0834, applyContentZoom(), applyInterfaceScale() (+69 more)

### Community 335 - "QuietStart"
Cohesion: 0.08
Nodes (17): int, IReadOnlyList, long, Task, TaskCompletionSource, Window, QuietStart, bool (+9 more)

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
Cohesion: 0.09
Nodes (16): JsonDocumentOptions, Exception, JsonNode, ReadOnlySpan, TolerantJson, Action, int, IReadOnlyList (+8 more)

### Community 341 - "PreviewHandlerProcessTests"
Cohesion: 0.13
Nodes (19): Func, Action, DllImport, Guid, Process, StrategyBasedComWrappers, string, TimeSpan (+11 more)

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.12
Nodes (19): FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList, Lock, StringComparison (+11 more)

### Community 343 - ".HasVisibleChild"
Cohesion: 0.08
Nodes (32): IReadOnlyList, JsonElement, Lock, Process, string, TimeSpan, AgentSim, Fact (+24 more)

### Community 344 - "TectonicLogParser"
Cohesion: 0.08
Nodes (20): FileResolver, Dictionary, GeneratedRegex, HashSet, IEnumerable, int, IReadOnlyList, Regex (+12 more)

### Community 345 - "PdfViewChannel"
Cohesion: 0.08
Nodes (20): double, int, IReadOnlyList, JsonElement, PdfFindOperation, PdfPageFailed, PdfPageFindResult, PdfPageMessage (+12 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - "CommandPaletteTests"
Cohesion: 0.10
Nodes (15): CancellationToken, Func, IReadOnlyList, Task, CommandPaletteViewModel, PaletteItem, Action, Fact (+7 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "TestWorkspace"
Cohesion: 0.12
Nodes (19): CheckBox, ProcessEntry32, AutomationElement, CancellationToken, Dictionary, DllImport, Fact, int (+11 more)

### Community 350 - "TabColorDialog"
Cohesion: 0.19
Nodes (6): RadioButton, DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, TabColorDialog

### Community 351 - "DefaultViewModeTests"
Cohesion: 0.19
Nodes (8): DefaultViewMode, OpenViewMode, DocumentTabViewModel, Fact, InlineData, Task, Theory, DefaultViewModeTests

### Community 352 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.05
Nodes (29): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge, Folio.ViewModels.Focus, Folio.Core.Bridge.Protocol, Folio.ViewModels.Tests.Latex, Folio.Core.Tests.Bridge (+21 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "PreviewHandlerUnitTests"
Cohesion: 0.12
Nodes (10): CancellationToken, ReadOnlySpan, PreviewContent, string, PreviewTheme, Fact, InlineData, long (+2 more)

### Community 357 - "0834. Lasting change marks: keep, navigate and count what an outside write changed"
Cohesion: 0.13
Nodes (15): 0834. Lasting change marks: keep, navigate and count what an outside write changed, Accessibility, Addendum 2026-12-17: the page side (folio-d64.2.1, Accepted (revisit)), Addendum: the shell side (folio-d64.2.2), Alternatives considered, Bridge (versioned through `protocol.ts`, regenerated C#, golden files), Consequences, Context (+7 more)

### Community 358 - ".WhenIdleAsync"
Cohesion: 0.18
Nodes (11): CancellationToken, Task, CancellationToken, Fact, Task, TimeSpan, WorkspaceFileIndexTests, Fact (+3 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.31
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionDiffTests

### Community 360 - "ReplaceInFilesViewModel"
Cohesion: 0.07
Nodes (32): bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind, DocumentTabViewModel (+24 more)

### Community 361 - ".FindChild"
Cohesion: 0.11
Nodes (14): IReadOnlyList, Process, ProcessResult, Fact, ShellTests, AutomationElement, CancellationToken, Fact (+6 more)

### Community 362 - "PlaceCalls"
Cohesion: 0.04
Nodes (32): CancellationToken, Exception, Func, int, SafeFileHandle, FileReadResult, IFileSystemAccess, PhysicalFileSystemAccess (+24 more)

### Community 363 - "keyboard.ts"
Cohesion: 0.11
Nodes (22): ForwardedShortcut, buildShortcutTable(), chordOf(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike, MODIFIER_CODES, normalizeChord() (+14 more)

### Community 364 - "GlobPattern"
Cohesion: 0.08
Nodes (18): CharClass, SearchValues, bool, ReadOnlySpan, string, CharClass, GlobPattern, Kind (+10 more)

### Community 365 - "WebViewHostWindow"
Cohesion: 0.06
Nodes (24): HandleRef, HwndHost, bool, CoreWebView2MoveFocusReason, FocusNavigationDirection, HwndSource, int, KeyboardFocusChangedEventArgs (+16 more)

### Community 366 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.08
Nodes (19): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+11 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "properties"
Cohesion: 0.08
Nodes (25): content, displayName, languageId, newLineEol, type, DocGetTextResult, DocOpenPayload, type (+17 more)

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

### Community 375 - ".Build"
Cohesion: 0.28
Nodes (5): Uri, Fact, InlineData, Theory, CfHtmlTests

### Community 376 - "OtherSpellingTests"
Cohesion: 0.08
Nodes (22): DirectoryInfo, Dictionary, FileSystemInfo, Func, HashSet, IReadOnlyDictionary, long, DocumentFileContent (+14 more)

### Community 377 - "HistoryCapture"
Cohesion: 0.09
Nodes (16): HistoryRecordedEventArgs, bool, CancellationToken, DateTimeOffset, Dictionary, ILogger, int, IReadOnlyList (+8 more)

### Community 378 - "UserControl"
Cohesion: 0.05
Nodes (42): CanReplace, CheckedCount, Exclude, Include, IsChecked, IsRegex, IsReplaceVisible, Line (+34 more)

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.09
Nodes (19): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision, 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context (+11 more)

### Community 381 - "SessionStoreKillPointTests"
Cohesion: 0.12
Nodes (23): AsyncLocal, Expect, Scenario, SessionRestoreResult, CancellationToken, Dictionary, InlineData, IReadOnlyDictionary (+15 more)

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - "LatexEngineViewModel"
Cohesion: 0.04
Nodes (44): CancellationToken, HttpClient, ILogger, int, IProgress, string, Task, TimeProvider (+36 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.08
Nodes (28): Gesture, bool, FrozenDictionary, FrozenSet, HashSet, Id, IEnumerable, int (+20 more)

### Community 385 - "UserContentTests"
Cohesion: 0.05
Nodes (35): Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, string, Uri (+27 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.12
Nodes (17): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func, HashSet (+9 more)

### Community 387 - "parse"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 388 - "HistoryStoreRepairTests"
Cohesion: 0.16
Nodes (8): TempDirectory, CancellationToken, DateTimeOffset, Fact, FakeTimeProvider, string, Task, HistoryStoreRepairTests

### Community 389 - ".Normalize"
Cohesion: 0.08
Nodes (24): FolderEntryChangeKind, CancellationToken, DocumentTabViewModel, Fact, FakeWatch, Folder, Func, Handle (+16 more)

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.12
Nodes (11): CancellationToken, Func, int, IReadOnlyList, FuzzyHit, FuzzyMatch, FuzzyMatcher, FuzzyRanking (+3 more)

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.19
Nodes (8): CancellationToken, Fact, FakeTimeProvider, Task, TimeSpan, ValueTask, FileChangeMonitorTests, Rig

### Community 392 - "ChromeCheckTests"
Cohesion: 0.12
Nodes (12): Pixels, double, Fact, int, ChromeCheckTests, double, Height, int (+4 more)

### Community 393 - "DisplaySettingsTests"
Cohesion: 0.09
Nodes (12): double, IReadOnlyList, ZoomLevels, bool, double, EventArgs, Lock, DisplayScale (+4 more)

### Community 394 - ".From"
Cohesion: 0.17
Nodes (10): double, HashSet, Height, Width, PdfPageLayout, PrintPageSize, Fact, InlineData (+2 more)

### Community 395 - "0022. Vega relative data files are read through the bridge, not CORS"
Cohesion: 0.33
Nodes (6): 0022. Vega relative data files are read through the bridge, not CORS, Alternatives considered, Consequences, Context, Decision, References

### Community 396 - "Decision"
Cohesion: 0.17
Nodes (12): 0825. Replace in Files: preview first, byte-exact writes, stale refusal, undo until Folio closes, Addendum 2026-12-21: undo belongs to the latest replace (folio-927.3), Applying, Consequences, Context, Decision, Other behaviour, Preview first, always (+4 more)

### Community 397 - ".ResolveAllowedAsync"
Cohesion: 0.08
Nodes (27): HttpRequestException, SocketsHttpConnectionContext, SocketsHttpHandler, CancellationToken, Func, IPAddress, IReadOnlyCollection, Lock (+19 more)

### Community 398 - "UiLatencyProbe"
Cohesion: 0.06
Nodes (26): AutoResetEvent, Sampler, Stats, DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock (+18 more)

### Community 399 - ".Dispose"
Cohesion: 0.11
Nodes (16): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+8 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.05
Nodes (9): Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.Net, Folio.Core.Export, HtmlViewActivityKind, UserStyleStatus (+1 more)

### Community 401 - ".P"
Cohesion: 0.06
Nodes (27): Fact, PathCaseCallSiteTests, CancellationToken, Fact, FakeTimeProvider, Func, Task, TimeSpan (+19 more)

### Community 402 - "WatchModeTests"
Cohesion: 0.20
Nodes (7): CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, Theory, WatchModeTests

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.04
Nodes (64): JsonConverter, JsonSerializerOptions, Type, Utf8JsonReader, Utf8JsonWriter, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire (+56 more)

### Community 404 - "scripts"
Cohesion: 0.20
Nodes (10): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+2 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.09
Nodes (14): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, DocumentTabViewModel (+6 more)

### Community 406 - "NativeTests"
Cohesion: 0.16
Nodes (9): Exit, ISetupRunner, Fact, Stderr, Stdout, string, TimeSpan, NativeTests (+1 more)

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - "UserControl"
Cohesion: 0.03
Nodes (61): AnswerText, AssumptionText, Because, Body, CancelClearCommand, ClearCommand, ConfirmClearCommand, Connections.IsClaudeSessionsOn (+53 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.03
Nodes (57): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2Find, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, HtmlPreviewView, Action (+49 more)

### Community 410 - "InboxItemViewModel"
Cohesion: 0.04
Nodes (47): CancellationToken, Task, TaskCompletionSource, InboxHostBridge, CancellationToken, Task, IInboxHost, IInboxSessionPeer (+39 more)

### Community 411 - "csv/table.ts"
Cohesion: 0.04
Nodes (56): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+48 more)

### Community 412 - "FrameworkElementAutomationPeer"
Cohesion: 0.10
Nodes (8): FrameworkElementAutomationPeer, AutomationControlType, BannerPeer, AutomationControlType, BarPeer, AutomationControlType, ChoiceGroupAutomationPeer, SettingCardAutomationPeer

### Community 413 - "ModeIconButtonTests"
Cohesion: 0.10
Nodes (16): Buttons, EventArgs, ICommand, ModeToggleButton, Fact, Host, InlineData, string (+8 more)

### Community 414 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 415 - "0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser"
Cohesion: 0.33
Nodes (5): 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser, Alternatives considered, Consequences, Context, Decision

### Community 416 - "patch.ts"
Cohesion: 0.02
Nodes (157): ADR-0302, checkedAttributeValue(), isAllowedAttributeName(), isAllowedTag(), BLOCK_ATTRIBUTE, BLOCK_KINDS, BlockKind, blockKindOf() (+149 more)

### Community 417 - "PaneWindow"
Cohesion: 0.10
Nodes (14): RECT, BitmapSource, Color, Dispatcher, DllImport, Height, int, IntPtr (+6 more)

### Community 418 - "FolderWatchTests"
Cohesion: 0.25
Nodes (6): Fact, Func, InlineData, string, Theory, FolderWatchTests

### Community 419 - "BridgeSessionHistoryViewTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, ValueTask, BridgeSessionHistoryViewTests

### Community 420 - "WpfClipboard"
Cohesion: 0.19
Nodes (10): IReadOnlyList, SemaphoreSlim, string, Task, TimeProvider, RawImage, WpfClipboard, Action (+2 more)

### Community 421 - "FolioCommand"
Cohesion: 0.08
Nodes (14): ICommand, ButtonBase, ToolbarButtonWiring, DelegateCommand, IEnumerable, int, IReadOnlyList, CommandPaletteFilter (+6 more)

### Community 422 - "StaLoop"
Cohesion: 0.08
Nodes (20): Action, ConcurrentDictionary, ConcurrentQueue, Dictionary, IDisposable, ILogger, int, nint (+12 more)

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "changeMarks.ts"
Cohesion: 0.07
Nodes (29): ChangeMarksMode, CHANGE_HIGHLIGHT_MS, changedLineRanges(), lineBreaks(), LineMapping, mapLineThroughEdits(), ADR-0353, ADR-0357 (+21 more)

### Community 425 - "ClipboardDibToPngTests"
Cohesion: 0.28
Nodes (6): BitmapDecoder, BitmapPalette, PixelFormat, BitmapSource, Fact, ClipboardDibToPngTests

### Community 426 - ".WithServerAsync"
Cohesion: 0.14
Nodes (14): Implementation, McpClientOptions, CancellationToken, ILoggerFactory, Stream, string, Task, FolioMcpServer (+6 more)

### Community 427 - "CopyRichTextTests"
Cohesion: 0.13
Nodes (19): Dictionary, int, ReadOnlySpan, string, UTF8Encoding, CfHtml, CfHtmlDocument, CancellationToken (+11 more)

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
Cohesion: 0.20
Nodes (12): SnapElement, AutomationElement, CancellationToken, Func, IEnumerable, int, string, Task (+4 more)

### Community 433 - "AutomationPolicyTests"
Cohesion: 0.19
Nodes (4): Func, string, AutomationLaunchPolicy, AutomationPolicyTests

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.09
Nodes (28): CancellationToken, Task, ReadOnlySpan, string, Uri, UserContentHost, Editor, Fact (+20 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.14
Nodes (16): DocApplyEditsPayload, TextEdit, TextRange, CancellationToken, ConcurrentDictionary, ConcurrentQueue, Dictionary, int (+8 more)

### Community 436 - ".ReadIsolatedAsync"
Cohesion: 0.06
Nodes (25): Action, CancellationToken, CoreWebView2, CoreWebView2ContextMenuItem, Func, IList, JsonElement, string (+17 more)

### Community 437 - "LatexSources"
Cohesion: 0.08
Nodes (17): Func, LatexNamedPath, GeneratedRegex, int, IReadOnlyList, ReadOnlySpan, Regex, string (+9 more)

### Community 438 - "DefaultAppViewModelTests"
Cohesion: 0.22
Nodes (7): FakeQuery, Fact, InlineData, RecordingLauncher, string, Theory, DefaultAppViewModelTests

### Community 439 - "PdfViewTests"
Cohesion: 0.12
Nodes (19): Pdf, IReadOnlyList, Uri, RecordingLauncher, DependencyObject, Editor, Fact, FakeBuilds (+11 more)

### Community 440 - "Performance"
Cohesion: 0.10
Nodes (19): Batches sized by building time (folio-3h5, ADR 0807 second addendum), Budgets and results (Release, all 24 logical processors), Fewer cores (folio-fh3), Host receive path (folio-8gx.10, ADR 0806), How to rerun, Known issues and follow-ups, Machine and build, Memory (private bytes; Folio plus its WebView2 processes) (+11 more)

### Community 441 - "ActivationChokePointTests"
Cohesion: 0.20
Nodes (7): ForegroundGrant, Func, Fact, InlineData, Regex, Theory, ActivationChokePointTests

### Community 442 - ".Create"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, PrintSettingsViewModelTests

### Community 444 - "capture/main.ts"
Cohesion: 0.06
Nodes (42): app, asyncBlocks, marker, pane, ready, stage, ADR-0621, vegaBlocks (+34 more)

### Community 445 - "CrashDiagnosticsTests"
Cohesion: 0.14
Nodes (12): int, string, StringBuilder, UTF8Encoding, CrashReport, CrashReportInfo, Exception, Fact (+4 more)

### Community 446 - "SessionBridgeCodecTests"
Cohesion: 0.13
Nodes (5): ReadOnlySpan, Fact, InlineData, Theory, SessionBridgeCodecTests

### Community 447 - "ShellActivation"
Cohesion: 0.14
Nodes (8): ShowPlan, Action, int, Window, ForegroundGrant, ShellActivation, ShowPlan, WindowPlacementInfo

### Community 448 - ".StartAsync"
Cohesion: 0.04
Nodes (61): Fixture, DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, ContentPolicyTests (+53 more)

### Community 449 - "ExportResources"
Cohesion: 0.15
Nodes (15): Charset, CancellationToken, Css, Dictionary, HashSet, IReadOnlyList, long, string (+7 more)

### Community 450 - "SessionBridgeCodec"
Cohesion: 0.12
Nodes (15): Present, DateTimeOffset, Dictionary, GeneratedRegex, IEnumerable, Name, Regex, UTF8Encoding (+7 more)

### Community 451 - "Win32ClipboardWriter"
Cohesion: 0.19
Nodes (8): int, IReadOnlyList, LibraryImport, MarshalAs, nint, uint, ClipboardBlock, Win32ClipboardWriter

### Community 452 - "Win32ClipboardReader"
Cohesion: 0.15
Nodes (9): RawImage, Func, int, LibraryImport, MarshalAs, uint, Win32ClipboardReader, ClipboardAttempt (+1 more)

### Community 453 - ".Write"
Cohesion: 0.17
Nodes (10): Action, TimeSpan, UTF8Encoding, HtmlExportFile, DllImport, Fact, IntPtr, MarshalAs (+2 more)

### Community 454 - "EditorHostContext"
Cohesion: 0.11
Nodes (17): LatexServices, EditorSettings, HelloResult, ThemeInfo, bool, double, int, object (+9 more)

### Community 455 - "Folio.Core.Ipc"
Cohesion: 0.04
Nodes (27): Folio.Snap.Tests, Folio.Core.Tests.Ipc, Folio.Core.Tests.Mcp, Folio.App.Wpf.SessionBridge, Folio.ViewModels.Connections, Folio.Core.Tests.SessionBridge, Folio.Core.Tests.CommandLine, Folio.Snap (+19 more)

### Community 456 - "FollowModeViewModel"
Cohesion: 0.11
Nodes (13): bool, DateTimeOffset, int, ITimer, string, Task, TimeProvider, TimeSpan (+5 more)

### Community 457 - "NumberField"
Cohesion: 0.12
Nodes (14): ContentControl, DependencyPropertyKey, RoutedCommand, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, ICommand, IEnumerator (+6 more)

### Community 458 - "IShellItem"
Cohesion: 0.13
Nodes (4): IShellItem, bool, string, DeleteSink

### Community 459 - "IFileOperation"
Cohesion: 0.15
Nodes (3): IFileOperationProgressSink, IntPtr, IFileOperation

### Community 460 - ".CopyFixtures"
Cohesion: 0.07
Nodes (26): Console, Log, CancellationToken, ILogger, IProgress, IReadOnlyList, string, Task (+18 more)

### Community 461 - "Task"
Cohesion: 0.08
Nodes (23): FakeAutomation, IAsyncLifetime, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken (+15 more)

### Community 462 - "ReplaceUndoRun"
Cohesion: 0.07
Nodes (31): PlanItem, PlanResult, IReadOnlyList, ReadOnlySpan, ReplaceInFilesApplier, FileFingerprint, FileReplaceOutcome, FileReplaceResult (+23 more)

### Community 463 - "TemplatePartNames"
Cohesion: 0.17
Nodes (8): bool, ButtonBase, DependencyObject, Dictionary, SizeChangedEventArgs, TemplatePartNames, Fact, TemplatePartNamesTests

### Community 464 - "TabColorTests"
Cohesion: 0.08
Nodes (22): Brush, IMultiValueConverter, SolidColorBrush, CultureInfo, Dictionary, Type, TabColorBrushConverter, TabColorBrushes (+14 more)

### Community 465 - "RenderProbe"
Cohesion: 0.10
Nodes (18): BitmapInfoHeader, Centre, Share, ProbeReading, byte, int, IReadOnlyList, LibraryImport (+10 more)

### Community 466 - ".Changed"
Cohesion: 0.09
Nodes (14): Fact, FakeTimeProvider, IEnumerable, InlineData, IReadOnlyList, string, Theory, TimeSpan (+6 more)

### Community 467 - ".RewriteAsync"
Cohesion: 0.23
Nodes (10): Import, Seen, Css, Fact, Func, InlineData, Task, Theory (+2 more)

### Community 468 - ".BuildAsync"
Cohesion: 0.07
Nodes (29): AsSource, Pictured, PictureSize, Rtf, Bytes, CancellationToken, Dictionary, End (+21 more)

### Community 469 - "RequestBlocker"
Cohesion: 0.04
Nodes (32): Action, CancellationTokenSource, CoreWebView2, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs (+24 more)

### Community 470 - "IDefaultAppsLauncher"
Cohesion: 0.12
Nodes (11): Uri, DefaultAppStartup, ShellDefaultAppsLauncher, TestAssociationQuery, TestDefaultAppsLauncher, Uri, IDefaultAppsLauncher, Uri (+3 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.05
Nodes (35): HoldAt, Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList, JsonElement, KeyValuePair (+27 more)

### Community 474 - "CommandLineParserTests"
Cohesion: 0.12
Nodes (3): Fact, string, CommandLineParserTests

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "UserControl"
Cohesion: 0.06
Nodes (35): CanShowChanges, ChangesNote, CountText, FilterText, Follow.Announcement, Follow.IsOn, IsOpenInTab, OpenCommand (+27 more)

### Community 478 - "ExportCss"
Cohesion: 0.25
Nodes (6): End, Func, string, StringBuilder, Task, ExportCss

### Community 479 - "vite.config.ts"
Cohesion: 0.07
Nodes (17): ADR-0304, ADR-0306, ADR-0333, INLINED_IN_PARSER, OutputChunk, ADR-0121, ADR-0133, ADR-0213 (+9 more)

### Community 480 - "FakeTimeProvider"
Cohesion: 0.13
Nodes (15): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests (+7 more)

### Community 481 - "SessionMessage"
Cohesion: 0.05
Nodes (46): Code, ConnectionReads, PipePeer, RecordingSink, bool, CancellationToken, CancellationTokenSource, Channel (+38 more)

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.11
Nodes (13): CoreWebView2, CoreWebView2, Func, double, int, string, ScrollRead, UserContentScripts (+5 more)

### Community 484 - "InterfaceScaling"
Cohesion: 0.21
Nodes (8): DependencyProperty, double, Lock, Window, BaseSize, InterfaceScaling, Fact, InterfaceScaleTests

### Community 486 - "IRegistryAccess"
Cohesion: 0.08
Nodes (16): IRegistryAccess, RegistryData, RegistryValueType, int, string, PathList, UserPath, UserPathChange (+8 more)

### Community 488 - "PrimaryShell"
Cohesion: 0.05
Nodes (30): AutomationHost, InboxToastActivation, LazyToastPresenter, Application, ILogger, string, App, bool (+22 more)

### Community 493 - "TabDragTests"
Cohesion: 0.17
Nodes (7): Size, TabDragAction, TabDragDecision, TabDragTracker, Fact, Vector, TabDragTests

### Community 494 - "InstallLayoutTests"
Cohesion: 0.14
Nodes (9): Func, IReadOnlyList, string, InstallLayout, Fact, InlineData, string, Theory (+1 more)

### Community 495 - "2. Proposed design"
Cohesion: 0.10
Nodes (19): 1.1 Inventory, 1.2 Problems, 1. What is there today, 2.10 New things this proposal adds (all small, all optional to approve separately), 2.1 Layout, 2.2 Pages, groups and order, 2.3 Naming and description rules, 2.4 Controls (+11 more)

### Community 496 - "LogTemplatePrivacyTests"
Cohesion: 0.16
Nodes (9): Lazy, LogPrivacy, Fact, IEnumerable, InlineData, Regex, string, Theory (+1 more)

### Community 498 - "richCopy.test.ts"
Cohesion: 0.02
Nodes (92): RichClipboardBlock, RichClipboardImage, BLOCK_PICTURE_TOKEN, CAPTURE_ATTRIBUTE, clips(), inside(), MAX_PICTURE_BLOCKS, measureBlock() (+84 more)

### Community 499 - "SettingsWindow"
Cohesion: 0.17
Nodes (7): DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TextBox, SettingsWindow

### Community 501 - "ClipboardHolder"
Cohesion: 0.12
Nodes (16): DllImport, Exception, ManualResetEventSlim, MarshalAs, nint, Stopwatch, Thread, TimeSpan (+8 more)

### Community 502 - ".Dispose"
Cohesion: 0.07
Nodes (9): Fact, Task, EditorWebViewTests, Fact, int, Task, MemoryTests, double (+1 more)

### Community 503 - "UpdateOffer"
Cohesion: 0.12
Nodes (18): string, UpdateAvailability, UpdateEnvironment, UpdatePolicy, Action, CancellationToken, IReadOnlyList, Task (+10 more)

### Community 504 - ".GetUtcNow"
Cohesion: 0.14
Nodes (14): CancellationToken, DocumentTabViewModel, Fact, Left, OnlyEncoding, Right, string, Tab (+6 more)

### Community 505 - "FakeDisplay"
Cohesion: 0.12
Nodes (23): DisplayException, DisplayOpenCommand, DisplayOpened, DisplayRenderReport, DisplayScreenshot, DisplayScreenshotCommand, DisplayUnavailableException, RenderProblem (+15 more)

### Community 506 - "WebViewDocumentPrinter"
Cohesion: 0.08
Nodes (30): ILivePrintTarget, CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, long, SemaphoreSlim, Stream (+22 more)

### Community 507 - "Window"
Cohesion: 0.09
Nodes (25): Color, DisplayColor, IsAutomatic, IsFile, IsSelected, Level, Path, Set (+17 more)

### Community 508 - "LatexBuildServiceTests"
Cohesion: 0.16
Nodes (17): Call, IReadOnlyList, ILatexBuild, LatexCompileStatus, CancellationToken, Fact, Func, InlineData (+9 more)

### Community 509 - "FakeConfirmation"
Cohesion: 0.19
Nodes (9): IConfirmation, Answer, ConfirmScreen, IReadOnlyList, FakeConfirmation, Answer, ConfirmScreen, IReadOnlyList (+1 more)

### Community 510 - "HelpMenuTests"
Cohesion: 0.09
Nodes (15): string, FirstRunWelcome, WelcomeInstallInfo, CancellationToken, Fact, InlineData, string, Theory (+7 more)

### Community 511 - "ObservableObject"
Cohesion: 0.14
Nodes (10): ObservableObject, bool, DocumentTabViewModel, int, IReadOnlyList, ObservableCollection, TabColorDialogViewModel, TabColorSegmentViewModel (+2 more)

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

### Community 516 - "ShellSession"
Cohesion: 0.06
Nodes (26): Bound, Dispatcher, Func, ILogger, string, Task, TimeSpan, ShellSession (+18 more)

### Community 517 - "SemanticVersion"
Cohesion: 0.18
Nodes (6): IComparable, IEquatable, GeneratedRegex, Regex, string, SemanticVersion

### Community 518 - "TestUpdateService"
Cohesion: 0.09
Nodes (19): Action, bool, CancellationToken, Func, ILogger, int, string, Task (+11 more)

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "FakeFileSystem"
Cohesion: 0.08
Nodes (9): Action, CancellationToken, DateTime, Dictionary, Exception, Func, long, FakeFile (+1 more)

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
Cohesion: 0.12
Nodes (13): bool, Func, IReadOnlyList, IRelayCommand, string, Task, RecoveryNoticeKind, RecoveryNoticeViewModel (+5 more)

### Community 526 - "AutosaveStatusViewModel"
Cohesion: 0.14
Nodes (11): Detail, Text, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

### Community 527 - "WebViewCaptureView"
Cohesion: 0.07
Nodes (26): Rect, Height, int, IReadOnlyList, uint, Width, CaptureWindowGeometry, ScreenRect (+18 more)

### Community 528 - "ComStream"
Cohesion: 0.22
Nodes (8): CancellationToken, Guid, long, nint, uint, ulong, ComStream, StatStg

### Community 529 - "processor.ts"
Cohesion: 0.11
Nodes (26): markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast(), SerializeOptions (+18 more)

### Community 530 - "HistoryViewKind"
Cohesion: 0.13
Nodes (11): DiffCloseReason, DiffCloseReasonJsonConverter, DiffCloseReasonWire, HistoryViewKind, HistoryViewKindJsonConverter, HistoryViewKindWire, DiffStatePayload, HistoryOpenResult (+3 more)

### Community 531 - "0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports"
Cohesion: 0.29
Nodes (7): 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports, Addendum (2026-12-21, folio-yzu.2): a matcher of our own instead of a translated regular expression, Alternatives considered, Consequences, Context, Decision, References

### Community 532 - "Decision"
Cohesion: 0.12
Nodes (17): 0800. Crash handler: unsaved buffers survive a crash, the next start says so, Amendment 1 (2026-12-12, folio-8gx.12): buffers get their final name only after the session commit, Consequences, Context, Crash flush (`SessionStore.FlushForCrash`), Crash report (`Core/Diagnostics/CrashReport.cs`), Decision, Decision (+9 more)

### Community 533 - "GcPauseRecorder"
Cohesion: 0.13
Nodes (11): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, object, string (+3 more)

### Community 534 - "0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules"
Cohesion: 0.29
Nodes (6): 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules, Alternatives considered, Consequences, Context, Decision, References

### Community 535 - "0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins"
Cohesion: 0.29
Nodes (6): 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins, Alternatives considered, Consequences, Context, Decision, References

### Community 536 - "DefaultAppViewModel"
Cohesion: 0.17
Nodes (7): bool, ILogger, IReadOnlyList, IRelayCommand, string, DefaultAppNoticeState, DefaultAppViewModel

### Community 537 - "Native"
Cohesion: 0.20
Nodes (9): char, Dictionary, int, LibraryImport, MarshalAs, nint, uint, Native (+1 more)

### Community 538 - "EditCommand"
Cohesion: 0.07
Nodes (25): RoutedUICommand, bool, IInputElement, KeyboardFocusChangedEventArgs, WeakReference, WpfTextInputEditing, Control, EditCommand (+17 more)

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

### Community 544 - "WatchModeChromeTests"
Cohesion: 0.38
Nodes (4): Fact, XElement, XNamespace, WatchModeChromeTests

### Community 545 - "TextDocument"
Cohesion: 0.05
Nodes (29): Encoder, DiskComparison, DiskComparisonResult, IReadOnlyList, ReadOnlySpan, DocumentAppend, DiskState, LineEnding (+21 more)

### Community 546 - "TestOutputLogger"
Cohesion: 0.18
Nodes (8): EventId, Exception, Func, IDisposable, ITestOutputHelper, LogLevel, Stopwatch, TestOutputLogger

### Community 547 - "ViewSettingsTests"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, ViewSettingsTests

### Community 548 - "PreviewBlockPicturesTests"
Cohesion: 0.09
Nodes (23): BitmapSource, IReadOnlyList, PreviewBlockPictures, double, Height, int, long, ReadOnlySpan (+15 more)

### Community 549 - "VelopackUpdateService"
Cohesion: 0.12
Nodes (15): Action, bool, CancellationToken, ILogger, Lock, Task, VelopackAsset, VelopackUpdateService (+7 more)

### Community 550 - "EncodingAndLineEndingTests"
Cohesion: 0.13
Nodes (10): Label, Encoding, Id, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task (+2 more)

### Community 551 - "navigate.ts"
Cohesion: 0.17
Nodes (11): outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0406, ADR-0531 (+3 more)

### Community 552 - "outline/extract.ts"
Cohesion: 0.21
Nodes (13): collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings(), markdownHeadings(), MAX_OUTLINE_CHARS (+5 more)

### Community 553 - "BackgroundPrimaryProcess"
Cohesion: 0.18
Nodes (12): ProcessInformation, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, short, uint (+4 more)

### Community 554 - ".Parse"
Cohesion: 0.20
Nodes (8): InlineValue, char, IReadOnlyList, Name, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 555 - "UpdateDownloadTests"
Cohesion: 0.17
Nodes (9): CancellationToken, Action, CancellationToken, Exception, Fact, Task, TaskCompletionSource, GatedDownload (+1 more)

### Community 556 - "RecentStoreOptions"
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

### Community 557 - "LatexPrintExportTests"
Cohesion: 0.13
Nodes (15): Printer, byte, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher (+7 more)

### Community 558 - "UndoReplaceButton"
Cohesion: 0.22
Nodes (9): HasRoot, Replace.CanUndo, Replace.IsPlanning, Replace.UndoText, Replace.UndoToolTip, CancelPlanningButton, OpenFolderButton, UndoReplaceButton (+1 more)

### Community 559 - "sanitize.ts"
Cohesion: 0.06
Nodes (45): addSourcePositions(), ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, CLOBBER_PREFIX, ID_REFERENCES (+37 more)

### Community 560 - "PrintExportTests"
Cohesion: 0.12
Nodes (14): RichCopyAttempt, byte, CancellationToken, DocumentTabViewModel, Fact, FakePage, FakePrinter, InlineData (+6 more)

### Community 561 - "Concept: a two-way link between Folio and Claude sessions"
Cohesion: 0.10
Nodes (21): 10. Connectors, project affiliation, and beyond this machine (from the owner's answers), 11. Findings from the CC-Docket side (2026-12-18, Claude Code 2.1.352), 1. The idea, 2. What is known to be possible (checked 2026-12-18 against Claude Code 2.1.347's plugin API), 3. Shape of the system, 4. How it relates to CC-Docket, 5. The protocol (first sketch), 6. Safety and trust rules (non-negotiable starting points) (+13 more)

### Community 562 - "UninstallCleanupTests"
Cohesion: 0.23
Nodes (7): Action, TimeSpan, UninstallCleanup, UninstallCleanupResult, Dictionary, Fact, UninstallCleanupTests

### Community 563 - "UserControl"
Cohesion: 0.09
Nodes (16): DetailsLabel, DetailsToolTip, HasDetails, RevealError, ShowDetailsCommand, UserControl, VisibleWhen, Detail (+8 more)

### Community 564 - "NativeClipboard"
Cohesion: 0.14
Nodes (13): DependencyObject, DllImport, Fact, IEnumerable, IntPtr, MarshalAs, string, Task (+5 more)

### Community 565 - "ContentZoomTests"
Cohesion: 0.09
Nodes (12): EditorViewState, ViewStatePayload, IReadOnlyDictionary, TabViewState, string, EditorViewStates, DocumentTabViewModel, Fact (+4 more)

### Community 566 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 567 - "IWorkspaceFileSystem"
Cohesion: 0.06
Nodes (19): EnumerationOptions, IEnumerable, IWorkspaceFileSystem, PhysicalWorkspaceFileSystem, WorkspaceEntry, IEnumerable, ListingFileSystem, Action (+11 more)

### Community 568 - "0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable"
Cohesion: 0.25
Nodes (7): 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable, Addendum 2026-12-21 (folio-yzu.5), Alternatives considered, Consequences, Context, Decision, References

### Community 569 - "0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position"
Cohesion: 0.22
Nodes (8): 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position, Addendum (folio-7kw.9, 2026-12-21): reload when a file the page loaded changes on disk, Alternatives considered, Amendment (folio-e6o, 2026-12-19): the place survives a short page and a second reload, Consequences, Context, Decision, References

### Community 570 - "0857. A link in an HTML document asks before it opens the browser or mail program"
Cohesion: 0.12
Nodes (14): 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second, Alternatives considered, Consequences, Context, Decision, References, 0857. A link in an HTML document asks before it opens the browser or mail program, Addendum: the PDF view of LaTeX documents (folio-1e7, owner decision q71, 2026-12-21) (+6 more)

### Community 571 - "Decision"
Cohesion: 0.22
Nodes (9): 0824. Find and Replace in the open document, in every view, Commands, keys and the Edit menu, Consequences, Context, Decision, Monaco, The HTML view, The rendered view's find bar (Markdown, CSV and TSV) (+1 more)

### Community 572 - "ResourceDictionary"
Cohesion: 0.23
Nodes (11): EffectiveColor, ActiveBar, Chrome, ColorStripe, Glyph, Label, ResourceDictionary, SelectedBar (+3 more)

### Community 573 - "BridgeMessageType"
Cohesion: 0.05
Nodes (36): JsonTypeInfo, TimeSpan, BridgeEventType, BridgeMessageType, BridgeRequestType, Action, CancellationToken, IReadOnlyDictionary (+28 more)

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.29
Nodes (6): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Addendum (folio-7kw.8, 2026-12-20): the choice is kept with the session, Consequences, Context, Decision, References

### Community 575 - "ShellDialog"
Cohesion: 0.14
Nodes (13): IReadOnlyList, object, TextBox, TimeSpan, DialogAddress, DialogButton, DialogTextInput, ShellDialog (+5 more)

### Community 576 - "FakeUpdateService"
Cohesion: 0.13
Nodes (16): ExitWrites, Offer, Restart, Action, CancellationToken, DocumentTabViewModel, Fact, Func (+8 more)

### Community 577 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 578 - "Folio.PreviewHandler.Tests.Infrastructure"
Cohesion: 0.09
Nodes (10): Folio.PreviewHandler.Tests.Infrastructure, Folio.PreviewHandler.Tests, DllImport, Lazy, uint, ComSecurity, Dispatcher, Thread (+2 more)

### Community 579 - "history.spec.ts"
Cohesion: 0.15
Nodes (9): liveText(), NEWER, OLDER, open(), openDiff(), request(), ADR-0833, version() (+1 more)

### Community 580 - "0845. Link checker and backlinks across the workspace folder"
Cohesion: 0.06
Nodes (27): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References, 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences (+19 more)

### Community 581 - "0532. view.reveal selects a range: optional endLine and endColumn"
Cohesion: 0.29
Nodes (6): 0532. view.reveal selects a range: optional endLine and endColumn, Alternatives considered, Consequences, Context, Decision, References

### Community 582 - "syntaxMathText.ts"
Cohesion: 0.20
Nodes (14): tokenizeMark(), more(), start(), eventAt(), mathTextConstruct, previous(), resolveMathText(), tokenizeMathText() (+6 more)

### Community 583 - "PreviewSession"
Cohesion: 0.05
Nodes (36): CoreWebView2WebResourceResponse, CoreWebView2Environment, DateTime, HashSet, ILogger, ILoggerFactory, Task, TimeSpan (+28 more)

### Community 584 - "TabColorService"
Cohesion: 0.08
Nodes (19): Func, string, ProjectRoot, ProjectRootKind, ProjectRootResult, Dictionary, IEnumerable, IReadOnlyDictionary (+11 more)

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "PrintSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, PrintSettingsTests

### Community 587 - ".StartAsync"
Cohesion: 0.36
Nodes (6): Live, CancellationToken, Fact, Task, TimeSpan, ChangePipelineIntegrationTests

### Community 588 - "FileAssociations"
Cohesion: 0.23
Nodes (6): IReadOnlyList, string, FileAssociations, FileTypeRegistration, RegistryEntry, FileAssociationSettings

### Community 589 - "IUiDispatcher"
Cohesion: 0.16
Nodes (12): BlockingCollection, IUiDispatcher, DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir (+4 more)

### Community 590 - "LatexSyncTexSessionTests"
Cohesion: 0.13
Nodes (19): Line, Path, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher (+11 more)

### Community 591 - "SystemProxySettings"
Cohesion: 0.07
Nodes (26): IeProxyConfig, IPEndPoint, NetworkStream, Socket, CancellationToken, IEnumerable, int, IPAddress (+18 more)

### Community 592 - "IEditorPageLink"
Cohesion: 0.20
Nodes (8): ReloadOutcome, TextAppend, CancellationToken, FocusRegion, PageRegionsAnswer, Task, TimeSpan, IEditorPageLink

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

### Community 600 - "MenuAccessKeyTests"
Cohesion: 0.27
Nodes (5): Fact, InlineData, Theory, XNamespace, MenuAccessKeyTests

### Community 601 - "Folio.UiTests"
Cohesion: 0.03
Nodes (41): Folio.UiTests, TimeSpan, CopyRichTextTests, TimeSpan, DisplayAwakeFixture, EditorTests, CancellationToken, EncodingStatusTests (+33 more)

### Community 602 - "AutomationCaptureTests"
Cohesion: 0.23
Nodes (7): Int32Rect, NativeRect, BitmapSource, Color, Fact, NativeRect, AutomationCaptureTests

### Community 603 - "BridgeReceiveMemoryTests"
Cohesion: 0.16
Nodes (9): Frames, PayloadChars, Fact, ITestOutputHelper, MethodImpl, string, Task, ValueTask (+1 more)

### Community 604 - "FakeDispatcher"
Cohesion: 0.26
Nodes (6): Action, CountingDispatcher, Action, Lock, Queue, FakeDispatcher

### Community 605 - ".RunIntegrationHook"
Cohesion: 0.20
Nodes (8): AppUserModelId, Installed, Portable, Action, ILogger, VelopackStartup, Task, VelopackApp

### Community 606 - ".ReadAllAsync"
Cohesion: 0.18
Nodes (8): CancellationToken, Fact, int, SeekOrigin, Stream, Task, JsonLineReaderTests, OneByteStream

### Community 607 - "DocumentAppendTests"
Cohesion: 0.13
Nodes (11): ContentPrefix, FileChangeKind, FileContentSnapshot, FilesWatchingChanged, WatchingStateChanged, Encoding, Fact, InlineData (+3 more)

### Community 608 - ".Run"
Cohesion: 0.12
Nodes (19): ExceptionDispatchInfo, FindText, Notifying, AutomationLiveSetting, Fact, HwndSource, ResourceDictionary, string (+11 more)

### Community 609 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.08
Nodes (26): 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats, 5.10 General (+18 more)

### Community 610 - "FakeReporter"
Cohesion: 0.22
Nodes (5): IReporter, ShowDialog, Message, FakeReporter, SilentReporter

### Community 611 - "csvReload.spec.ts"
Cohesion: 0.13
Nodes (10): ANIMATED, FADE, open(), REDUCED, reload(), request(), ADR-0352, ADR-0353 (+2 more)

### Community 612 - "BlockCaptureSurface"
Cohesion: 0.08
Nodes (25): bool, CancellationToken, Func, ILogger, IReadOnlyList, ITimer, Lock, long (+17 more)

### Community 613 - "themes.spec.ts"
Cohesion: 0.05
Nodes (33): ADR-0281, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage (+25 more)

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - "0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view"
Cohesion: 0.29
Nodes (7): 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view, Consequences, Context, Decision, Not verified, References, Tests

### Community 616 - "ProblemsPanelViewModel"
Cohesion: 0.08
Nodes (22): IReadOnlyDictionary, IReadOnlyList, Backlink, LinkIndexLimits, LinkIndexSnapshot, LinkProblem, LinkProblemKind, IAsyncRelayCommand (+14 more)

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.22
Nodes (8): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Amendment (2026-12-11, folio-00c), Amendment 2 (2026-12-11, folio-00c: the remaining stall was one layout pass, not the deliveries), Context, Decision, Measured, References

### Community 618 - ".Choose"
Cohesion: 0.18
Nodes (9): IReadOnlyList, Left, string, TestMonitor, Fact, InlineData, Theory, TestMonitorTests (+1 more)

### Community 619 - "ScreenshotConsent"
Cohesion: 0.11
Nodes (25): CancellationToken, Dictionary, int, IReadOnlyList, ITimer, Lock, long, Queue (+17 more)

### Community 620 - ".Interface_size_150_percent_scales_the_window_live_and_ui_automation_still_finds_the_controls"
Cohesion: 0.13
Nodes (8): JsonNode, TimeSpan, PolledFile, Window, PrintSettingsWindowTests, AutomationElement, Fact, ZoomUiTests

### Community 621 - ".Ask"
Cohesion: 0.08
Nodes (23): Task, Window, ExternalLinkPrompt, Func, Task, ExternalLinkConsent, Task, ExternalLinkChoice (+15 more)

### Community 622 - "WindowsTextScale"
Cohesion: 0.14
Nodes (10): bool, double, Guid, ILogger, LibraryImport, string, UserPreferenceChangedEventArgs, WindowsTextScale (+2 more)

### Community 623 - "Program"
Cohesion: 0.29
Nodes (6): int, IReadOnlyList, string, Task, TimeSpan, Program

### Community 624 - "ChromeGuardTests"
Cohesion: 0.27
Nodes (7): Fact, int, Task, ChromeGuardTests, Action, Func, Task

### Community 625 - "UserControl"
Cohesion: 0.08
Nodes (17): CheckAgainCommand, DontAskAgainCommand, IsOffer, IsWaiting, MakeDefaultCommand, NoticeDetail, NoticeMessage, UserControl (+9 more)

### Community 626 - "ActivityPanelTests"
Cohesion: 0.13
Nodes (11): DependencyObject, Dictionary, Fact, FrameworkElement, InlineData, string, Task, Theory (+3 more)

### Community 627 - "UserControl"
Cohesion: 0.09
Nodes (22): BuildCommand, CancelDownloadCommand, DownloadCommand, Engine.ConsentText, Engine.ProgressFraction, Engine.ProgressText, EngineFailureMessage, HasLinkNotice (+14 more)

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

### Community 634 - "ServedFileWatch"
Cohesion: 0.10
Nodes (18): Action, bool, Dictionary, HashSet, IDisposable, ILogger, int, Lock (+10 more)

### Community 635 - "WinRtToastPlatform"
Cohesion: 0.13
Nodes (13): Action, bool, Dictionary, Guid, int, LibraryImport, nint, Shown (+5 more)

### Community 636 - "InboxPanelTests"
Cohesion: 0.14
Nodes (10): IInboxSessionSink, CancellationToken, DateTimeOffset, Exception, Fact, Peer, Sink, Task (+2 more)

### Community 637 - ".Dispose"
Cohesion: 0.10
Nodes (4): CancellationToken, string, ProblemsPanelWindowTests, ValueTask

### Community 638 - ".RunAsync"
Cohesion: 0.24
Nodes (11): Action, CancellationToken, Task, ExternalProcessExit, ExternalProcessRunner, ExternalProcessStart, IExternalProcessRunner, StreamReader (+3 more)

### Community 639 - "PdfText"
Cohesion: 0.12
Nodes (13): CMap, HasColour, Dictionary, GeneratedRegex, Height, int, IReadOnlyList, Regex (+5 more)

### Community 640 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 641 - "IClipboard"
Cohesion: 0.18
Nodes (8): Task, TimeSpan, ClipboardImage, ClipboardRichText, ClipboardUnavailableException, IClipboard, IOException, FakeClipboard

### Community 642 - "6. Bridge v1 protocol"
Cohesion: 0.15
Nodes (13): 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613, 0849), 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622), 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734), 6.1 Transport, 6.2 Envelope, 6.3 Versioning and compatibility, 6.4 Origin checks (both ends), 6.5 Size limits and chunking (+5 more)

### Community 643 - "fragment.ts"
Cohesion: 0.36
Nodes (7): findFragmentHeading(), FragmentRevealDeps, FragmentTarget, matchFragment(), revealFragment(), ADR-0284, doc

### Community 644 - "DefaultAppBannerTests"
Cohesion: 0.20
Nodes (7): DependencyObject, Dictionary, Fact, FrameworkElement, string, DefaultAppBannerTests, OtherApp

### Community 645 - ".Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects"
Cohesion: 0.12
Nodes (13): PngServer, bool, CoreWebView2Settings, AppPageLockdown, CancellationTokenSource, Fact, int, IPAddress (+5 more)

### Community 646 - ".Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again"
Cohesion: 0.16
Nodes (9): Rectangle, Fact, int, Window, SettingsWindowPlacementTests, LibraryImport, nint, Window (+1 more)

### Community 647 - "Task"
Cohesion: 0.16
Nodes (6): Action, IReadOnlyList, Task, InlineDispatcher, NoDialogs, NullClipboard

### Community 648 - "ActivityPanel"
Cohesion: 0.12
Nodes (11): AutomationControlType, AutomationPeer, DependencyObject, DependencyPropertyChangedEventArgs, DispatcherTimer, KeyEventArgs, MouseButtonEventArgs, string (+3 more)

### Community 649 - "UpdateDownloadViewModel"
Cohesion: 0.12
Nodes (9): GatedDownload, bool, CancellationTokenSource, int, IRelayCommand, UpdateDownloadState, UpdateDownloadViewModel, WindowViewModel (+1 more)

### Community 650 - "0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view"
Cohesion: 0.25
Nodes (8): 0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view, Amendment 2026-12-16 (2): waiting for the layout, not only the viewer (folio-l3a), Amendment 2026-12-16: waiting for the PDF viewer, Consequences, Context, Decision, Not verified (revisit triggers), References

### Community 651 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 652 - "DisplayEndpoint"
Cohesion: 0.12
Nodes (14): CancellationToken, IReadOnlyList, Task, TimeSpan, DisplayViewMode, DisplayWire, IDisplayHandler, RenderWaitOutcome (+6 more)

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
Cohesion: 0.14
Nodes (6): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string, FindInFilesPanel

### Community 657 - "UserControl"
Cohesion: 0.15
Nodes (12): CancelCommand, IsDownloading, IsFinished, Percent, PercentText, ShowsProgress, Progress, UserControl (+4 more)

### Community 658 - "VisibleWhen"
Cohesion: 0.07
Nodes (28): DataContext.Window.IsActivityPanelOpen, DataContext.Window.IsInboxPanelOpen, DataContext.Window.IsProblemsPanelOpen, DataContext.Window.ShowsWorkspaceTree, HistoryPanel, HistoryPanelWidth, IsOpen, Window.ActivityFeed (+20 more)

### Community 659 - "UpdateFeed"
Cohesion: 0.18
Nodes (9): GeneratedRegex, Regex, string, Uri, UpdateFeed, Fact, InlineData, Theory (+1 more)

### Community 660 - "OwnedWindowCaptureTests"
Cohesion: 0.21
Nodes (7): double, Fact, Func, int, string, Task, OwnedWindowCaptureTests

### Community 661 - "Folio.Cli.Tests.csproj"
Cohesion: 0.18
Nodes (8): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 662 - "RemoteResourceProxyTests"
Cohesion: 0.12
Nodes (16): IReadOnlySet, TimeSpan, RemoteProxyOptions, Fact, Func, IPAddress, IReadOnlyList, ITimer (+8 more)

### Community 663 - "OutsideChangeUndoTests"
Cohesion: 0.16
Nodes (10): SaveOutcome, DateTime, OutsideChangeUndo, DocumentTabViewModel, Fact, FakeDialogs, string, Task (+2 more)

### Community 664 - "DisplayProtocol"
Cohesion: 0.31
Nodes (6): int, string, TimeSpan, DisplayProtocol, ErrorCodes, MessageTypes

### Community 665 - "0816. Framework images are paged in off the UI thread after startup"
Cohesion: 0.25
Nodes (7): 0816. Framework images are paged in off the UI thread after startup, Alternatives considered, Consequences, Context, Decision, Diagnostics, References

### Community 666 - "ResultsTree"
Cohesion: 0.33
Nodes (6): Files, Replace.IsActive, Replace.PreviewFiles, PreviewTree, ResultsTree, WorkspaceTreeView

### Community 667 - ".Attach"
Cohesion: 0.14
Nodes (14): DocumentTabViewModel, Task, IContentPolicyTarget, IDocumentLinkOpener, DocumentTabViewModel, From, Path, RecordingOpener (+6 more)

### Community 668 - "0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB"
Cohesion: 0.40
Nodes (4): 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB, Consequences, Context, Decision

### Community 669 - "PageList"
Cohesion: 0.40
Nodes (6): Pages, SelectedPage, PageList, PagePicker, ListBox, ComboBox

### Community 670 - "Releasing Folio"
Cohesion: 0.14
Nodes (14): 1. What a release is, 2. Building a package locally, 3. Versioning, 4. Publishing a release (owner), 5. What users see, 6. Rolling back, 7. Code signing, 8.1 Manual checks for the Welcome, file associations and `folio` on PATH (folio-4x5.2, folio-4x5.3, folio-4x5.12) (+6 more)

### Community 671 - "0623. Copy as Rich Text of HTML documents: the host reads the isolated view's selection with a fixed script and cleans it itself"
Cohesion: 0.11
Nodes (16): 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text, Alternatives rejected, Consequences, Context, Decision, Not verified, 0623. Copy as Rich Text of HTML documents: the host reads the isolated view's selection with a fixed script and cleans it itself, Addendum (2026-12-21, folio-yzu.2): the depth of a selection is set by Folio (+8 more)

### Community 672 - "changeMarks.spec.ts"
Cohesion: 0.15
Nodes (11): BASE, emit(), lengthOf(), lineOf(), open(), replaceLine(), replaceParagraph(), request() (+3 more)

### Community 673 - "IpcChannel"
Cohesion: 0.10
Nodes (23): ClientPid, Request, Action, CancellationToken, CancellationTokenSource, ConcurrentDictionary, Exception, int (+15 more)

### Community 674 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.25
Nodes (7): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Addendum 2026-12-21 (folio-yzu.5), Amendment 2026-12-10 (folio-53e), Amendment 2026-12-12 (folio-64r), Consequences, Context, Decision

### Community 675 - ".Build"
Cohesion: 0.22
Nodes (6): DockPanel, UIElement, Border, TextBox, ToggleButton, IsolatedFindBar

### Community 676 - ".RunAsync"
Cohesion: 0.06
Nodes (45): Action, bool, byte, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2Environment, CoreWebView2NavigationCompletedEventArgs (+37 more)

### Community 677 - "Contributing to Folio"
Cohesion: 0.25
Nodes (8): Before you write code, Conduct, Contributing to Folio, Licensing of contributions, Pull request checklist, Run the checks, The rules for a pull request, Ways to help

### Community 678 - "DocumentLoadThreadPoolTests"
Cohesion: 0.27
Nodes (7): CancellationToken, Fact, Func, int, Task, TimeSpan, DocumentLoadThreadPoolTests

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.13
Nodes (13): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified, 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Addendum 2026-12-21 (folio-yzu.5): the type must fit the element, Alternatives considered (+5 more)

### Community 680 - "ConsoleAndDialogReporter"
Cohesion: 0.47
Nodes (3): bool, ConsoleAndDialogReporter, TextWriter

### Community 681 - "FileChangeMonitorDependencyWatcher"
Cohesion: 0.08
Nodes (20): Action, Dictionary, IDisposable, ILogger, object, string, Task, FileChangeMonitorDependencyWatcher (+12 more)

### Community 682 - "Folio user guide"
Cohesion: 0.09
Nodes (23): Accessibility, Activity and Follow, AI agents (MCP), Broken links and backlinks, Change marks, Diff view, Edit menu, Export, print and copy (+15 more)

### Community 683 - "TabColorStoreOptions"
Cohesion: 0.50
Nodes (4): Action, Exception, TimeSpan, TabColorStoreOptions

### Community 684 - "SidePanelLayoutPlannerTests"
Cohesion: 0.12
Nodes (16): Folio.ViewModels.Layout, Folio.ViewModels.Tests.Layout, Dictionary, double, IEnumerable, IReadOnlyList, SidePanelKind, SidePanelLayoutPlanner (+8 more)

### Community 685 - ".IsLight"
Cohesion: 0.24
Nodes (6): string, ExportedTheme, Fact, InlineData, Theory, ExportedThemeTests

### Community 686 - "Folio 0.9.7 beta"
Cohesion: 0.29
Nodes (6): Changed, Fixed, Folio 0.9.7 beta, Good to know, Install, New

### Community 687 - ".Two_agent_writes_are_listed_compared_and_the_opened_version_restored_as_an_unsaved_change"
Cohesion: 0.24
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, HistoryPanelUiTests

### Community 688 - "LinkIndex"
Cohesion: 0.08
Nodes (18): DocumentState, bool, CancellationToken, CancellationTokenSource, DateTime, Dictionary, HashSet, int (+10 more)

### Community 689 - "Folio"
Cohesion: 0.12
Nodes (17): Build from source, Command line, Documentation, Download, Folio, How this was built, Keyboard shortcuts, Known limits (+9 more)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.06
Nodes (36): Built, Built, Built, Built, Built, Built, Decisions, Decisions (+28 more)

### Community 692 - "EditCommandTests"
Cohesion: 0.13
Nodes (16): EditView, EditorEditState, App, CancellationToken, DocumentTabViewModel, Fact, FakePage, FindPane (+8 more)

### Community 694 - "Folio.Core.Paths"
Cohesion: 0.03
Nodes (35): Folio.PreviewHandler, Folio.ViewModels.TabColors, Folio.Core.Tests.TabColors, Folio.Core.Tests.Diagnostics, Folio.App.Wpf.Updates, Folio.App.Wpf.TabColors, Folio.Core.Paths, Folio.Core.TabColors (+27 more)

### Community 695 - "PathPolicy"
Cohesion: 0.27
Nodes (5): StringComparer, StringComparison, PathPolicy, InlineData, Theory

### Community 696 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 697 - ".NewIdentity"
Cohesion: 0.09
Nodes (18): ConnectedPair, PipeSecurity, Func, NamedPipeServerStream, SecurityIdentifier, CancellationToken, Fact, NamedPipeClientStream (+10 more)

### Community 698 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 699 - "LinkScannerBoundsTests"
Cohesion: 0.09
Nodes (21): HtmlParserOptions, CancellationToken, int, HtmlLinkScanner, int, IReadOnlyCollection, IReadOnlyList, Lazy (+13 more)

### Community 700 - "WindowsAssociationQuery"
Cohesion: 0.31
Nodes (4): int, LibraryImport, uint, WindowsAssociationQuery

### Community 701 - "0712. MCP tool schemas and error shapes"
Cohesion: 0.40
Nodes (4): 0712. MCP tool schemas and error shapes, Consequences, Context, Decision

### Community 702 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 703 - "Folio.Core.Settings"
Cohesion: 0.04
Nodes (19): Folio.ViewModels.Settings, Folio.ViewModels.Display, Folio.ViewModels.Integration, Folio.App.Wpf.Settings, Folio.App.Wpf.Display, Folio.ViewModels.Autosave, Folio.Core.Tests.Integration, Folio.Core.Settings (+11 more)

### Community 704 - "urlPolicy.ts"
Cohesion: 0.08
Nodes (39): ExportImage, decodeFragment(), DROPPED_ELEMENTS, IMAGE_TOKEN, isInertReference(), isPageAttribute(), isSvg(), PAGE_ATTRIBUTES (+31 more)

### Community 705 - "CommandTests"
Cohesion: 0.14
Nodes (4): Fact, string, Task, CommandTests

### Community 706 - "M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)"
Cohesion: 0.03
Nodes (58): Accessibility pass (folio-8gx.2), Automatic reload test (folio-efz), Clipboard busy (folio-9om), Clipboard writes without a freeze (folio-264), Code signing preparation (folio-uuf), Concurrent waiting launches test: pipe connects held the thread pool (folio-n1f), Crash handler (folio-8gx.3), Dark PDF page colour (folio-eat) (+50 more)

### Community 707 - ".SaveAsync"
Cohesion: 0.24
Nodes (7): CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, Theory, SaveOverNewerVersionTests

### Community 708 - "Program"
Cohesion: 0.33
Nodes (4): Folio.Cli.TestEditor, LibraryImport, string, Program

### Community 709 - "SessionCoordinatorTests"
Cohesion: 0.18
Nodes (6): CancellationToken, Fact, Guid, IReadOnlyList, Task, SessionCoordinatorTests

### Community 710 - "0721. Associations and the PATH entry point into `current\`, Velopack's stable location"
Cohesion: 0.29
Nodes (6): 0721. Associations and the PATH entry point into `current\`, Velopack's stable location, Alternatives considered, Consequences, Context, Decision, References

### Community 711 - "pdfView.spec.ts"
Cohesion: 0.16
Nodes (12): ASSETS, DIST, installChannel(), openRevision(), openViewer(), Posted, send(), Served (+4 more)

### Community 712 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 713 - "Built-in MCP server (folio-8mi)"
Cohesion: 0.33
Nodes (6): Built, Built-in MCP server (folio-8mi), Decisions, Deferred, Known issues, Results (worktree agent run; the orchestrator has not re-run them)

### Community 714 - "UserControl"
Cohesion: 0.06
Nodes (35): Backlink.SourceRelativePath, Backlinks, BacklinksHeader, BacklinksSummary, Context, FragmentText, IsNote, LineText (+27 more)

### Community 715 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 716 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.05
Nodes (33): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Amendment (2026-12-11, folio-8gx.7): one choke point for activation, Amendment (2026-12-11, folio-cat), Consequences, Context, Decision, References (+25 more)

### Community 717 - "WatchModeCommandTests"
Cohesion: 0.31
Nodes (5): Fact, InlineData, Task, Theory, WatchModeCommandTests

### Community 718 - "UserControl"
Cohesion: 0.10
Nodes (12): string, LatexBuildBar, AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, BarPeer (+4 more)

### Community 719 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 720 - "0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH"
Cohesion: 0.22
Nodes (8): 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH, Addendum (2026-12-21, folio-yzu.2): quotes in PATH, and a length limit, Alternatives considered, Amendment (2026-12-11, folio-4x5.12, owner decision q15), Consequences, Context, Decision, References

### Community 721 - ".Parse"
Cohesion: 0.31
Nodes (5): Descriptors, IEnumerable, IReadOnlyList, Url, ExportSrcSet

### Community 722 - "0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings"
Cohesion: 0.22
Nodes (8): 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings, Alternatives considered, Amendment (2026-12-20, owner decision): no Welcome window; a first-run notice and Getting Started, Consequences, Context, Decision, Platforms, References

### Community 724 - "Folio.Snap.csproj"
Cohesion: 0.20
Nodes (8): net10.0-windows, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk, net10.0-windows, FlaUI.Core, FlaUI.UIA3, Microsoft.NET.Sdk

### Community 725 - "Folio.Architecture.Tests.csproj"
Cohesion: 0.40
Nodes (4): net10.0, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 726 - "0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside"
Cohesion: 0.29
Nodes (6): 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside, Alternatives considered, Consequences, Context, Decision, References

### Community 727 - "AtomicWriter"
Cohesion: 0.13
Nodes (17): CancellationToken, Exception, FileStream, int, ReadOnlySpan, AtomicWriter, ReadOnlyMemory, EncodedDocument (+9 more)

### Community 728 - "0702. Update checks: on request, opt-in at startup, never in test or automation runs"
Cohesion: 0.33
Nodes (6): 0702. Update checks: on request, opt-in at startup, never in test or automation runs, Alternatives considered, Consequences, Context, Decision, References

### Community 729 - "0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper"
Cohesion: 0.29
Nodes (6): 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper, Alternatives considered, Consequences, Context, Decision, References

### Community 730 - "ExternalChangeService"
Cohesion: 0.05
Nodes (39): ChangeEvent, ChannelReader, Func, IDisposable, IFileChangeSource, IFolderChangeSource, Action, bool (+31 more)

### Community 731 - "PrintSettleTests"
Cohesion: 0.12
Nodes (16): Elements, DateTimeOffset, Height, JsonElement, long, TimeSpan, Width, PrintReadiness (+8 more)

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
Cohesion: 0.04
Nodes (45): Background primary never takes focus (folio-cat), Built, Built, Built, Built, Built, Built, Built (+37 more)

### Community 741 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 742 - "M9 Local history  (status: in progress; sections below are per task)"
Cohesion: 0.02
Nodes (91): Activity feed model and follow-mode guards (folio-d64.3.1), Activity panel, follow wiring, UI test and screenshots (folio-d64.3.2, folio-d64.3.3), App.Wpf test hang on CI: hang dumps and bounded waits (folio-04g, ADR 0843), Change marks in the page (folio-d64.2.1), Change marks in the shell (folio-d64.2.2), Claude session bridge: protocol, `folio bridge` relay and `inbox` capability (folio-ltg.1, ADR 0840 Proposed (revisit)), Document loads no longer hold the file across thread-pool waits (folio-jj3), Early-mounted blocks of a cancelled first render stay counted (folio-as6, ADR 0807 third addendum) (+83 more)

### Community 743 - "AnyType"
Cohesion: 0.25
Nodes (5): IReadOnlyDictionary, IEnumerable, IEnumerator, KeyValuePair, AnyType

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
Cohesion: 0.29
Nodes (6): net10.0-windows, FlaUI.Core, FlaUI.UIA3, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 749 - "LinkIndexTests"
Cohesion: 0.20
Nodes (11): File, Task, FolderEntryChange, Target, CancellationToken, Fact, Kind, Line (+3 more)

### Community 750 - ".Harness"
Cohesion: 0.12
Nodes (12): Action, Func, LaunchFailure, Action, Fact, InlineData, Message, Run (+4 more)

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

### Community 757 - "Folio.App.Wpf.Tests.csproj"
Cohesion: 0.13
Nodes (13): CommunityToolkit.Mvvm, Velopack, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0-windows (+5 more)

### Community 758 - "enum"
Cohesion: 0.22
Nodes (9): acceptHunk, eolChange, reload, replaceInFiles, revert, description, enum, type (+1 more)

### Community 759 - "0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation"
Cohesion: 0.40
Nodes (4): 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation, Alternatives considered, Consequences, Decision

### Community 760 - "0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore"
Cohesion: 0.40
Nodes (4): 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore, Consequences, Context, Decision

### Community 761 - "FolioApp"
Cohesion: 0.10
Nodes (17): AutomationElement, ControlType, Func, int, string, StringBuilder, TimeSpan, UIA3Automation (+9 more)

### Community 762 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 763 - "NarrowSearchBox"
Cohesion: 0.67
Nodes (4): SearchText, NarrowSearchBox, SearchBox, TextBox

### Community 764 - "ProblemsPanel"
Cohesion: 0.10
Nodes (12): AutomationControlType, PanePeer, AutomationControlType, PanePeer, AutomationControlType, AutomationPeer, KeyEventArgs, MouseButtonEventArgs (+4 more)

### Community 765 - "WorkspaceTreeTests"
Cohesion: 0.25
Nodes (5): AutomationElement, CancellationToken, Func, TimeSpan, WorkspaceTreeTests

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
Cohesion: 0.17
Nodes (9): net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2 (+1 more)

### Community 771 - "IpcMessages.cs"
Cohesion: 0.07
Nodes (32): JsonSerializerContext, BridgeJsonContext, JsonElement, AutomationCapturedPayload, AutomationDialogPayload, AutomationEmptyPayload, AutomationRenderedPayload, AutomationWindowOpenedPayload (+24 more)

### Community 772 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 773 - ".Register"
Cohesion: 0.25
Nodes (6): Dispatcher, ILogger, MethodImpl, string, TestCrashCommands, FolioCommand

### Community 774 - "0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user"
Cohesion: 0.11
Nodes (17): 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user, Alternatives considered, Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity, Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme, Consequences, Context, Decision, Decision (+9 more)

### Community 775 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 776 - ".Scan"
Cohesion: 0.10
Nodes (14): SlugCase, Dictionary, GeneratedRegex, Regex, string, HeadingSlugger, CancellationToken, CancellationToken (+6 more)

### Community 777 - "WorkspaceListingFailureTests"
Cohesion: 0.22
Nodes (11): CancellationToken, Dictionary, Exception, Fact, IEnumerable, Lock, string, Task (+3 more)

### Community 778 - "DocumentTabControl"
Cohesion: 0.10
Nodes (13): ContextMenuEventArgs, MouseEventArgs, bool, DependencyObject, DependencyProperty, double, ICommand, KeyEventArgs (+5 more)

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
Cohesion: 0.06
Nodes (32): Outcome, CancellationToken, FileStream, Task, TimeProvider, TimeSpan, CacheFileLock, CancellationToken (+24 more)

### Community 791 - "0833. Local history: a version of a document each time it changes, kept in Folio's data folder"
Cohesion: 0.09
Nodes (22): 0833. Local history: a version of a document each time it changes, kept in Folio's data folder, Addendum (2026-12-16, folio-d64.1.1): store locking, record/collect ordering, and details of the store, Addendum (2026-12-16, folio-d64.1.2): capture points, the queue and its backpressure, maintenance cadence, Addendum (2026-12-16, folio-d64.1.4): the History panel, restore, settings, Addendum (2026-12-17, folio-d64.1.6): existing blobs are checked before they are trusted; unknown index lines are kept, Addendum (2026-12-18, folio-a0n.2): files that usually hold secrets are never recorded, Addendum 2026-12-21 (folio-yzu.4): history limits are written when the field is left, Addendum 2026-12-21 (folio-yzu.4): Restore reads a version as the preview does (+14 more)

### Community 792 - "Header"
Cohesion: 0.67
Nodes (3): Header, NavPane, DockPanel

### Community 793 - ".Evaluate"
Cohesion: 0.16
Nodes (10): Folio.GpuPin, PinEntry, Fact, string, GpuPinGuardTests, string, GpuPinDecision, GpuPinGuard (+2 more)

### Community 794 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 795 - "UserControl"
Cohesion: 0.18
Nodes (10): AutomationName, CanJump, DiagnosticsSummary, IsError, Location, Summary, UserControl, Detail (+2 more)

### Community 796 - "HtmlDocumentExportTests"
Cohesion: 0.14
Nodes (13): CancellationToken, Task, AssembledHtmlDocument, byte, DocumentTabViewModel, Fact, InlineData, SaveFileRequest (+5 more)

### Community 797 - "definitions"
Cohesion: 0.05
Nodes (38): crlf, dark, editor, highContrast, lf, light, none, preview (+30 more)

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
Cohesion: 0.40
Nodes (5): 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host, Alternatives rejected, Consequences, Context, Decision

### Community 802 - "0807. Large preview patches run in time slices; a first render shows its top while the rest is built"
Cohesion: 0.20
Nodes (9): 0807. Large preview patches run in time slices; a first render shows its top while the rest is built, Addendum (folio-3h5, 2026-12-18): batches sized by building time, Addendum (folio-3h5 second pass, 2026-12-18): the worker answer in parts; fonts used once before the first render; content-visibility rejected, Addendum (folio-3h5 third pass, 2026-12-19): which animation-frame callback forced the layout; the last slice reads no layout, Addendum (folio-as6, 2026-12-18): a cancelled first render no longer holds back the next one, Addendum (folio-kwn, 2026-12-17): the frame that ends a long first render, Consequences, Context (+1 more)

### Community 803 - "Folio 0.9.5 beta"
Cohesion: 0.50
Nodes (3): Fixed, Folio 0.9.5 beta, Install

### Community 804 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 805 - ".MigrateLegacyWatchMode"
Cohesion: 0.14
Nodes (12): InlineData, MemberData, string, Task, Theory, TheoryData, MalformedJsonFilesTests, Fact (+4 more)

### Community 806 - ".Show"
Cohesion: 0.27
Nodes (7): DependencyObject, Fact, Host, Task, Window, WorkspaceTreeViewTests, Tree

### Community 807 - "FolioWindowScale"
Cohesion: 0.31
Nodes (4): LibraryImport, UnmanagedCallersOnly, FolioWindowScale, Search

### Community 808 - "Region"
Cohesion: 0.14
Nodes (8): Border, AutomationControlType, AutomationPeer, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, Region, RegionAutomationPeer

### Community 809 - "Changelog"
Cohesion: 0.04
Nodes (51): [0.9.0] - 2026-12-12, [0.9.10] - 2026-12-17, [0.9.11] - 2026-12-18, [0.9.12] - 2026-12-20, [0.9.13] - 2026-12-21, [0.9.14] - 2026-12-21, [0.9.15] - 2026-12-21, [0.9.1] - 2026-12-13 (+43 more)

### Community 811 - "DataItemPeer"
Cohesion: 0.22
Nodes (5): IInvokeProvider, KeyEventArgs, PatternInterface, DataItemPeer, TreeViewDataItemAutomationPeer

### Community 813 - "LatexProblemList"
Cohesion: 0.13
Nodes (10): ListBox, ListBoxAutomationPeer, ListBoxItemAutomationPeer, AutomationPeer, Func, ItemAutomationPeer, PatternInterface, ItemPeer (+2 more)

### Community 814 - "FolioSettings"
Cohesion: 0.12
Nodes (24): IReadOnlyList, double, int, long, AutosaveSettings, ConnectionSettings, DisplaySettings, EditorSettings (+16 more)

### Community 815 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.15
Nodes (9): IEnumerable, IReadOnlyCollection, IReadOnlyList, KeyValuePair, BackgroundPrimaryLaunch, Fact, InlineData, Theory (+1 more)

### Community 816 - "ITaskbarAttention"
Cohesion: 0.11
Nodes (10): Owner, ITaskbarAttention, int, Lock, Owner, TaskbarAttentionCoordinator, FakeAttention, Fact (+2 more)

### Community 817 - "BridgeRecords.g.cs"
Cohesion: 0.04
Nodes (53): IReadOnlyDictionary, IReadOnlyList, ClipboardCaptureDonePayload, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload, ClipboardRichSelectionResult, CommandInvokePayload (+45 more)

### Community 818 - "KnownFolders"
Cohesion: 0.39
Nodes (4): Guid, LibraryImport, SupportedOSPlatform, KnownFolders

### Community 819 - "DefaultAppsTests"
Cohesion: 0.21
Nodes (6): Dictionary, Fact, string, SupportedOSPlatform, DefaultAppsTests, FakeAssociationQuery

### Community 820 - ".Each_named_bar_is_in_the_automation_tree"
Cohesion: 0.36
Nodes (5): DependencyObject, FrameworkElement, InlineData, Theory, LatexChromeTests

### Community 821 - "InboxToastTests"
Cohesion: 0.14
Nodes (9): int, string, ToastXml, bool, Exception, ILogger, WindowsToastPresenter, Fact (+1 more)

### Community 822 - "HelpDocumentsTests"
Cohesion: 0.14
Nodes (12): string, HelpDocument, HelpDocuments, Func, string, Task, HelpViewer, Fact (+4 more)

### Community 823 - "ChangeMarksChromeTests"
Cohesion: 0.29
Nodes (5): Fact, XDocument, XElement, XNamespace, ChangeMarksChromeTests

### Community 824 - "Button"
Cohesion: 0.22
Nodes (9): CanPreviewReplace, Replace.CanApply, Replace.TotalsText, ApplyReplaceButton, CancelPreviewButton, CloseButton, DoneButton, PreviewReplaceButton (+1 more)

### Community 825 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 826 - ".ParsePayload"
Cohesion: 0.19
Nodes (13): CancellationToken, IReadOnlyList, JsonTypeInfo, Task, TimeSpan, DisplayClient, DisplayTab, CancellationToken (+5 more)

### Community 827 - "Velopack packaging (folio-4x5.1)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred (each item: what, why, Beads id), Known issues, Results (worktree agent run; the orchestrator has not re-run them), Velopack packaging (folio-4x5.1)

### Community 828 - "SummaryList"
Cohesion: 0.67
Nodes (3): Replace.Summary, SummaryList, ListBox

### Community 829 - ".WithBytes"
Cohesion: 0.06
Nodes (29): IReadOnlyList, HistoryExclusionPattern, HistoryExclusions, HistorySettings, ILoggerFactory, DependencyObject, Dictionary, Fact (+21 more)

### Community 830 - "Folio.Core.Watching"
Cohesion: 0.04
Nodes (19): Folio.Core.Links, Folio.Core.Tests.Changes, Folio.Core.Tests.IO, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Tests.Latex, Folio.Core.Latex, Folio.Core.Tests.Links (+11 more)

### Community 831 - "SessionJson"
Cohesion: 0.14
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, ReadOnlySpan, string, WatchMode, SessionJson, int (+1 more)

### Community 833 - "WorkspaceFileIndex"
Cohesion: 0.10
Nodes (17): int, IReadOnlyList, long, WorkspaceDefaults, WorkspaceEnumerationOptions, bool, CancellationTokenSource, DateTime (+9 more)

### Community 834 - "FakeFeedHost"
Cohesion: 0.22
Nodes (6): Dictionary, DocumentTabViewModel, HashSet, int, TaskCompletionSource, FakeFeedHost

### Community 835 - "0826. Update download progress: a bar under the menu, with Cancel"
Cohesion: 0.29
Nodes (6): 0826. Update download progress: a bar under the menu, with Cancel, Alternatives considered, Consequences, Context, Decision, References

### Community 836 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.50
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 837 - "ChoiceGroupPanel"
Cohesion: 0.18
Nodes (7): AutomationPeer, ChoiceGroupPanel, SettingText, SettingTextAutomationPeer, TextBlock, TextBlockAutomationPeer, WrapPanel

### Community 838 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 839 - "IpcException"
Cohesion: 0.11
Nodes (20): Exception, DocumentEncodingException, AutomationConnectionRefusedException, AutomationException, AutomationUnavailableException, InboxUnavailableException, SessionRefusedException, InstanceUnavailableException (+12 more)

### Community 840 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 841 - "0131. BridgeSession: how Core and the editor page stay in step"
Cohesion: 0.29
Nodes (6): 0131. BridgeSession: how Core and the editor page stay in step, Amendment (folio-72m.24, folio-72m.26): the view state round trip, Amendment (folio-a8y): `view.state` names where a smooth scroll ends, Consequences, Context, Decision

### Community 842 - "Folio 0.9.0 beta"
Cohesion: 0.40
Nodes (4): Folio 0.9.0 beta, Install, Known limits, What's in it

### Community 843 - "0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported"
Cohesion: 0.22
Nodes (8): 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported, Alternatives rejected, Amendment (folio-264, 2026-12-12): writes go through Win32 with the same bounded retry, Consequences, Context, Decision, Measured: what blocks an open (2026-12-12, Windows 11, probe in a scratch process), Not verified

### Community 844 - "0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback"
Cohesion: 0.29
Nodes (7): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Amendment 2026-12-10 (folio-53e), Consequences, Context, Decision, References

### Community 845 - "0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism"
Cohesion: 0.29
Nodes (7): 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 846 - "0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot"
Cohesion: 0.07
Nodes (24): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Amendment (folio-72m.24): restore-notice shots, Consequences (+16 more)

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
Cohesion: 0.11
Nodes (19): 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source, Alternatives rejected, Alternatives rejected, Alternatives rejected, Amendment: pictures of drawn, visible blocks (folio-u6y.6, 2026-12-18, Accepted (revisit)), Consequences, Consequences, Consequences (+11 more)

### Community 853 - "ActivityFeedUiTests"
Cohesion: 0.22
Nodes (6): AutomationElement, CancellationToken, Func, TimeSpan, Window, ActivityFeedUiTests

### Community 854 - "Progress"
Cohesion: 0.06
Nodes (32): Blockers, Built, Built, Built, Built, Built, Decisions, Decisions (ADR links, owner decisions) (+24 more)

### Community 855 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 858 - "0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks"
Cohesion: 0.33
Nodes (6): 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks, Alternatives considered, Consequences, Context, Decision, References

### Community 859 - ".Locate"
Cohesion: 0.15
Nodes (11): End, IReadOnlyList, Rect, Start, TabInsertion, TabInsertionGeometry, Fact, InlineData (+3 more)

### Community 861 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.20
Nodes (10): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Amendment 2026-12-12 (folio-64r), Amendment 2026-12-16 (folio-s67), Amendment 2026-12-17 (folio-jj3), Consequences, Context, Decision (+2 more)

### Community 862 - "Zoom and interface size (folio-4x5.16)"
Cohesion: 0.40
Nodes (5): Built, Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests, Zoom and interface size (folio-4x5.16)

### Community 863 - "HtmlSelectionCleanerTests"
Cohesion: 0.16
Nodes (8): byte, Fact, InlineData, string, Task, Theory, Uri, HtmlSelectionCleanerTests

### Community 864 - "0703. Updates are applied only after the exit flow; never at startup, never a forced restart"
Cohesion: 0.33
Nodes (6): 0703. Updates are applied only after the exit flow; never at startup, never a forced restart, Alternatives considered, Consequences, Context, Decision, References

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
Cohesion: 0.36
Nodes (4): Fact, InlineData, Theory, ChangeMarksSettingsTests

### Community 872 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

### Community 873 - "enum"
Cohesion: 0.29
Nodes (7): fade, untilCleared, untilNextWrite, description, enum, type, ChangeMarksMode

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

### Community 879 - "LoopbackHttpServer"
Cohesion: 0.19
Nodes (8): Head, Body, CancellationTokenSource, Func, Task, TcpClient, TcpListener, LoopbackHttpServer

### Community 880 - "0346. Deleted files: a 3 s grace window, renamed away is deleted"
Cohesion: 0.40
Nodes (4): 0346. Deleted files: a 3 s grace window, renamed away is deleted, Consequences, Context, Decision

### Community 881 - "0347. A reload never discards input: applied in the page first, taken into Core from the echo"
Cohesion: 0.50
Nodes (4): 0347. A reload never discards input: applied in the page first, taken into Core from the echo, Consequences, Context, Decision

### Community 882 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.29
Nodes (6): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Addendum 2026-12-21 (folio-yzu.5): addresses, Folio's own folders, and a check, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 883 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 884 - "enum"
Cohesion: 0.14
Nodes (15): copy, cut, host, paste, redo, selectAll, undo, user (+7 more)

### Community 885 - "0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel"
Cohesion: 0.33
Nodes (5): 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel, Consequences, Context, Decision, References

### Community 887 - "0601. HTML export images: page tokens, embedded by the host under the preview's own rules"
Cohesion: 0.33
Nodes (5): 0601. HTML export images: page tokens, embedded by the host under the preview's own rules, Consequences, Context, Decision, Not verified

### Community 889 - "0819. Folio on winget"
Cohesion: 0.33
Nodes (5): 0819. Folio on winget, Consequences, Context, Decision, Findings (2026-12-12)

### Community 891 - "DisplayProtocolTests"
Cohesion: 0.17
Nodes (8): CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory, ValueTask, DisplayProtocolTests

### Community 893 - "Host"
Cohesion: 0.27
Nodes (4): Func, IDisposable, IReadOnlyList, Host

### Community 894 - "0801. Performance budgets for v1 and how they are measured"
Cohesion: 0.40
Nodes (4): 0801. Performance budgets for v1 and how they are measured, Consequences, Context, Decision

### Community 895 - "Folio 0.9.2 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.2 beta, Install, New

### Community 896 - ".Map"
Cohesion: 0.20
Nodes (7): int, IReadOnlyList, string, JumpListMapper, IEnumerable, StringBuilder, WindowsCommandLine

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
Cohesion: 0.50
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 902 - "StatusInboxButton"
Cohesion: 0.11
Nodes (19): EncodingDisplay, IsZoomed, LineEndingDisplay, WatchModeAccessibleName, WatchModeDescription, WatchModeLabel, Window.App.InboxNotifications.AccessibleText, Window.App.InboxNotifications.BadgeText (+11 more)

### Community 903 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 904 - "ILatexBuildService"
Cohesion: 0.11
Nodes (11): ILatexBuildService, FakeBuild, ValueTask, FakeBuilds, Shell, FakeBuild, ValueTask, FakeBuilds (+3 more)

### Community 905 - "UserControl"
Cohesion: 0.08
Nodes (27): AddCommand, AddName, EditName, HelpText, ListName, MaxLength, NewError, NewHelp (+19 more)

### Community 906 - "Problems"
Cohesion: 0.20
Nodes (7): INotifyPropertyChanged, ObservableCollection, Problems, Notifying, bool, IReadOnlyList, Node

### Community 907 - "0713. Render report: a `render.report` bridge request read from the preview DOM"
Cohesion: 0.40
Nodes (4): 0713. Render report: a `render.report` bridge request read from the preview DOM, Consequences, Context, Decision

### Community 908 - "ChangeMarkCommandTests"
Cohesion: 0.43
Nodes (3): Fact, Task, ChangeMarkCommandTests

### Community 909 - "HtmlCopyRichTextTests"
Cohesion: 0.15
Nodes (15): FakeSelection, byte, CancellationToken, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, FakeDispatcher (+7 more)

### Community 910 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 911 - "0016. Files that do not round-trip open read-only"
Cohesion: 0.33
Nodes (6): 0016. Files that do not round-trip open read-only, Alternatives considered, Consequences, Context, Decision, References

### Community 912 - "0026. Persistence: settings roaming, state and caches local, one override for tests"
Cohesion: 0.33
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

### Community 916 - "0340. File change monitor: watcher, coalescer, probe, events"
Cohesion: 0.14
Nodes (14): 0340. File change monitor: watcher, coalescer, probe, events, Amendment 2026-12-10 (folio-53e): a read can make another program's atomic save fail, Amendment 2026-12-18 (folio-dhs): a failed stat is not a missing file, Amendment 2026-12-18 (folio-fk3): the workspace tree's lister follows the same rule, Amendment 2026-12-18 (folio-pfn): a folder that cannot be listed is unknown, not empty, Amendment 2026-12-19 (folio-a0n.5): the engine hashes what the probe read, Amendment 2026-12-21 (folio-5xd.3): one loop per drive or share, Amendment 2026-12-21 (folio-yzu.4): one failure does not end live updates (+6 more)

### Community 917 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 919 - "0838. Per-tab watch mode: Static, Monitored or Live"
Cohesion: 0.20
Nodes (10): 0838. Per-tab watch mode: Static, Monitored or Live, Addendum 2026-12-19: write the new key once (owner decision q59, folio-q81.4), Addendum 2026-12-20: the legacy read is gone (owner decision q59, folio-q81.3, 0.9.13), Addendum 2026-12-21: a tab that cannot be watched says so (folio-yzu.4), Addendum 2026-12-21: the check before a save is for every mode (ADR 0853, folio-yzu.1), Consequences, Context, Decided (orchestrator) (+2 more)

### Community 921 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.50
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 922 - "LiveAnnounce"
Cohesion: 0.14
Nodes (14): InlineCollection, Action, AutomationLiveSetting, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, RoutedEventArgs, StringBuilder (+6 more)

### Community 923 - ".Parse"
Cohesion: 0.15
Nodes (12): Fact, InlineData, MemberData, Theory, TheoryData, TimeSpan, GlobPatternTests, Fact (+4 more)

### Community 924 - "0810. A launch that cannot reach or become the primary says why when nobody can see stderr"
Cohesion: 0.40
Nodes (4): 0810. A launch that cannot reach or become the primary says why when nobody can see stderr, Consequences, Context, Decision

### Community 925 - ".MoveRegionFocusAsync"
Cohesion: 0.22
Nodes (6): DependencyObject, Task, CancellationToken, PageRegionsAnswer, Task, RegionFocusRequest

### Community 926 - "0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts"
Cohesion: 0.22
Nodes (9): 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts, Addendum 2026-12-21 (folio-5xd.1): changes during a compile, Addendum 2026-12-21 (folio-5xd.2): files a document names before they exist, Addendum 2026-12-21 (folio-yzu.5): paths named in a document, and work off the UI thread, Alternatives considered, Consequences, Context, Decision (+1 more)

### Community 927 - "InboxNotifications"
Cohesion: 0.12
Nodes (8): bool, Dictionary, Func, HashSet, int, NotifyCollectionChangedEventArgs, PropertyChangedEventArgs, InboxNotifications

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

### Community 941 - "UserControl"
Cohesion: 0.08
Nodes (18): AllowSessionCommand, AlwaysAllowCommand, UserControl, AnnouncementText, VisibleWhen, DenyCommand, DetailText, ErrorText (+10 more)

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

### Community 948 - "folio on PATH (folio-4x5.3)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, folio on PATH (folio-4x5.3), Known issues, Package (version `0.0.1-local.20261211061700`, with the launcher)

### Community 949 - "0611. Print the export document in a hidden, locked-down WebView2"
Cohesion: 0.40
Nodes (5): 0611. Print the export document in a hidden, locked-down WebView2, Consequences, Context, Decision, Not verified

### Community 950 - "0805. The HTML view's live reload pauses above the preview limit"
Cohesion: 0.40
Nodes (4): 0805. The HTML view's live reload pauses above the preview limit, Consequences, Context, Decision

### Community 951 - "0829. Old LaTeX build folders are pruned at startup"
Cohesion: 0.40
Nodes (5): 0829. Old LaTeX build folders are pruned at startup, Alternatives considered, Consequences, Context, Decision

### Community 952 - "Folio 0.9.11 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.11 beta, Install, New

### Community 953 - ".NewWindow"
Cohesion: 0.15
Nodes (13): Selected, AppViewModel, string, WorkspaceTreeCommands, Fact, FrameworkElement, InlineData, MainWindow (+5 more)

### Community 954 - ".Encode"
Cohesion: 0.17
Nodes (11): BitmapSource, Color, IReadOnlyList, EncodedScreenshot, ScreenshotPart, TabScreenshot, BitmapSource, Color (+3 more)

### Community 955 - "Folio 0.9.9 beta"
Cohesion: 0.40
Nodes (4): Fixed, Folio 0.9.9 beta, Install, New

### Community 956 - "0180. The Windows read-only attribute is file state, shown from the first paint"
Cohesion: 0.40
Nodes (5): 0180. The Windows read-only attribute is file state, shown from the first paint, Consequences, Context, Decision, References

### Community 957 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 958 - ".From"
Cohesion: 0.15
Nodes (10): IEnumerable, int, IReadOnlyList, Uri, ExternalLink, ExternalLinkSites, Fact, InlineData (+2 more)

### Community 959 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.50
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 960 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

### Community 961 - "0282. When a task checkbox is clickable, and how it behaves"
Cohesion: 0.50
Nodes (3): 0282. When a task checkbox is clickable, and how it behaves, Consequence, Decision

### Community 962 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 963 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 964 - "0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes"
Cohesion: 0.40
Nodes (5): 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes, Alternatives considered, Consequences, Context, Decision

### Community 965 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.40
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 966 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 967 - "0828. The .tex file-association toggle returns"
Cohesion: 0.50
Nodes (4): 0828. The .tex file-association toggle returns, Consequences, Context, Decision

### Community 968 - "0508. The folders Find in Files skips stay a constant for now (no settings key)"
Cohesion: 0.33
Nodes (6): 0508. The folders Find in Files skips stay a constant for now (no settings key), Addendum (folio-y2u.12, 2026-12-20): now a setting, Consequences, Context, Decision, References

### Community 969 - "0804. HTML files above the preview limit open in the raw view"
Cohesion: 0.40
Nodes (4): 0804. HTML files above the preview limit open in the raw view, Consequences, Context, Decision

### Community 970 - "0806. The host reads chunked page payloads as UTF-8 without pooled buffers"
Cohesion: 0.40
Nodes (4): 0806. The host reads chunked page payloads as UTF-8 without pooled buffers, Consequences, Context, Decision

### Community 971 - "PdfView"
Cohesion: 0.17
Nodes (6): HostMessage, PdfPosition, PdfTheme, pageBoxes(), PdfView, openRevision()

### Community 972 - "TextSearcher"
Cohesion: 0.13
Nodes (15): Preview, SearchMatch, LineMap, ReadOnlySpan, bool, CancellationToken, int, LineMap (+7 more)

### Community 973 - ".Only_the_selected_tab_shows_the_accent_bar"
Cohesion: 0.50
Nodes (3): Fact, ResourceDictionary, TabStyleTests

### Community 974 - "BridgeSessionOpenFailureTests"
Cohesion: 0.28
Nodes (9): CancellationToken, DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir (+1 more)

### Community 975 - "0222. Status bar: word count, render status and clickable items"
Cohesion: 0.50
Nodes (3): 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision

### Community 976 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 978 - "0323. Snapshots neutralize charts with relative data (temporary)"
Cohesion: 0.50
Nodes (3): 0323. Snapshots neutralize charts with relative data (temporary), Context, Decision

### Community 979 - "0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting"
Cohesion: 0.50
Nodes (3): 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting, Decision, Not decided here

### Community 980 - "0510. Host edits converge on the page and rebase past a racing keystroke"
Cohesion: 0.50
Nodes (4): 0510. Host edits converge on the page and rebase past a racing keystroke, Consequences, Context, Decision

### Community 981 - "0523. Live tree updates: one folder watch per workspace, routed by root"
Cohesion: 0.15
Nodes (13): 0523. Live tree updates: one folder watch per workspace, routed by root, Addendum 2026-12-18 (folio-844): the skipped folder itself is an entry, Addendum 2026-12-18 (folio-y2u.10): live updates inside an expanded skipped folder, Context, Context, Context, Decision, Decision (+5 more)

### Community 982 - "0839. Text and config file associations"
Cohesion: 0.50
Nodes (4): 0839. Text and config file associations, Consequences, Context, Decision

### Community 983 - "nodes.ts"
Cohesion: 0.09
Nodes (21): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+13 more)

### Community 984 - ".ReadAllBytes"
Cohesion: 0.14
Nodes (9): FileSnapshot, CancellationToken, FileShare, SafeFileHandle, Task, SharedFile, Fact, Task (+1 more)

### Community 985 - "Folio 0.9.10 beta"
Cohesion: 0.50
Nodes (3): Folio 0.9.10 beta, Install, New

### Community 987 - "HtmlServedFilesTests"
Cohesion: 0.25
Nodes (9): FakeFolderWatcher, DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, Task, TempDir (+1 more)

### Community 988 - "properties"
Cohesion: 0.08
Nodes (24): canRedo, canUndo, hasSelection, pane, readOnly, type, description, type (+16 more)

### Community 989 - "SessionEndHandler"
Cohesion: 0.18
Nodes (12): SessionEndingCancelEventArgs, bool, nint, Task, TimeSpan, SessionEndHandler, Fact, Func (+4 more)

### Community 990 - "HtmlSelectionCleaner"
Cohesion: 0.17
Nodes (11): RichClipboardImage, Dictionary, GeneratedRegex, HashSet, IElement, INode, int, Regex (+3 more)

### Community 991 - "BridgeSessionEditTests"
Cohesion: 0.24
Nodes (9): DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, InlineData, Task, TempDir, Theory (+1 more)

### Community 992 - "ProblemsPanelViewModelTests"
Cohesion: 0.32
Nodes (5): DocumentTabViewModel, Fact, Task, FakeProblemsHost, ProblemsPanelViewModelTests

### Community 993 - "viewer.ts"
Cohesion: 0.15
Nodes (19): clamp01(), clampPosition(), PageBox, readPosition(), samePosition(), scrollTarget(), TOP, ADR-0203 (+11 more)

### Community 994 - "ListSyncTests"
Cohesion: 0.19
Nodes (10): Changes, NotifyCollectionChangedAction, Row, Fact, InlineData, ListSyncKey, ObservableCollection, Theory (+2 more)

### Community 995 - "Writer"
Cohesion: 0.20
Nodes (8): Context, ListDefinition, IElement, INode, IReadOnlyList, StringBuilder, Context, Writer

### Community 997 - "TaskbarAttention"
Cohesion: 0.14
Nodes (9): FlashWindowInfo, Func, nint, TaskbarAttention, Action, Fact, Task, InlineDispatcher (+1 more)

### Community 998 - "ProblemsPanelTests"
Cohesion: 0.12
Nodes (11): LinksSection, DependencyObject, Fact, FrameworkElement, InlineData, string, Task, Theory (+3 more)

### Community 999 - ".Fit"
Cohesion: 0.19
Nodes (9): Height, int, long, Width, ScreenshotLimits, Fact, InlineData, Theory (+1 more)

### Community 1000 - ".Create"
Cohesion: 0.20
Nodes (5): int, string, ReplacePreviewWindow, Fact, ReplacePreviewWindowTests

### Community 1001 - "focusRegions.ts"
Cohesion: 0.16
Nodes (15): PageRegion, FIND_COMMANDS, focusRegion(), forwardedArgs(), PAGE_REGION_ORDER, REGION_COMMANDS, regionOf(), regionsAnswer() (+7 more)

### Community 1002 - "MenuStructureTests"
Cohesion: 0.15
Nodes (10): DependencyObject, Fact, GeneratedRegex, InlineData, Regex, string, Theory, XElement (+2 more)

### Community 1003 - "BlockPicture"
Cohesion: 0.15
Nodes (15): Blocks, ContentWidth, BlockPicture, BlockPictureRequest, CancellationToken, IReadOnlyList, Task, IBlockRenderSurface (+7 more)

### Community 1004 - "outlinePanel.ts"
Cohesion: 0.13
Nodes (16): ADR-0861, OutlineEntry, OutlineKind, OutlineResult, fillRow(), Heading, headingOf(), matchHeadings() (+8 more)

### Community 1005 - "PdfExportFileTests"
Cohesion: 0.16
Nodes (10): byte, PdfExportFile, byte, DllImport, Fact, InlineData, IntPtr, string (+2 more)

### Community 1006 - ".ConnectAsync"
Cohesion: 0.23
Nodes (10): bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream, Task, TimeSpan (+2 more)

### Community 1007 - "ListsKeepTheirPlaceTests"
Cohesion: 0.18
Nodes (11): DependencyObject, Fact, FrameworkElement, Func, IEnumerable, ListBox, ListBoxItem, string (+3 more)

### Community 1008 - "SkippedFolderEntryTests"
Cohesion: 0.31
Nodes (6): Action, Fact, InlineData, string, Theory, SkippedFolderEntryTests

### Community 1009 - "Task"
Cohesion: 0.20
Nodes (8): CancellationToken, Fact, InlineData, Task, Theory, TimeSpan, CloseDrainTests, Page

### Community 1010 - ".FocusRegionNow"
Cohesion: 0.14
Nodes (7): EventArgs, EventArgs, UIElement, EventArgs, FrameworkElement, IEnumerable, FocusRegion

### Community 1011 - "InboxToast"
Cohesion: 0.14
Nodes (10): bool, Func, LazyToastPresenter, Func, IInboxToastPresenter, InboxToast, EventHandler, FakePresenter (+2 more)

### Community 1012 - "ThemeService"
Cohesion: 0.16
Nodes (9): bool, ILogger, string, UserPreferenceChangedEventArgs, ThemeService, IThemeService, ThemeVariant, FixedTheme (+1 more)

### Community 1013 - ".DecideSessionEnd"
Cohesion: 0.18
Nodes (11): TimeSpan, SessionEndDecision, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, Theory (+3 more)

### Community 1014 - "latex.ts"
Cohesion: 0.19
Nodes (19): bracketEnd(), commentAndVerbatimRanges(), DEF_LIKE, definitionRanges(), DEFINITIONS, groupEnd(), isLetter(), LatexHeading (+11 more)

### Community 1015 - "HeldStream"
Cohesion: 0.13
Nodes (11): byte, CancellationToken, Fact, int, Memory, SeekOrigin, Task, TaskCompletionSource (+3 more)

### Community 1016 - "ScreenshotPermissionBar"
Cohesion: 0.12
Nodes (13): AllowCommand, UserControl, AnnouncementText, DenyCommand, DetailText, Heading, QueueText, TimeoutText (+5 more)

### Community 1017 - "InboxSessionStatusTests"
Cohesion: 0.25
Nodes (8): FixedClock, CancellationToken, DateTimeOffset, Fact, Task, FixedClock, InboxSessionStatusTests, NullPeer

### Community 1018 - "StringListEditorViewModel"
Cohesion: 0.16
Nodes (9): Func, IRelayCommand, ObservableCollection, ReadOnlyObservableCollection, RelayCommand, string, StringListEditorSpec, StringListEditorViewModel (+1 more)

### Community 1019 - "LiveTextGuardTests"
Cohesion: 0.22
Nodes (7): Fact, IEnumerable, string, XElement, XNamespace, LiveTextGuardTests, XAttribute

### Community 1020 - "TimeProvider"
Cohesion: 0.14
Nodes (12): CancellationToken, TimeSpan, FakeTime, DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime (+4 more)

### Community 1021 - "SaveGuardTests"
Cohesion: 0.28
Nodes (6): CancellationToken, Fact, InlineData, Task, Theory, SaveGuardTests

### Community 1022 - "ChildrenWatchTests"
Cohesion: 0.33
Nodes (3): Fact, string, ChildrenWatchTests

### Community 1023 - "Folio.App.Wpf.Notifications"
Cohesion: 0.13
Nodes (8): Folio.App.Wpf.Notifications, ToastAvailability, PreserveSig, IAgileObject, IToastActivatedEventHandler, ToastActivatedHandler, InlineData, Theory

### Community 1024 - "TabStripTarget"
Cohesion: 0.15
Nodes (10): DpiScale, Vector, NoOtherStrips, TabDragCompletedEventArgs, ITabStripLocator, TabStripTarget, FakeLocator, LiveLocator (+2 more)

### Community 1025 - "FollowEndTests"
Cohesion: 0.27
Nodes (6): DocumentTabViewModel, Fact, InlineData, Task, Theory, FollowEndTests

### Community 1026 - "ClipboardText"
Cohesion: 0.29
Nodes (5): Func, LibraryImport, MarshalAs, uint, ClipboardText

### Community 1027 - ".GetFileInformationByHandle"
Cohesion: 0.16
Nodes (11): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+3 more)

### Community 1028 - "FakePlatform"
Cohesion: 0.14
Nodes (7): ShownToast, Action, IToastPlatform, ToastPlatformException, ToastSetting, FakePlatform, ShownToast

### Community 1029 - ".WriteSessionAsync"
Cohesion: 0.34
Nodes (6): Edited, Buffer, CancellationToken, Fact, Task, SessionStoreUnreadBufferTests

### Community 1030 - "NameOnDisk"
Cohesion: 0.19
Nodes (9): FindData, char, int, LibraryImport, MarshalAs, SupportedOSPlatform, uint, FindData (+1 more)

### Community 1031 - ".Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing"
Cohesion: 0.28
Nodes (3): FrameworkElement, Host, Rect

### Community 1032 - "DefaultAppTests"
Cohesion: 0.39
Nodes (4): AutomationElement, Fact, Window, DefaultAppTests

### Community 1033 - "InboxPanel"
Cohesion: 0.16
Nodes (8): AutomationControlType, AutomationPeer, DependencyObject, IEnumerable, KeyEventArgs, string, InboxPanel, PanePeer

### Community 1034 - ".Post"
Cohesion: 0.17
Nodes (8): bool, HashSet, ILogger, IReadOnlyCollection, NotifyCollectionChangedEventArgs, Pending, WaitTracker, EventArgs

### Community 1035 - ".Flush"
Cohesion: 0.27
Nodes (5): Fact, FileStream, string, Task, UnreadableStoreFilesTests

### Community 1036 - "reveal.test.ts"
Cohesion: 0.15
Nodes (6): REVEAL_HIGHLIGHT_MS, FakeEventBus, FakeViewer, Handler, pageView(), ADR-0848

### Community 1037 - "EncodingFixtureTests"
Cohesion: 0.18
Nodes (9): Dictionary, Fact, JsonElement, Lazy, MemberData, Task, Theory, TheoryData (+1 more)

### Community 1038 - "DocumentFolderFilesTests"
Cohesion: 0.23
Nodes (6): byte, Fact, InlineData, string, Theory, DocumentFolderFilesTests

### Community 1039 - "FakeFolderWatcher"
Cohesion: 0.17
Nodes (8): Action, Callback, Dictionary, Folder, IDisposable, TaskCompletionSource, FakeFolderWatcher, Handle

### Community 1040 - "UiaAudit"
Cohesion: 0.20
Nodes (9): Report, AutomationElement, ControlType, HashSet, IEnumerable, int, string, Report (+1 more)

### Community 1041 - "ListFocusKeeper"
Cohesion: 0.14
Nodes (10): Action, bool, Func, IInputElement, KeyboardFocusChangedEventArgs, ListBox, ListBoxItem, NotifyCollectionChangedEventArgs (+2 more)

### Community 1042 - ".A_click_goes_through_the_UI_thread_into_the_launch_path_and_stops_after_dispose"
Cohesion: 0.18
Nodes (5): Action, CancellationToken, Task, NullPeer, RecordingDispatcher

### Community 1043 - ".TryNormalize"
Cohesion: 0.22
Nodes (7): char, HashSet, DisplayPaths, Fact, InlineData, Theory, DisplayPathsTests

### Community 1044 - ".WriteAndRestoreAsync"
Cohesion: 0.25
Nodes (8): Action, CancellationToken, DocumentTabViewModel, Fact, IReadOnlyList, JsonNode, Task, HtmlScriptsSessionTests

### Community 1045 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 1046 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

### Community 1047 - "HtmlClipboardRtf"
Cohesion: 0.24
Nodes (7): Dictionary, GeneratedRegex, HashSet, int, Regex, HtmlClipboardRtf, ListDefinition

### Community 1048 - "Parsers"
Cohesion: 0.26
Nodes (5): Func, JsonElement, StringComparer, Parsers, TryParse

### Community 1049 - ".Leaves"
Cohesion: 0.23
Nodes (6): Func, int, LinkPlaces, InlineData, Theory, WatchPlaceTests

### Community 1050 - "ProcessIntegrity"
Cohesion: 0.29
Nodes (5): int, LibraryImport, MarshalAs, uint, ProcessIntegrity

### Community 1051 - "tasks.ts"
Cohesion: 0.22
Nodes (10): addTaskMarkers(), checkboxOf(), planTaskToggle(), taskCheckbox(), taskMarkerOffset(), TaskRefusal, TaskToggleEdit, TaskTogglePlan (+2 more)

### Community 1052 - "sync.ts"
Cohesion: 0.28
Nodes (11): boxToUserSpace(), clamp01(), finite(), FractionRect, Point, revealScrollTop(), toFractions(), ADR-0848 (+3 more)

### Community 1053 - "diff.spec.ts"
Cohesion: 0.19
Nodes (7): BUFFER, DISK, modelText(), open(), openDiff(), request(), ADR-0350

### Community 1054 - "InboxPanelStatusTests"
Cohesion: 0.33
Nodes (5): Fact, XDocument, XElement, XNamespace, InboxPanelStatusTests

### Community 1055 - "RecentFoldersTests"
Cohesion: 0.44
Nodes (3): Fact, Task, RecentFoldersTests

### Community 1056 - "ScreenshotPermissionPromptTests"
Cohesion: 0.23
Nodes (7): CancellationToken, Fact, FakeAttention, string, Task, FakeAttention, ScreenshotPermissionPromptTests

### Community 1057 - "SessionPermissionPromptTests"
Cohesion: 0.37
Nodes (5): CancellationToken, Fact, FakeAttention, Task, SessionPermissionPromptTests

### Community 1058 - "HtmlClipboardText"
Cohesion: 0.23
Nodes (7): Builder, GeneratedRegex, HashSet, IElement, INode, Regex, HtmlClipboardText

### Community 1059 - "Amendment (owner answer q55, 2026-12-18; built in folio-2wu): `screenshot` with per-session consent"
Cohesion: 0.17
Nodes (11): 0715. `screenshot` and `wait_for_close` tools deferred, Addendum 2026-12-21 (folio-yzu.5): the prompt says what the answer covers, Alternatives considered, Amendment (owner answer q55, 2026-12-18; built in folio-2wu): `screenshot` with per-session consent, Consequences, Context, Decision, Decision (+3 more)

### Community 1060 - "0844. Inbox panel, notifications, answer history and the connector switch"
Cohesion: 0.17
Nodes (12): 0844. Inbox panel, notifications, answer history and the connector switch, Alternatives considered, Amendment (folio-ltg.14, 2026-12-18): answers to items Claude went ahead on, Amendment (owner answer q52, 2026-12-18): off by default, but an attempt asks, As built (folio-ltg.10, 2026-12-18), with what had to be decided (Accepted (revisit)), As built (folio-ltg.13), with what had to be decided (Accepted (revisit)), Consequences, Context (+4 more)

### Community 1061 - "AutomationPopups"
Cohesion: 0.20
Nodes (7): Popup, DependencyObject, FrameworkElement, UIElement, Window, AutomationPopups, ToolTip

### Community 1062 - ".Update"
Cohesion: 0.33
Nodes (6): Action, Func, IReadOnlyList, ObservableCollection, ListSync, ListSyncKey

### Community 1063 - "InboxPanelCorrectionTests"
Cohesion: 0.41
Nodes (4): Fact, XDocument, XElement, InboxPanelCorrectionTests

### Community 1064 - "ExcludingHost"
Cohesion: 0.20
Nodes (5): DocumentTabViewModel, EventHandler, Func, IReadOnlyList, ExcludingHost

### Community 1065 - "ReportExpander"
Cohesion: 0.18
Nodes (11): HasReport, Options.Count, ReportHeader, StateText, ChoiceHint, ReportExpander, StateIcon, StateWord (+3 more)

### Community 1066 - "3. Needs"
Cohesion: 0.18
Nodes (11): 1. What Folio is trying to do, 2. Principles agreed with the owner (constraints on any solution), 3. Needs, 4. What Folio brings in return, 5. Questions for the CC-Docket side, Answering, Availability, Identity, trust, transport (+3 more)

### Community 1067 - "Position"
Cohesion: 0.18
Nodes (11): column, line, $ref, Position, $ref, description, properties, required (+3 more)

### Community 1068 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 1069 - "JsonSerializerOptions"
Cohesion: 0.29
Nodes (5): JsonSerializerOptions, Type, Utf8JsonReader, Utf8JsonWriter, LargeStringConverter

### Community 1070 - "ScreenshotPermissionPromptViewModel"
Cohesion: 0.22
Nodes (6): bool, EventArgs, IReadOnlyList, IRelayCommand, long, ScreenshotPermissionPromptViewModel

### Community 1071 - "RoutedEventArgs"
Cohesion: 0.22
Nodes (5): ToggleSetName, ApplyButton, SetToggle, RoutedEventArgs, Button

### Community 1072 - "0849. Print and PDF of scripted HTML pages: the isolated view prints its own page, after a bounded settle"
Cohesion: 0.20
Nodes (10): 0849. Print and PDF of scripted HTML pages: the isolated view prints its own page, after a bounded settle, Alternatives considered, Consequences, Context, Decision, Not verified, Platforms, References (+2 more)

### Community 1073 - "Getting started with Folio"
Cohesion: 0.20
Nodes (9): Choose a view, Copy into email or Word, Decide how a tab watches its file, Find any command, Follow an agent at work, Getting started with Folio, Open a file or a folder, See what changed (+1 more)

### Community 1074 - "ListLogger"
Cohesion: 0.22
Nodes (7): ILogger, EventId, Exception, Func, IDisposable, LogLevel, ListLogger

### Community 1075 - ".Compose"
Cohesion: 0.33
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 1076 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 1077 - "0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does"
Cohesion: 0.22
Nodes (9): 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does, Addendum 2026-12-19 (folio-qs3): answers stay buffered; a manual system proxy is used as a CONNECT tunnel to the checked address, Alternatives considered, Consequences, Context, Decision, How the time-of-check/time-of-use gap is closed, Platforms (+1 more)

### Community 1078 - "0846. Append-aware reload of a growing file, and Follow end"
Cohesion: 0.22
Nodes (9): 0846. Append-aware reload of a growing file, and Follow end, Addendum 2026-12-19 (folio-a0n.5): a growing file is hashed once, in its added bytes, Alternatives considered, Consequences, Context, Decision, Platforms, Platforms (+1 more)

### Community 1079 - "pdfview/main.ts"
Cohesion: 0.33
Nodes (5): channel(), start(), ADR-0203, WebViewChannel, toWire()

### Community 1080 - "InboxToastActivation"
Cohesion: 0.28
Nodes (6): bool, Func, ILogger, Task, InboxToastActivation, InboxToastActivatedEventArgs

### Community 1081 - "HighlightedText"
Cohesion: 0.33
Nodes (6): DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText, TextSegment

### Community 1082 - ".IsDown"
Cohesion: 0.31
Nodes (4): CoreWebView2AcceleratorKeyPressedEventArgs, int, LibraryImport, KeyState

### Community 1083 - "HashCursor"
Cohesion: 0.36
Nodes (5): DateTimeOffset, IncrementalHash, ReadOnlyMemory, HashCursor, ProbeHasher

### Community 1084 - ".An_outside_write_shows_the_count_and_View_Next_change_and_Clear_change_marks_work"
Cohesion: 0.25
Nodes (6): CancellationToken, Fact, string, Task, Window, ChangeMarksTests

### Community 1085 - "FakeFolderWatcher"
Cohesion: 0.25
Nodes (5): Action, Callback, Folder, FakeFolderWatcher, Handle

### Community 1086 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.25
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 1087 - "0821. F6 region cycling and the Tab order"
Cohesion: 0.25
Nodes (8): 0821. F6 region cycling and the Tab order, Amendment 2: Tab into the editor page; the menu bar leaves the Tab cycle (CI run 49069739111), Amendment 3: Tab enters the page at its first element, Shift+Tab at its last (folio-hi5), Amendment: the shell takes F6 from the editor page (CI run 49063507856), Consequences, Context, Decision, Revisit

### Community 1088 - "0842. Platform targets: macOS desktop and an iOS companion; every feature states its platforms"
Cohesion: 0.25
Nodes (8): 0842. Platform targets: macOS desktop and an iOS companion; every feature states its platforms, Addendum: path identity audit (folio-ltg.4, 2026-12-19, Accepted (revisit)), Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1089 - "0843. Every wait in the shell tests is bounded; CI dumps a test host that hangs"
Cohesion: 0.25
Nodes (7): 0843. Every wait in the shell tests is bounded; CI dumps a test host that hangs, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1090 - "0848. SyncTeX forward and inverse search"
Cohesion: 0.25
Nodes (7): 0848. SyncTeX forward and inverse search, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1091 - "0851. Edit menu: Undo, Redo, Cut, Copy, Paste and Select All routed to the focused surface"
Cohesion: 0.25
Nodes (7): 0851. Edit menu: Undo, Redo, Cut, Copy, Paste and Select All routed to the focused surface, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1092 - "0858. Files are watched per drive or share, so a place that does not answer holds up only its own files"
Cohesion: 0.25
Nodes (7): 0858. Files are watched per drive or share, so a place that does not answer holds up only its own files, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1093 - "0859. The side panels share the window's width with the document"
Cohesion: 0.25
Nodes (7): 0859. The side panels share the window's width with the document, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1094 - "0860. Status texts are announced through one mechanism"
Cohesion: 0.25
Nodes (7): 0860. Status texts are announced through one mechanism, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1095 - "EventArgs"
Cohesion: 0.32
Nodes (7): EventArgs, string, EditorActionEventArgs, EditorActions, OutlineToggleEventArgs, PreviewHeadingRevealEventArgs, HtmlFindEventArgs

### Community 1096 - ".ShellRenderedAsync"
Cohesion: 0.46
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 1097 - "LatexErrorPanel"
Cohesion: 0.32
Nodes (5): KeyEventArgs, ListBox, MouseButtonEventArgs, string, LatexErrorPanel

### Community 1098 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 1099 - "Builder"
Cohesion: 0.32
Nodes (4): bool, int, StringBuilder, Builder

### Community 1100 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 1101 - "Folio.Setup.Tests.csproj"
Cohesion: 0.25
Nodes (6): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 1102 - "outlinePanel.test.ts"
Cohesion: 0.36
Nodes (7): OUTLINE_STORAGE_KEY, flush(), Live, make(), memoryStorage(), observed(), rewrite()

### Community 1103 - ".A_folder_whose_listing_failed_says_so_in_the_name_a_screen_reader_reads"
Cohesion: 0.29
Nodes (5): Fact, string, Task, UIElement, WorkspaceTreeListingWarningTests

### Community 1104 - "HtmlSelectionCleanerBoundsTests"
Cohesion: 0.25
Nodes (6): Fact, InlineData, string, Theory, TimeSpan, HtmlSelectionCleanerBoundsTests

### Community 1106 - "ExportPdfTests"
Cohesion: 0.25
Nodes (6): B, G, R, string, TimeSpan, ExportPdfTests

### Community 1107 - "ExpandButton"
Cohesion: 0.29
Nodes (7): CanExpand, Visible, ExpandName, HasPath, Breadcrumb, ExpandButton, WrapPanel

### Community 1108 - "0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys"
Cohesion: 0.29
Nodes (6): 0123. Editor keyboard: forwarded chords first, view zoom in the page, Monaco keeps editing keys, Alternatives considered, Consequences, Context, Decision, References

### Community 1109 - "0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate"
Cohesion: 0.29
Nodes (7): 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate, Alternatives considered, Amendment 2026-12-10 (ADR 0407; folio-7kw.11), Consequences, Context, Decision, References

### Community 1110 - "0847. Project identity: one normalized root path, shared with CC-Docket, the docket server and Minuit"
Cohesion: 0.29
Nodes (7): 0847. Project identity: one normalized root path, shared with CC-Docket, the docket server and Minuit, Alternatives considered, As built (folio-ltg.15, 2026-12-19), Consequences, Context, Decision, Platforms

### Community 1111 - "0853. A save never destroys a version of the file that Folio did not see"
Cohesion: 0.29
Nodes (7): 0853. A save never destroys a version of the file that Folio did not see, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1112 - "0855. Hot-exit buffers that cannot be read are kept, and a failed backup is retried and shown"
Cohesion: 0.29
Nodes (7): 0855. Hot-exit buffers that cannot be read are kept, and a failed backup is retried and shown, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1113 - "0856. When Windows signs out, restarts or shuts down, unsaved text is written first or the user is asked"
Cohesion: 0.29
Nodes (7): 0856. When Windows signs out, restarts or shuts down, unsaved text is written first or the user is asked, Alternatives considered, Consequences, Context, Decision, Platforms, References

### Community 1114 - "Menu reorganisation: review and plan (folio-tdo)"
Cohesion: 0.29
Nodes (6): 1. What the menus hold today, 2. Proposed layout, 3. Owner decisions, 4. How it is built, 5. Platforms, Menu reorganisation: review and plan (folio-tdo)

### Community 1115 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.38
Nodes (4): MouseButton, Fact, UIElement, DocumentTabControlTests

### Community 1116 - ".InsertionSlot"
Cohesion: 0.33
Nodes (4): IReadOnlyList, Rect, InlineData, Theory

### Community 1118 - "StuckThread"
Cohesion: 0.33
Nodes (4): DllImport, TimeSpan, StuckThread, TestTimeouts

### Community 1119 - ".RetryUntilStoppedAsync"
Cohesion: 0.43
Nodes (5): CancellationToken, Fact, Task, TimeSpan, PipeConnectThreadPoolTests

### Community 1120 - "SlotKeyComparer"
Cohesion: 0.60
Nodes (4): Directory, IEqualityComparer, Recursive, SlotKeyComparer

### Community 1121 - "0025. Core owns keybindings; the page forwards app shortcuts"
Cohesion: 0.33
Nodes (6): 0025. Core owns keybindings; the page forwards app shortcuts, Alternatives considered, Consequences, Context, Decision, References

### Community 1122 - "0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge"
Cohesion: 0.33
Nodes (6): 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge, Alternatives considered, Consequences, Context, Decision, References

### Community 1123 - "0820. HTML view: Chromium itself connects nowhere (browser arguments on the user-content environment)"
Cohesion: 0.33
Nodes (6): 0820. HTML view: Chromium itself connects nowhere (browser arguments on the user-content environment), Consequences, Context, Decision, References, Tests

### Community 1124 - "0852. Local WebView2 runs check the integrated-GPU pin"
Cohesion: 0.33
Nodes (5): 0852. Local WebView2 runs check the integrated-GPU pin, Consequences, Context, Decision, Platforms

### Community 1125 - "Folio for AI agents: `folio mcp`"
Cohesion: 0.33
Nodes (6): Add Folio to Claude Code, Folio for AI agents: `folio mcp`, Notes, Screenshots: Folio asks you once per session, The tools, What it will not do

### Community 1126 - "Copy rendered selection as rich text (folio-u6y.3)"
Cohesion: 0.33
Nodes (6): Built, Copy rendered selection as rich text (folio-u6y.3), Decisions (ADR links, owner decisions), Deferred (Beads follow-ups, discovered from folio-u6y.3), Known issues, Results (folio-u6y.3 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 1127 - "Folio 0.9.12 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.12 beta, Install, New

### Community 1128 - "Folio 0.9.13 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.13 beta, Install, New

### Community 1129 - "Folio 0.9.14 beta"
Cohesion: 0.33
Nodes (5): Folio 0.9.14 beta, Install, Links and documents, Watching files is more reliable, Your text is safer

### Community 1130 - "Folio 0.9.15 beta"
Cohesion: 0.33
Nodes (5): Folio 0.9.15 beta, Install, LaTeX, Network drives, Window and tabs

### Community 1131 - "DocumentTabControlAutomationPeer"
Cohesion: 0.33
Nodes (3): AutomationPeer, DocumentTabControlAutomationPeer, TabControlAutomationPeer

### Community 1132 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 1134 - "FakeSurface"
Cohesion: 0.47
Nodes (4): CancellationToken, FrameworkElement, Task, FakeSurface

### Community 1136 - "SegmentList"
Cohesion: 0.40
Nodes (5): Segments, Swatches, SegmentList, SwatchList, ItemsControl

### Community 1137 - "sluggerParity.test.ts"
Cohesion: 0.40
Nodes (4): ADR-0845, repoRoot, SlugCase, vectors

### Community 1138 - "0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places"
Cohesion: 0.40
Nodes (5): 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47), Consequences, Context, Decision

### Community 1139 - "0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page"
Cohesion: 0.40
Nodes (5): 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page, Amendment 2026-12-10 (ADR 0407; folio-s47), Consequences, Context, Decision

### Community 1140 - "0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view"
Cohesion: 0.40
Nodes (5): 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view, Consequences, Context, Decision, References

### Community 1141 - "0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures"
Cohesion: 0.40
Nodes (5): 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures, Consequences, Context, Decision, Not verified

### Community 1142 - "0710-built-in-mcp-server.md"
Cohesion: 0.40
Nodes (4): 0710. Built-in MCP server: `folio mcp` on stdio, official C# SDK, logic in Core, Consequences, Context, Decision

### Community 1143 - "0711. Display commands on the instance pipe: an additive "display" capability on protocol v1"
Cohesion: 0.40
Nodes (4): 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1, Consequences, Context, Decision

### Community 1144 - "0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor"
Cohesion: 0.40
Nodes (5): 0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor, Alternatives considered, Consequences, Context, Decision

### Community 1145 - "0822. Release notes in the update flow"
Cohesion: 0.40
Nodes (5): 0822. Release notes in the update flow, Consequences, Context, Decision, Revisit

### Community 1146 - "0841. Extensions are out-of-process connectors, not in-process plugins"
Cohesion: 0.40
Nodes (5): 0841. Extensions are out-of-process connectors, not in-process plugins, Alternatives considered, Consequences, Context, Decision

### Community 1147 - "Make Folio the default (folio-4x5.14)"
Cohesion: 0.40
Nodes (5): Built, Make Folio the default (folio-4x5.14), Not verified, Results (worktree agent run; the orchestrator has not re-run them), Tests

### Community 1148 - ".CaptureComposed"
Cohesion: 0.40
Nodes (4): BitmapSource, Image, Surface, Window

### Community 1149 - "BridgeException"
Cohesion: 0.40
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 1151 - "Folio.ViewModels.Tests.csproj"
Cohesion: 0.40
Nodes (4): net10.0, Microsoft.Testing.Extensions.HangDump, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 1152 - "0245. Minimal page-to-host request helper"
Cohesion: 0.50
Nodes (3): 0245. Minimal page-to-host request helper, Amended at merge (2026-12-10), Decision

### Community 1153 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 1154 - "0281. A task toggle is one Monaco edit, verified against the buffer"
Cohesion: 0.50
Nodes (3): 0281. A task toggle is one Monaco edit, verified against the buffer, Alternatives rejected, Decision

### Community 1155 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 1156 - "0356. The "What changed" bar: placement, lifetime, keyboard, accessibility"
Cohesion: 0.50
Nodes (3): 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility, Consequences, Decision

### Community 1157 - "0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted"
Cohesion: 0.50
Nodes (3): 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted, Decision, Tests

### Community 1158 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.50
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 1159 - "0612. Print and PDF scope: Markdown only for 1.0 work so far"
Cohesion: 0.50
Nodes (4): 0612. Print and PDF scope: Markdown only for 1.0 work so far, Consequences, Context, Decision

### Community 1160 - "0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates"
Cohesion: 0.50
Nodes (4): 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates, Consequences, Context, Decision

### Community 1161 - "0811. A dark document prints one colour edge to edge: `@page { background }`, not margin-to-padding"
Cohesion: 0.50
Nodes (4): 0811. A dark document prints one colour edge to edge: `@page { background }`, not margin-to-padding, Consequences, Context, Decision

### Community 1162 - "0813. Document-folder images are read into memory and closed before the response is set"
Cohesion: 0.50
Nodes (4): 0813. Document-folder images are read into memory and closed before the response is set, Consequences, Context, Decision

### Community 1163 - "0815. Accessibility rules the tests enforce, and what may be exempted"
Cohesion: 0.50
Nodes (4): 0815. Accessibility rules the tests enforce, and what may be exempted, Consequences, Context, Decision

### Community 1164 - "Separator"
Cohesion: 0.67
Nodes (3): Separator, SetCaption, TextBlock

## Knowledge Gaps
- **4736 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+4731 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **50 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `List` connect `List` to `FakePlatform`, `ShellSession`, `HelpMenuTests`, `FakeFileSystem`, `.Post`, `RecoveryNoticeViewModel`, `FakeFolderWatcher`, `GcPauseRecorder`, `SyncTexReaderTests`, `Parsers`, `EditCommand`, `SettingsChangedEventArgs`, `Native`, `TextDocument`, `LatexPrintExportTests`, `HistoryStore`, `PrintExportTests`, `ListLogger`, `HtmlFindViewModel`, `HistoryRecorder`, `.RunAsync`, `BridgeMessageType`, `FakeFolderWatcher`, `FakeUpdateService`, `TabEditor`, `PdfPreviewView`, `FindInFilesRun`, `BridgeEndpointTests`, `LatexSyncTexSessionTests`, `EditorWebView`, `ExportPdfTests`, `BridgeSession`, `SessionStore`, `BridgeReceiveMemoryTests`, `LatexPreviewSession`, `.ReadAllAsync`, `FolioActivationWatcher`, `.Run`, `ReleaseNotesFlowTests`, `FakeReporter`, `SettingsViewModel`, `RecentStore`, `FakeDialogs`, `DocumentTabControlAutomationPeer`, `ScreenshotConsent`, `DocumentTabViewModel`, `.Ask`, `ChromeGuardTests`, `HtmlPreviewSessionTests`, `AppViewModel`, `.CaptureComposed`, `.RunAsync`, `PdfText`, `UiThreadMonitor`, `HistoryStoreTests`, `DocumentChangeStateMachine`, `JumpListService`, `Pipeline`, `OwnedWindowCaptureTests`, `.OpenAndTabsAsync`, `ChangeMonitorEngine`, `OutsideChangeUndoTests`, `.Attach`, `FindInFilesViewModel`, `UiStallSampler`, `IpcChannel`, `InboxHistoryStore`, `ForegroundWatcher`, `.RunAsync`, `.ConnectAsync`, `UserStyleStoreTests`, `EngineHarness`, `CaptureNativeMethods`, `SidePanelLayoutPlannerTests`, `EditCommandTests`, `HtmlDocumentExport`, `IDisposable`, `.ComputeEdits`, `HtmlDocumentExportTests`, `SettingsCatalog`, `RecordingLoggerFactory`, `FrameworkImageWarmup`, `HtmlLivePrintTests`, `AtomicWriter`, `AccessibilityAuditTests`, `ExternalChangeService`, `HistoryPanelViewModelTests`, `WindowsRegistryAccess`, `FakeWindowManager`, `.FetchAsync`, `TabColorTests`, `WindowViewModel`, `JitMethodMap`, `FindInFilesEngineTests`, `LinkIndexTests`, `.Harness`, `Task`, `WorkspaceViewModelTests`, `SelfSaveSuppressor`, `.Scan`, `LatexPreviewSessionTests`, `InboxViewModelTests`, `WorkspaceListingFailureTests`, `MarkdownLinkScanner`, `FakePage`, `UserControl`, `HtmlDocumentExportTests`, `FileChangeMonitor`, `BackgroundPrimaryLaunchTests`, `RootBuild`, `SessionJson`, `WorkspaceFileIndex`, `ActivityFeedViewModelTests`, `FakeFeedHost`, `.OpenFolderAsync`, `QuietStart`, `WorkspaceTreeLister`, `.HasVisibleChild`, `TectonicLogParser`, `CommandPaletteTests`, `.WhenIdleAsync`, `BridgeSessionDiffTests`, `ReplaceInFilesViewModel`, `GlobPattern`, `WebViewHostWindow`, `LoopbackHttpServer`, `QuickOpenViewModel`, `.Normalize`, `FuzzyMatcherTests`, `FileChangeMonitorTests`, `ILatexBuildService`, `.P`, `IWorkspaceShell`, `HtmlPreviewView`, `FolderWatchTests`, `BridgeSessionHistoryViewTests`, `UiaDriver`, `HtmlPreviewTests`, `BridgeTestPage`, `LatexSources`, `PdfViewTests`, `.StartAsync`, `ExportResources`, `TextSearcher`, `ReplaceUndoRun`, `.Changed`, `.RewriteAsync`, `.BuildAsync`, `IDefaultAppsLauncher`, `HtmlServedFilesTests`, `SessionEndHandler`, `HtmlSelectionCleaner`, `ProblemsPanelViewModelTests`, `SessionMessage`, `ListSyncTests`, `Writer`, `InterfaceScaling`, `FakeTimeProvider`, `IRegistryAccess`, `BlockPicture`, `LatexBuildServiceTests`, `LogTemplatePrivacyTests`, `SkippedFolderEntryTests`, `Task`, `InboxToast`, `.GetUtcNow`, `WebViewDocumentPrinter`, `TimeProvider`, `ChildrenWatchTests`, `ObservableObject`?**
  _High betweenness centrality (0.140) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `TabStripTarget`, `FollowEndTests`, `SpareEditorTests`, `HtmlPreviewSession`, `.Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing`, `DisplaySettingsTests`, `DocumentTabControl`, `.Post`, `EditCommand`, `HtmlDocumentExportTests`, `.MoveRegionFocusAsync`, `TextDocument`, `EncodingAndLineEndingTests`, `Folio.ViewModels.Shell`, `CopyRichTextTests`, `HtmlExportTests`, `PrintExportTests`, `BridgeRecords.g.cs`, `.WriteAllBytes`, `HtmlFindViewModel`, `EditCommandTests`, `ContentZoomTests`, `Folio.Core.Paths`, `HtmlPreviewTests`, `PdfViewTests`, `HistoryPanelViewModel`, `BridgeSessionContentTests`, `Folio.Core.Watching`, `ShellDialog`, `Folio.Core.Settings`, `DisplayHost`, `MainWindow`, `CommandTests`, `.SaveAsync`, `TabEditor`, `EventArgs`, `SessionCoordinator`, `TabColorService`, `LatexSyncTexSessionTests`, `.ApplyEdits`, `IEditorPageLink`, `DocumentEncoding`, `BridgeSession`, `.OpenDocumentAsync`, `TabColor`, `LatexPreviewSession`, `BridgeSessionEditTests`, `Folio.Core.Bridge.Protocol`, `BridgeSessionHostEditRaceTests`, `BannerScene`, `WindowViewModel`, `PrimaryShell`, `RenderReport`, `FakeDialogs`, `TabEditorTests`, `TabDragTests`, `.SaveAsync`, `.FocusRegionNow`, `ExternalChangeViewModel`, `AppViewModel`, `HistoryCapture`, `Host`, `ObservableObject`?**
  _High betweenness centrality (0.039) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `CommandRegistry`, `BridgeSessionZoomTests`, `HistoryViewKind`, `BridgeEnums.g.cs`, `List`, `OutsideChangeUndoTests`, `EditCommand`, `.Attach`, `TextDocument`, `BridgeSessionHistoryViewTests`, `CopyRichTextTests`, `HtmlExportTests`, `BridgeRecords.g.cs`, `ContentZoomTests`, `BridgeSessionContentTests`, `.RunAsync`, `EditorHelpersTests`, `BridgeSessionReloadTests`, `IDisposable`, `PasteImageTests`, `.HostFor`, `BridgeEndpoint`, `TabEditor`, `EditorHostContext`, `IAsyncDisposable`, `IUiDispatcher`, `BridgeSessionOpenFailureTests`, `IEditorPageLink`, `BridgeSessionEditTests`, `Folio.Core.Bridge.Protocol`, `BridgeSessionHostEditRaceTests`, `BridgeSessionDiffTests`, `RenderReport`, `FakeDialogs`, `BlockPicture`, `FocusRegionsTests`?**
  _High betweenness centrality (0.037) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _4736 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.06060606060606061 - nodes in this community are weakly interconnected._
- **Should `0841-extensions-are-out-of-process-connectors.md` be split into smaller, more focused modules?**
  _Cohesion score 0.09462365591397849 - nodes in this community are weakly interconnected._
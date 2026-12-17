# Graph Report - Folio  (2026-12-16)

## Corpus Check
- 1525 files · ~1,380,327 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 22529 nodes · 52575 edges · 934 communities (883 shown, 51 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 4663 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `4e405a85`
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
- HtmlFindViewModel
- 0026. Persistence: settings roaming, state and caches local, one override for tests
- 0027. Single-instance identity includes user, data dir and elevation
- 0028. Folio.Snap drives the app over the instance pipe behind --automation
- 0029. Layering is enforced by target frameworks and a reflection test
- 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range
- .CreateStore
- CurrentUserPipeTests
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
- SessionStoreKillPointTests
- LatexPreviewSession
- FolioActivationWatcher
- ReleaseNotesFlowTests
- properties
- SnapDrive
- DocumentCodecTests
- blockPolicy.ts
- SettingsViewModel
- Window
- CrashHandler
- RecentStore
- TabEditorTests
- RenderReport
- FakeDialogs
- TextDocument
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
- FileChangeMonitor
- docId
- WebViewBridgeTransport
- exporter.test.ts
- .Add
- JumpListTests
- .Resolve
- Folio.Core.Tests.Documents
- PlacementRect
- CommandTests
- SnapRunner
- dependencies
- .Snapshot
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- AppWebEnvironment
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
- RichClipboard
- SessionRestoreTests
- EngineHarness
- snapshots.spec.ts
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
- DiffView
- RunMarker
- BridgeSessionContentTests
- HtmlDocumentExport
- EditorHelpersTests
- .UntilAsync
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
- .LoadAsync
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
- .FetchAsync
- TabColorTests
- .Serialize
- BannerScene
- InMemoryRegistry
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
- SessionSnapshot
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
- PreviewSession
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
- RootBuild
- 0124. Editor page: render-complete signal, themes, settings and read-only
- 0140. Tab drag: reorder, tear off, move between windows
- 0141. A moved tab's old editor hands over its last edits before it is disposed
- 0165. Command palette in the WPF shell
- Folio.Core.Settings
- .PathsIn
- WorkspaceFileOperationsTests
- .Resolve
- NativeMethods
- BridgeSessionReloadTests
- FindInFilesViewModel
- 0142. Host edits to a suspended editor page: verified with Monaco
- version
- 0181. A folder on the command line says folders open in a later version
- PreviewHandlerObject
- .NewDocument
- .Classify
- ContentPolicy
- .OpenFolderAsync
- ResourceDictionary
- Folio.Snap
- IAsyncDisposable
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- src/main.ts
- .Parse
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- DialogService
- .At_Low_integrity_renders_reads_the_settings_and_writes_only_to_the_Low_folder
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
- Folio.Core.Bridge.Protocol
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- PreviewHandlerUnitTests
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- WorkspaceFileIndex
- BridgeSessionDiffTests
- ReplaceInFilesViewModel
- .FindChild
- FakeFileSystem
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
- .Parse
- .Normalize
- IDisposable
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
- LargeDocumentTests
- TestUiThread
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
- markdownHelpers.ts
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- NativeTests
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .ReadAllBytes
- HtmlPreviewView
- TabDragTests
- csv/table.ts
- SettingCardAutomationPeer
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- mermaidPolicy.ts
- PaneWindow
- FolderWatchTests
- .Dispose
- WpfClipboard
- CommandPaletteFilter
- StaLoop
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- TabDragTracker
- .Run
- FakeDisplay
- CopyRichTextTests
- .Decide
- HtmlExportTests
- ClipboardImageBlockTests
- WhatChanged
- UiaDriver
- DisplayEndpoint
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
- CommandRegistry
- ShellActivation
- .StartAsync
- ExportResources
- BackgroundPrimaryLaunchTests
- Win32ClipboardWriter
- Win32ClipboardReader
- .Write
- EditorHostContext
- Folio.Snap
- .Create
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
- .Post
- RequestBlocker
- IDefaultAppsLauncher
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- markdown/table.ts
- mermaidElk.ts
- mermaidKatex.ts
- IClipboard
- ExportCss
- EditorViewState
- AutosaveStatusTests
- EncodingAndLineEndingTests
- micromark-util-resolve-all
- UserContentScriptsTests
- InterfaceScaling
- unified
- IRegistryAccess
- topojson-client
- .Choose
- DocumentTabControl
- InstallLayoutTests
- 2. Proposed design
- LatexBuildFolderPruner
- PreserveSig
- richCopy.test.ts
- SettingsWindow
- topojson-client.d.ts
- .Rich_text_written_while_the_clipboard_is_held_briefly_puts_html_rtf_and_text_after_the_hold
- Window
- UpdateOffer
- ClipboardHolder
- DisplayProtocolTests
- .A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture
- Window
- EditorHarness
- FakeConfirmation
- WelcomeInstallInfo
- .Open
- .ConnectAsync
- e2e/preview.spec.ts
- ScrollSync
- BrowserFreezer
- PrintDocumentView
- SemanticVersion
- TestUpdateService
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- PreviewHandlerProcessTests
- TestApp
- NativeMethods
- DocumentFolderFilesLoadTests
- 0342. Polling fallback and poll-only network and WSL paths
- RecoveryNoticeViewModel
- AutosaveStatusViewModel
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- ComStream
- .TearOffPlacement
- LoopbackHttpServer
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- IAutomationHandler
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- DefaultAppViewModel
- Native
- PrintDocumentRequest
- .Check
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- SnapCommandStepTests
- .Replace_preview_and_summary_render_with_named_rows_and_live_regions
- .SetRichTextAsync
- .IsLight
- Folio.Core.Session
- TestOutputLogger
- ViewSettingsTests
- themes.spec.ts
- VelopackUpdateService
- UpdateFeed
- IpcException
- .Decode
- BackgroundPrimaryProcess
- ThemeService
- UpdateDownloadTests
- RecentStoreOptions
- TectonicCompiler
- Button
- styleContrast.ts
- PrintExportTests
- .WaitForRegion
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
- DefaultAppBanner
- FakeUpdateService
- .HostFor
- Folio.PreviewHandler.Tests.Infrastructure
- DisplayCheckTests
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
- FakeDropShell
- .SendAsync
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
- TempDirectory
- FakeDispatcher
- .RunIntegrationHook
- syntaxMark.ts
- LauncherProcessTests
- .SaveAsync
- Build Spec: Folio, a Windows document viewer/editor
- FakeReporter
- .Parse
- FakeTimeProvider
- monacoSetup.ts
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- Host
- DefaultAppsTests
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- HtmlDocumentExportTests
- required
- HandlerServer
- AppPaths
- WindowsTextScale
- Program
- ChromeGuardTests
- UserControl
- ShellKeyMap
- UserControl
- IShellItem
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- RecoveryBanner
- .Find_in_Files_searches_the_folder_lists_results_by_file_and_opens_a_match_at_its_line
- required
- .Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file
- .Dispose
- PreviewTheme
- SessionJson
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- .RunAsync
- 6. Bridge v1 protocol
- fragment.ts
- DefaultAppBannerTests
- EventArgs
- .Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0321. Playwright snapshot tests over the fixtures
- UpdateDownloadViewModel
- 0830-latex-export-and-print-use-the-compiled-pdf.md
- EditorFocusTests
- .The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes
- M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)
- 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme
- .Compute
- FindInFilesPanel
- UserControl
- StatusZoomButton
- KeyDecision
- OwnedWindowCaptureTests
- Folio.slnx
- StalledTimerClock
- .Parse
- DisplayProtocol
- 0816. Framework images are paged in off the UI thread after startup
- ResultsTree
- M4 HTML  (status: gate passed, tag m4, 2026-12-10)
- 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB
- PageList
- Releasing Folio
- 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text
- WelcomeViewModelTests
- .ConnectAsync
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- .Build
- .RunAsync
- Contributing to Folio
- DisplayScale
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- ConsoleAndDialogReporter
- FileChangeMonitorDependencyWatcher
- Folio user guide
- TabColorStore
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- .Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts
- Folio 0.9.7 beta
- folio on PATH (folio-4x5.3)
- SuspensionTests
- Folio
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- TabInsertionAdorner
- htmlDocumentExport.spec.ts
- KnownFolders
- PathPolicy
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- 0332. The map scope allowlist
- 0292. What a document may configure in Mermaid
- ProcessIntegrity
- WindowsAssociationQuery
- 0712. MCP tool schemas and error shapes
- 0828-tex-file-association-toggle-returns.md
- Folio.Core.Paths
- index.ts
- enum
- M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)
- bridge/protocol.ts
- Program
- Folio.PreviewHandler.Interop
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
- .Register
- 0731. A first-run Welcome says what was installed; PATH and associations are opt-in choices made there or in Settings
- ReleaseConfigurationTests
- Folio.Snap.csproj
- Folio.ViewModels.csproj
- 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside
- Parsers
- Decision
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
- nint
- construct
- definitions
- Security policy
- render
- Fixture
- Folio.UiTests.csproj
- Code signing policy
- editingHarness.ts
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- DllImport
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- 0216. Interim preview link and image policy until sanitization and remote content land
- QueryBox
- 0714. Display commands never take the foreground
- Folio.App.Wpf.csproj
- enum
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- ComSecurity
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- NarrowSearchBox
- Monaco
- .A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones
- .SeedAsync
- 0818. Free code signing through the SignPath Foundation
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- Folio.PreviewHandler.Tests.csproj
- WindowsShellChangeNotifier
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- PreviewHandlerFactory
- 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user
- 0320. Render-complete waits for the images of the render
- 0324. The host confirms the page's render state before a capture
- FindInFilesFileViewModel
- .A_frozen_browser_process_does_not_block_the_UI_thread_during_a_new_tabs_lifetime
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
- 0805. The HTML view's live reload pauses above the preview limit
- LatexBuildFolderPrunerTests
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- Header
- Reset
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- UserControl
- WorkspaceTreeView
- Kind
- Root
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- 0817. Snap runs under a temporary drive letter
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- ReleaseNotesViewer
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
- .Map
- ChoiceGroupPanel
- BridgeRecords.g.cs
- 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- .RetryUntilStoppedAsync
- LatexBuildBar
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- .Create
- ApplyReplaceButton
- ShellRecycleBinTests
- First-run Welcome and opt-in PATH (folio-4x5.12)
- FakeBuilds
- SummaryList
- .PdfFillColours
- Folio.Core.Documents
- Export an HTML document (folio-u6y.5)
- hast-util-from-html
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- .Main
- 0826. Update download progress: a bar under the menu, with Cancel
- 0341. Self-save suppression: registration before the write, no time window after it
- TestEnvironment
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- ProjectRoot.cs
- 0235. Content policy bridge messages and the page's typed `request()`
- 0131. BridgeSession: how Core and the editor page stay in step
- Folio 0.9.0 beta
- 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported
- EditorHostOptions
- BitmapInfoHeader
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows
- 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source
- mdast-util-math
- 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)
- Progress
- 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped
- micromark-extension-math
- micromark-util-character
- AutomationProtocol
- 0540. Quick Open scoring: subsequence match, best alignment, filename over folder
- remark-parse
- 0806. The host reads chunked page payloads as UTF-8 without pooled buffers
- Zoom and interface size (folio-4x5.16)
- Explorer preview pane (folio-4x5.4)
- File associations (folio-4x5.2)
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- BannerPeer
- 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio
- winget manifest for Folio
- Folio 0.9.1 beta
- 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP
- 0360. The change banner and the tab marker
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- InlineDispatcher
- BarPeer
- 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)
- 0322. Snapshot baselines are compared in CI with a tolerance
- Folio 0.9.6 beta
- mdast-util-definition-list
- List
- 0253. Table view: scroll sync by source line, off while sorted
- 0525. Opening a folder: the window's workspace, or a new window
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- Intermittent ViewModels tests (folio-hks)
- ShellExternalLauncher
- 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel
- hast-util-to-html
- 0601. HTML export images: page tokens, embedded by the host under the preview's own rules
- sources/README.md
- 0819. Folio on winget
- monaco-editor
- DefaultAppNotice
- mermaid
- RecoveryNotice
- Folio 0.9.2 beta
- UpdateDownloadNotice
- Row
- vite.pdfview.config.ts
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- .Index
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- 0523. Live tree updates: one folder watch per workspace, routed by root
- RecentPath
- Node
- 0713. Render report: a `render.report` bridge request read from the preview DOM
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- Peer
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- FakeQuery
- github-slugger
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows
- 0804. HTML files above the preview limit open in the raw view
- 0810. A launch that cannot reach or become the primary says why when nobody can see stderr
- .GetPageRegionsAsync
- AutomationPeer
- Export to PDF and Print (folio-u6y.1)
- mdast-util-to-hast
- micromark-util-symbol
- remark-gfm
- shiki
- vega-interpreter
- vega-lite
- yaml
- 0245. Minimal page-to-host request helper
- Description
- RecordingLauncher

## God Nodes (most connected - your core abstractions)
1. `Window` - 261 edges
2. `DocumentTabViewModel` - 202 edges
3. `AppViewModel` - 136 edges
4. `BridgeSession` - 133 edges
5. `TextDocument` - 118 edges
6. `Folio.Core.Documents` - 113 edges
7. `HtmlPreviewView` - 111 edges
8. `Folio.ViewModels.Shell` - 100 edges
9. `Folio.Core.Settings` - 89 edges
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

## Communities (934 total, 51 thin omitted)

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
Cohesion: 0.12
Nodes (13): ExitCode, ImageStats, Fact, StdErr, StdOut, string, TimeSpan, ImageStats (+5 more)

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
Cohesion: 0.22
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
Cohesion: 0.15
Nodes (14): Printer, byte, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher (+6 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "README.md"
Cohesion: 0.20
Nodes (5): Agent instructions, Artwork, Development and test only (not shipped), License rule, Third-Party Notices

### Community 27 - ".StartWatching"
Cohesion: 0.17
Nodes (12): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, IReadOnlyList (+4 more)

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "explorerPreview/main.ts"
Cohesion: 0.03
Nodes (68): ADR-0266, app, asyncBlocks, codeTools, notice, pane, preview, rendered() (+60 more)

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
Cohesion: 0.11
Nodes (11): bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, IInputElement, KeyboardFocusChangedEventArgs (+3 more)

### Community 48 - "HtmlViewKeys"
Cohesion: 0.10
Nodes (15): CoreWebView2ContextMenuItem, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2ContextMenuRequestedEventArgs, CoreWebView2Settings, FrozenDictionary, FrozenSet, HashSet, IList (+7 more)

### Community 49 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 50 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 51 - "HtmlFindViewModel"
Cohesion: 0.06
Nodes (26): Actions, Pane, Query, KeyEventArgs, KeyEventArgs, HtmlFindEventArgs, string, ViewMode (+18 more)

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
Cohesion: 0.15
Nodes (20): CancellationToken, Fact, Task, TimeSpan, SessionStoreCrashFlushTests, Fact, Buffer, CancellationToken (+12 more)

### Community 58 - "CurrentUserPipeTests"
Cohesion: 0.11
Nodes (14): ConnectedPair, PipeSecurity, Func, NamedPipeServerStream, SecurityIdentifier, CancellationToken, Fact, NamedPipeClientStream (+6 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (7): Action, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, BridgeSessionTests

### Community 60 - ".Run"
Cohesion: 0.07
Nodes (21): Folio.Setup, IReadOnlyList, Answer, Bootstrapper, IConfirmation, IReporter, ISetupRunner, int (+13 more)

### Community 61 - "CurrentUserPipe"
Cohesion: 0.05
Nodes (45): GenericAce, MandatoryLabel, SafeAccessTokenHandle, SecurityAttributes, ServerProcess, CancellationToken, int, IntPtr (+37 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (44): ADR-0124, MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange (+36 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (42): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+34 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.11
Nodes (5): Fact, InlineData, string, Theory, CommandLineParserTests

### Community 65 - "DisplayHost"
Cohesion: 0.09
Nodes (22): CancellationToken, Dispatcher, Func, IEnumerable, ILogger, IReadOnlyList, MainWindow, Shell (+14 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (34): IncomingPayload, PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel (+26 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (29): Payload, OpenTarget, ValueTask, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest (+21 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "TabEditor"
Cohesion: 0.03
Nodes (58): Adopted, ColumnDefinition, Created, Grid, SpareEditor, BitmapSource, bool, CancellationToken (+50 more)

### Community 70 - "client.ts"
Cohesion: 0.03
Nodes (108): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+100 more)

### Community 71 - "PdfPreviewView"
Cohesion: 0.03
Nodes (50): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, bool (+42 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.05
Nodes (34): Document, Dispatcher, ILogger, string, Task, TimeSpan, ShellSession, CancellationToken (+26 more)

### Community 73 - ".TryDelete"
Cohesion: 0.21
Nodes (10): CancellationToken, Exception, FileStream, int, ReadOnlySpan, AtomicWriter, DocumentSaveException, SaveFailureReason (+2 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (24): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, Lock, Task (+16 more)

### Community 75 - "session.ts"
Cohesion: 0.04
Nodes (58): ADR-0050, ADR-0122, PayloadOf, fromMonacoChanges(), ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult (+50 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.06
Nodes (31): DateOnly, FileInfo, ILoggerProvider, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions (+23 more)

### Community 77 - "editing.ts"
Cohesion: 0.12
Nodes (30): Anchor, assemble(), carries(), comparePos(), DraftEdit, endOfText(), Group, isPasteableUrl() (+22 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.14
Nodes (13): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, Task, Theory (+5 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.14
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.11
Nodes (14): Guid, byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource (+6 more)

### Community 81 - ".Find"
Cohesion: 0.09
Nodes (19): AutomationElement, Fact, Window, DefaultAppTests, Func, Fact, PrintSettingsWindowTests, Fact (+11 more)

### Community 82 - "EditorWebView"
Cohesion: 0.04
Nodes (50): Decorator, PageMessagesBefore, Policy, CancellationToken, Action, bool, CancellationToken, CancellationTokenSource (+42 more)

### Community 83 - "DocumentEncoding"
Cohesion: 0.10
Nodes (22): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+14 more)

### Community 84 - "BridgeSession"
Cohesion: 0.04
Nodes (48): CorePush, EditorActionEventArgs, OutlineToggleEventArgs, Page, PageEdit, ClipboardPasteImagePayload, ClipboardPasteImageResult, ContentRequestRemotePayload (+40 more)

### Community 85 - "pdfview/protocol.ts"
Cohesion: 0.06
Nodes (50): channel(), start(), ADR-0203, WebViewChannel, clamp01(), clampPosition(), PageBox, readPosition() (+42 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.10
Nodes (12): CancellationToken, Task, OpenDocumentResult, Fact, Task, DisplayOpenActivationTests, DocumentTabViewModel, Fact (+4 more)

### Community 89 - "SessionStore"
Cohesion: 0.05
Nodes (47): IReadOnlyDictionary, HotExitReference, SessionTab, SessionWindow, TabViewState, bool, CancellationToken, ConditionalWeakTable (+39 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.12
Nodes (11): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair (+3 more)

### Community 91 - "preview.ts"
Cohesion: 0.02
Nodes (119): RenderReportProblem, CHANGE_HIGHLIGHT_MS, TaskToggleOutcome, TaskToggleRequest, ADR-0280, TaskRefusal, isAllowedAttributeName(), isAllowedTag() (+111 more)

### Community 92 - "SessionStoreKillPointTests"
Cohesion: 0.12
Nodes (22): AsyncLocal, Expect, Scenario, SessionRestoreResult, CancellationToken, Dictionary, InlineData, IReadOnlyDictionary (+14 more)

### Community 93 - "LatexPreviewSession"
Cohesion: 0.05
Nodes (31): LatexCompileResult, LatexPreviewSession, IEnumerable, IReadOnlyList, LatexDiagnosticItem, bool, byte, CancellationToken (+23 more)

### Community 94 - "FolioActivationWatcher"
Cohesion: 0.06
Nodes (29): GuiThreadInfo, LastInputInfo, StdioClientTransport, bool, CancellationToken, DateTime, Dictionary, DllImport (+21 more)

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
Cohesion: 0.11
Nodes (10): ReadOnlyMemory, EncodedDocument, Column, Line, Fact, InlineData, ReadOnlySpan, Task (+2 more)

### Community 99 - "blockPolicy.ts"
Cohesion: 0.03
Nodes (98): classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES, positionsOf() (+90 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.06
Nodes (24): NumericParse, Task, AsyncRelayCommand, bool, CultureInfo, DefaultAppViewModel, Dictionary, double (+16 more)

### Community 101 - "Window"
Cohesion: 0.01
Nodes (243): AllowRemoteContent, AskToMakeDefault, AutoReloadWhenClean, AutosaveDelayError, AutosaveDelayText, AutosaveEnabled, CanOpenSettingsFolder, CanOpenStylesheet (+235 more)

### Community 102 - "CrashHandler"
Cohesion: 0.06
Nodes (23): DispatcherUnhandledExceptionEventArgs, LoggerFactory, DateTimeOffset, Exception, Func, ILogger, int, string (+15 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (18): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, long (+10 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.16
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RenderReport"
Cohesion: 0.07
Nodes (27): ReloadOutcome, RenderReport, CancellationToken, Task, CancellationToken, Task, RichCopyAttempt, CancellationToken (+19 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.11
Nodes (16): IReadOnlyList, Task, ChoiceOption, ChoiceRequest, ConfirmRequest, IDialogService, OpenFileRequest, UnsavedChangesChoice (+8 more)

### Community 107 - "TextDocument"
Cohesion: 0.08
Nodes (17): Encoder, IncrementalHash, DiskComparison, DiskComparisonResult, LineEndingCounts, LineEndings, LineEndingStyle, int (+9 more)

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.04
Nodes (42): ContextMenu, LatexCompiledPdf, string, TabContextMenu, ReadOnlySpan, WordCounter, DocumentTabViewModel, bool (+34 more)

### Community 109 - "ViewMode"
Cohesion: 0.09
Nodes (18): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+10 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.12
Nodes (16): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+8 more)

### Community 111 - ".SaveAsync"
Cohesion: 0.17
Nodes (10): CancellationToken, Task, DocumentFile, SaveResult, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform (+2 more)

### Community 112 - "SettingsWindowStructureTests"
Cohesion: 0.14
Nodes (11): double, SettingsLayout, Action, DependencyObject, Fact, IEnumerable, InlineData, Theory (+3 more)

### Community 113 - "HtmlPreviewSessionTests"
Cohesion: 0.14
Nodes (16): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, long, Path (+8 more)

### Community 114 - "FocusRegionsTests"
Cohesion: 0.11
Nodes (16): CancellationToken, Task, DocumentTabViewModel, IReadOnlyDictionary, IReadOnlyList, string, WindowViewModel, FocusLayout (+8 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.04
Nodes (58): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+50 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.09
Nodes (17): RelayCommand, ExternalChangeActions, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand (+9 more)

### Community 117 - "AppViewModel"
Cohesion: 0.03
Nodes (52): AutomationHost, DisplayHost, SettingsWindowInfo, bool, CancellationToken, DispatcherTimer, ILogger, int (+44 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "FileChangeMonitor"
Cohesion: 0.04
Nodes (42): Input, ChangeEvent, CancellationTokenSource, Channel, ChannelReader, Exception, Func, int (+34 more)

### Community 120 - "docId"
Cohesion: 0.06
Nodes (35): docId, state, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewRegionsPayload, ViewStatePayload, ViewToggleOutlinePayload (+27 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.14
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "exporter.test.ts"
Cohesion: 0.06
Nodes (48): blobToDataUrl(), buildStylesheet(), escapeStyleText(), ExportStyles, externalUrls(), inlineFonts(), isDataUrl(), neutralizeUserCss() (+40 more)

### Community 123 - ".Add"
Cohesion: 0.11
Nodes (18): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+10 more)

### Community 124 - "JumpListTests"
Cohesion: 0.13
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "Folio.Core.Tests.Documents"
Cohesion: 0.07
Nodes (14): Folio.App.Wpf.QuickOpen, Folio.Core.Tests.IO, Folio.Core.Tests.Latex, Folio.Core.Latex, Folio.ViewModels.Workspace, Folio.Core.Tests.Documents, Folio.Core.Workspace, Folio.Core.Tests.Search (+6 more)

### Community 127 - "PlacementRect"
Cohesion: 0.09
Nodes (19): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+11 more)

### Community 128 - "CommandTests"
Cohesion: 0.10
Nodes (9): IReadOnlyList, string, Gesture, Fact, InlineData, string, Task, Theory (+1 more)

### Community 129 - "SnapRunner"
Cohesion: 0.13
Nodes (17): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, Action, CancellationToken (+9 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (35): dompurify, gemoji, hast-util-sanitize, mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+27 more)

### Community 131 - ".Snapshot"
Cohesion: 0.21
Nodes (4): Fact, string, FileAssociationsTests, IReadOnlyList

### Community 132 - "SpareEditorTests"
Cohesion: 0.20
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.05
Nodes (25): PreviewHeadingRevealEventArgs, CoreWebView2AcceleratorKeyPressedEventArgs, bool, byte, DocumentChangedEventArgs, DocumentTabViewModel, double, EventArgs (+17 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (20): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+12 more)

### Community 135 - "AppWebEnvironment"
Cohesion: 0.15
Nodes (13): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+5 more)

### Community 136 - "NativeMethods"
Cohesion: 0.08
Nodes (19): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+11 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.14
Nodes (9): IReadOnlyList, BridgeTextEdits, Fact, JsonNode, JsonTypeInfo, MemberData, Theory, TheoryData (+1 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.14
Nodes (17): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, string, TimeProvider, DocumentChangeStateMachine (+9 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - "IpcMessages.cs"
Cohesion: 0.07
Nodes (41): AutomationId, CommandId, AutomationViewMode, CancellationToken, Func, Name, Timeout, TimeSpan (+33 more)

### Community 142 - "harness.ts"
Cohesion: 0.01
Nodes (141): ADR-0017, ADR-0090, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload, DocOpenPayload, ExportHtmlResult (+133 more)

### Community 143 - "JumpListService"
Cohesion: 0.09
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "Pipeline"
Cohesion: 0.18
Nodes (8): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, TimeSpan, ChangePipelineTests, Pipeline

### Community 145 - "mapDraw.ts"
Cohesion: 0.10
Nodes (34): RFC-7946, checkPair(), checkTopoGeometry(), clip(), describeProperties(), drawMap(), fmt(), GRATICULE_STEPS (+26 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (95): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision, 0133. One build id, stamped into Folio.exe and the editor bundle (+87 more)

### Community 148 - "SettingsStore"
Cohesion: 0.05
Nodes (40): FileRead, JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode (+32 more)

### Community 149 - ".OpenAndTabsAsync"
Cohesion: 0.07
Nodes (31): Folio.Perf, DateTimeOffset, IReadOnlyDictionary, IReadOnlyList, Process, Regex, string, Task (+23 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (25): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+17 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.11
Nodes (9): Fact, SettingsResetTests, Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir, Fact (+1 more)

### Community 152 - "transport.ts"
Cohesion: 0.19
Nodes (8): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), findWebView(), MessageListener, WebView2Transport, WebViewObject

### Community 153 - ".FetchTextAsync"
Cohesion: 0.10
Nodes (19): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, Uri (+11 more)

### Community 154 - "properties"
Cohesion: 0.08
Nodes (28): description, type, properties, properties, description, $ref, type, $ref (+20 more)

### Community 155 - "0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot"
Cohesion: 0.29
Nodes (7): 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Amendment (folio-72m.24): restore-notice shots, Consequences, Context, Decision, References

### Community 156 - "FolioLoggingTests"
Cohesion: 0.28
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "FindInFilesViewModelTests"
Cohesion: 0.17
Nodes (11): CountingDispatcher, FakeHost, CancellationToken, DocumentTabViewModel, Fact, Func, Task, TimeProvider (+3 more)

### Community 158 - "UiStallSampler"
Cohesion: 0.11
Nodes (16): Competitors, ReadyThreads, Stall, bool, byte, Dictionary, double, Func (+8 more)

### Community 159 - "SettingsNavigationTests"
Cohesion: 0.14
Nodes (6): Fact, Func, InlineData, Task, Theory, SettingsNavigationTests

### Community 160 - "highlight.ts"
Cohesion: 0.02
Nodes (27): ADR-0265, AsyncBlockStage, ALIASES, codeElement(), CodeHighlighter, CodeRendering, fontClasses(), HIGHLIGHT_MAX_LINE (+19 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.11
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, bool, DateTime, Dictionary, int, LibraryImport (+6 more)

### Community 162 - "RichClipboard"
Cohesion: 0.10
Nodes (15): PictureSize, Dictionary, End, GeneratedRegex, int, long, ReadOnlySpan, Regex (+7 more)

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
Cohesion: 0.14
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "AutomationHost"
Cohesion: 0.10
Nodes (23): BitmapSource, CancellationToken, Func, ILogger, Image, int, MainWindow, Surface (+15 more)

### Community 169 - ".ForegroundIsOurs"
Cohesion: 0.26
Nodes (5): Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - "LivePreview"
Cohesion: 0.08
Nodes (14): ContentPolicy, show(), connectHost(), revealLinkFragment(), LivePreview, Anchor, buildScrollMap(), interpolate() (+6 more)

### Community 171 - "Folio.ViewModels.Shell"
Cohesion: 0.05
Nodes (16): Folio.App.Wpf.Tests, Folio.App.Wpf.Services, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.Core.Tests.Clipboard, Folio.App.Wpf.Dialogs (+8 more)

### Community 172 - "CaptureNativeMethods"
Cohesion: 0.10
Nodes (17): Popup, DependencyObject, FrameworkElement, Int32Rect, UIElement, Window, AutomationPopups, int (+9 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (89): ADR-0301, vegaBlocks, createDataReader(), DataReader, purifyScope(), ChartBackend, dropUnnamedSymbolRoles(), elementsNamed() (+81 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.17
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.07
Nodes (25): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+17 more)

### Community 176 - "Window"
Cohesion: 0.03
Nodes (73): App.Theme, Children, CloseTab, DataContext.CloseTab, DataContext.Window.AutosaveStatus, DataContext.Window.ShowsWorkspaceTree, Error, ExternalChange (+65 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.16
Nodes (13): Private, Sample, Action, Count, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - ".WriteAllBytes"
Cohesion: 0.17
Nodes (10): ICollection, Action, Exception, Func, int, ReadOnlySpan, TimeSpan, AtomicFile (+2 more)

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.07
Nodes (25): Entries, Error, bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel (+17 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "renderer.ts"
Cohesion: 0.04
Nodes (57): ADR-0216, attributeOf(), Block, blockKey(), convert(), cyrb53(), LightElement, LightNode (+49 more)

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

### Community 186 - "RunMarker"
Cohesion: 0.29
Nodes (4): DateTimeOffset, string, RunMarker, UncleanExit

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.16
Nodes (12): RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, Path, RecordingLauncher, RecordingOpener (+4 more)

### Community 188 - "HtmlDocumentExport"
Cohesion: 0.15
Nodes (15): IDocument, IElement, INode, CancellationToken, Func, IHtmlDocument, int, IReadOnlyList (+7 more)

### Community 189 - "EditorHelpersTests"
Cohesion: 0.16
Nodes (9): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Fact, InlineData, Theory (+1 more)

### Community 190 - ".UntilAsync"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "HtmlNetworkPathTests"
Cohesion: 0.07
Nodes (24): Listener, Listeners, CancellationTokenSource, Dictionary, Fact, IEnumerable, InlineData, int (+16 more)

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
Cohesion: 0.09
Nodes (23): CultureInfo, Func, IReadOnlyList, SettingInfo, SettingsCatalog, SettingsGroupInfo, SettingsPageInfo, SettingTag (+15 more)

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
Cohesion: 0.06
Nodes (37): PlanItem, PlanResult, FindInFilesLimits, FindInFilesQuery, IReadOnlyList, ReadOnlySpan, ReplaceInFilesApplier, FileFingerprint (+29 more)

### Community 204 - ".BuildAsync"
Cohesion: 0.14
Nodes (14): FormattableString, ImageSource, Bytes, CancellationToken, Problem, Task, Uri, RichClipboardContent (+6 more)

### Community 205 - "ReplaceInFilesViewModelTests"
Cohesion: 0.26
Nodes (10): Panel, CancellationToken, Fact, Func, string, Task, TimeSpan, Window (+2 more)

### Community 206 - ".Harness"
Cohesion: 0.12
Nodes (13): Run, Action, Func, LaunchFailure, Title, Title, Action, Fact (+5 more)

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
Cohesion: 0.13
Nodes (9): Action, bool, Func, ILogger, object, ShellIntegrationFollower, Fact, string (+1 more)

### Community 211 - ".LoadAsync"
Cohesion: 0.08
Nodes (23): DocumentEncodingException, EncodingFitReport, UnrepresentableCharacter, LineEnding, CancellationToken, Fact, InlineData, Task (+15 more)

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
Cohesion: 0.13
Nodes (13): B, double, G, int, IReadOnlyList, R, TabColor, TabColorInfo (+5 more)

### Community 218 - "FolioApp"
Cohesion: 0.09
Nodes (19): AutomationElement, ControlType, int, string, StringBuilder, TimeSpan, UIA3Automation, FolioApp (+11 more)

### Community 219 - "BootstrapperTests"
Cohesion: 0.15
Nodes (10): FakeConfirmation, FakeReporter, FakeRunner, Fact, InlineData, IPayloadSource, string, Theory (+2 more)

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
Cohesion: 0.10
Nodes (12): RegistryKey, ILogger, ShellIntegrationStartup, ShellIntegrationPolicy, string, WindowsRegistryAccess, ExplorerPreviewRegistrationRegistryTests, InlineData (+4 more)

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.21
Nodes (13): FakeChangeSource, Task, bool, DocumentTabViewModel, Fact, FakeDialogs, FakeTimeProvider, Func (+5 more)

### Community 225 - "properties"
Cohesion: 0.06
Nodes (36): buildId, forwardedShortcuts, locale, page, protocolVersion, settings, theme, type (+28 more)

### Community 226 - ".FetchAsync"
Cohesion: 0.08
Nodes (27): Lazy, RemoteContentProxies, CancellationToken, Exception, HashSet, HttpClient, HttpRequestMessage, HttpResponseMessage (+19 more)

### Community 227 - "TabColorTests"
Cohesion: 0.07
Nodes (13): L, Func, IEnumerable, IReadOnlyList, TabColorResolution, TabColorRule, TabColorRules, A (+5 more)

### Community 228 - ".Serialize"
Cohesion: 0.07
Nodes (23): int, JsonElement, JsonSerializerOptions, JsonTypeInfo, ReadOnlySpan, Type, UTF8Encoding, Utf8JsonReader (+15 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (17): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+9 more)

### Community 230 - "InMemoryRegistry"
Cohesion: 0.20
Nodes (6): Fact, string, ExplorerPreviewRegistrationTests, IEnumerable, SortedDictionary, InMemoryRegistry

### Community 231 - "WindowViewModel"
Cohesion: 0.04
Nodes (22): bool, Dictionary, EditorHostService, MainWindow, Point, Size, Task, Window (+14 more)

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
Cohesion: 0.13
Nodes (23): AbbrDefinition, markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast() (+15 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.02
Nodes (85): ADR-0304, ADR-0306, ADR-0333, config, DIST, outDir, RECORDED_ID, SAMPLES (+77 more)

### Community 239 - ".Args"
Cohesion: 0.07
Nodes (45): ConditionBase, Fact, Fact, DefaultViewModeTests, Fact, Fact, Fact, InlineData (+37 more)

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
Cohesion: 0.19
Nodes (10): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter, CultureInfo (+2 more)

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - ".EmbedAsync"
Cohesion: 0.12
Nodes (21): DataUrl, Bytes, CancellationToken, GeneratedRegex, IReadOnlyList, long, Problem, Regex (+13 more)

### Community 247 - "SessionSnapshot"
Cohesion: 0.12
Nodes (11): Task, SessionFlushResult, SessionSnapshot, bool, CancellationToken, Func, object, Task (+3 more)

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
Cohesion: 0.06
Nodes (46): IDictionary, JsonWriterOptions, McpServerOptions, char, HashSet, DisplayPaths, CancellationToken, ILoggerFactory (+38 more)

### Community 258 - "SetupArgumentsTests"
Cohesion: 0.17
Nodes (8): IReadOnlyList, string, SetupArguments, Fact, InlineData, LibraryImport, Theory, SetupArgumentsTests

### Community 259 - "OutlinePanel"
Cohesion: 0.05
Nodes (41): ObservedDocument, outline, collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings() (+33 more)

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
Cohesion: 0.13
Nodes (14): TabOpener, Dictionary, DocumentTabViewModel, Fact, FakeBuilds, FakeDialogs, FakeDispatcher, FakeTectonic (+6 more)

### Community 266 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.22
Nodes (9): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Amendment (2026-12-11, folio-8gx.7): one choke point for activation, Amendment (2026-12-11, folio-cat), Consequences, Context, Decision, References (+1 more)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - "PreviewSession"
Cohesion: 0.10
Nodes (16): CoreWebView2Environment, DateTime, HashSet, ILogger, ILoggerFactory, Task, TimeSpan, PreviewServices (+8 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.13
Nodes (15): ANIMATED, BASE, docOpen(), emit(), lineOf(), modelText(), open(), openScrolled() (+7 more)

### Community 270 - "Window"
Cohesion: 0.04
Nodes (48): AddToPath, CommandFolder, DoneCommand, FoldersChoice.Description, FoldersChoice.HasTag, FoldersChoice.Label, FoldersChoice.TagText, HtmlChoice.Description (+40 more)

### Community 271 - "ConfirmScreenTests"
Cohesion: 0.11
Nodes (9): Folio.Setup.Tests, IPayloadSource, ConfirmScreen, Fact, InlineData, Theory, ConfirmScreenTests, Stream (+1 more)

### Community 272 - "properties"
Cohesion: 0.07
Nodes (29): const, description, type, const, description, type, const, description (+21 more)

### Community 273 - "WelcomeViewModel"
Cohesion: 0.13
Nodes (12): TaskCompletionSource, WelcomeWindowPresenter, Task, IWelcomePresenter, WelcomeChoice, DefaultAppViewModel, IReadOnlyList, IRelayCommand (+4 more)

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
Cohesion: 0.05
Nodes (37): IProgress, RootBuild, bool, CancellationTokenSource, DateTimeOffset, Dictionary, Handle, IEnumerable (+29 more)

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

### Community 313 - "Folio.Core.Settings"
Cohesion: 0.05
Nodes (18): Folio.ViewModels.Settings, Folio.ViewModels.Display, Folio.ViewModels.Integration, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.App.Wpf.Display, Folio.ViewModels.Autosave, Folio.Core.Tests.Integration (+10 more)

### Community 314 - ".PathsIn"
Cohesion: 0.19
Nodes (6): string, LastRunVersionStore, string, ReleaseNotesFiles, Fact, ReleaseNotesFilesTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.17
Nodes (6): HashSet, WorkspaceFileOperations, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.16
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 317 - "NativeMethods"
Cohesion: 0.09
Nodes (7): PaintStruct, Guid, LibraryImport, MarshalAs, short, NativeMethods, ILogger

### Community 318 - "BridgeSessionReloadTests"
Cohesion: 0.31
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir, BridgeSessionReloadTests

### Community 319 - "FindInFilesViewModel"
Cohesion: 0.09
Nodes (14): bool, Func, int, ITimer, Lock, object, ObservableCollection, ReadOnlyObservableCollection (+6 more)

### Community 320 - "0142. Host edits to a suspended editor page: verified with Monaco"
Cohesion: 0.33
Nodes (5): 0142. Host edits to a suspended editor page: verified with Monaco, Consequences, Context, Decision, References

### Community 321 - "version"
Cohesion: 0.06
Nodes (38): altVersionId, baseVersion, changes, origin, version, description, $ref, $ref (+30 more)

### Community 322 - "0181. A folder on the command line says folders open in a later version"
Cohesion: 0.40
Nodes (5): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References

### Community 323 - "PreviewHandlerObject"
Cohesion: 0.06
Nodes (16): Guid, int, PreserveSig, HResult, IClassFactory, IInitializeWithFile, IInitializeWithStream, IObjectWithSite (+8 more)

### Community 324 - ".NewDocument"
Cohesion: 0.08
Nodes (12): Expect, Fact, InlineData, Task, Theory, AppViewModelTests, CancellationToken, Fact (+4 more)

### Community 325 - ".Classify"
Cohesion: 0.15
Nodes (11): CoreWebView2WebResourceRequestedEventArgs, Dictionary, long, string, PdfViewHosting, PdfViewRequest, PdfViewRequestKind, Fact (+3 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - ".OpenFolderAsync"
Cohesion: 0.22
Nodes (8): Model, Opened, Task, Fact, Func, string, Task, QuickOpenViewModelTests

### Community 328 - "ResourceDictionary"
Cohesion: 0.10
Nodes (25): IsDimmed, IsSeparated, MatchCountText, Row.IsChild, Row.IsVisible, Row.TagGlyph, Row.TagText, Box (+17 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.18
Nodes (10): A simulated install (`simulatedInstallRoot`, ADR 0731), Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Display check (ADR 0827, folio-8gx.14), Folio.Snap, Manifest (version 1), Run, Safety (+2 more)

### Community 330 - "IAsyncDisposable"
Cohesion: 0.18
Nodes (15): Cause, IAsyncDisposable, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string (+7 more)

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
Nodes (90): PageRegion, PAGE_BUILD_ID, ADR-0133, EXPORT_STYLES, ADR-0602, createEditorFind(), FindControllerLike, FindStateLike (+82 more)

### Community 335 - ".Parse"
Cohesion: 0.25
Nodes (5): Console, Log, LatexTestData, Fact, TectonicLogParserTests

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
Cohesion: 0.14
Nodes (12): IReadOnlyList, object, TextBox, DialogButton, DialogTextInput, ShellDialog, IReadOnlyList, Task (+4 more)

### Community 341 - ".At_Low_integrity_renders_reads_the_settings_and_writes_only_to_the_Low_folder"
Cohesion: 0.25
Nodes (6): Func, Action, HandlerClient, Func, TimeSpan, Fact

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.13
Nodes (16): FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList, Lock, Prefix (+8 more)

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
Cohesion: 0.12
Nodes (19): CheckBox, ProcessEntry32, AutomationElement, CancellationToken, Dictionary, DllImport, Fact, int (+11 more)

### Community 350 - "TabColorDialogViewModel"
Cohesion: 0.08
Nodes (17): ObservableObject, RadioButton, DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TabColorDialog (+9 more)

### Community 351 - "DefaultViewModeTests"
Cohesion: 0.23
Nodes (6): DocumentTabViewModel, Fact, InlineData, Task, Theory, DefaultViewModeTests

### Community 352 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.06
Nodes (25): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge, Folio.ViewModels.Focus, Folio.Core.Bridge.Protocol, Folio.ViewModels.Tests.Latex, Folio.Core.Tests.Bridge (+17 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "PreviewHandlerUnitTests"
Cohesion: 0.13
Nodes (10): CancellationToken, ReadOnlySpan, PreviewContent, CancellationToken, Exception, Task, TimeSpan, Fact (+2 more)

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - "WorkspaceFileIndex"
Cohesion: 0.11
Nodes (19): bool, CancellationToken, CancellationTokenSource, DateTime, HashSet, int, IReadOnlyList, object (+11 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, ValueTask, BridgeSessionDiffTests

### Community 360 - "ReplaceInFilesViewModel"
Cohesion: 0.09
Nodes (22): IFindInFilesHost, bool, DocumentTabViewModel, int, IReadOnlyList, ReplacePreviewFileViewModel, ReplacePreviewMatchViewModel, ReplaceSummaryItem (+14 more)

### Community 361 - ".FindChild"
Cohesion: 0.10
Nodes (19): IReadOnlyList, Process, CancellationToken, Dictionary, Fact, JsonElement, McpClient, Task (+11 more)

### Community 362 - "FakeFileSystem"
Cohesion: 0.05
Nodes (25): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, FileStat, IFileSystemAccess (+17 more)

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

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.11
Nodes (14): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+6 more)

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
Cohesion: 0.07
Nodes (25): DirectoryInfo, IReadOnlyDictionary, Dictionary, FileSystemInfo, HashSet, IReadOnlyDictionary, long, DocumentFileContent (+17 more)

### Community 377 - "IDisposable"
Cohesion: 0.07
Nodes (25): Exclude, IDisposable, PngServer, CoreWebView2Settings, CancellationTokenSource, Fact, int, IPAddress (+17 more)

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
Nodes (40): CancellationToken, HttpClient, ILogger, int, IProgress, string, Task, TimeProvider (+32 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.25
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 385 - "UserContentTests"
Cohesion: 0.07
Nodes (21): Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, string, Uri (+13 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.12
Nodes (17): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func, HashSet (+9 more)

### Community 387 - "helpers.ts"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 388 - "LargeDocumentTests"
Cohesion: 0.18
Nodes (7): double, Fact, InlineData, int, Task, Theory, LargeDocumentTests

### Community 389 - "TestUiThread"
Cohesion: 0.21
Nodes (8): BlockingCollection, Fact, FakeDialogs, Task, BridgeSessionCustomCssTests, Action, Thread, TestUiThread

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
Cohesion: 0.14
Nodes (7): double, IReadOnlyList, ZoomLevels, Fact, InlineData, Theory, DisplaySettingsTests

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
Cohesion: 0.08
Nodes (27): HttpRequestException, SocketsHttpConnectionContext, SocketsHttpHandler, CancellationToken, Func, IPAddress, IReadOnlyCollection, Lock (+19 more)

### Community 398 - "UiLatencyProbe"
Cohesion: 0.10
Nodes (17): AutoResetEvent, Sampler, Stats, Action, bool, Dispatcher, DllImport, double (+9 more)

### Community 399 - ".Dispose"
Cohesion: 0.14
Nodes (11): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+3 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.06
Nodes (9): Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.IO, Folio.Core.Net, Folio.Core.Export, HtmlViewActivityKind (+1 more)

### Community 401 - "InstanceIdentityTests"
Cohesion: 0.31
Nodes (3): Fact, string, InstanceIdentityTests

### Community 402 - "markdownHelpers.ts"
Cohesion: 0.16
Nodes (9): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, EditPlan, imageMarkdown() (+1 more)

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.04
Nodes (62): JsonConverter, JsonSerializerOptions, Type, Utf8JsonReader, Utf8JsonWriter, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire (+54 more)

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
Cohesion: 0.14
Nodes (11): FileSnapshot, Buffer, CancellationToken, Count, FileShare, SafeFileHandle, Task, SharedFile (+3 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.04
Nodes (46): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2Find, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, Action, bool (+38 more)

### Community 410 - "TabDragTests"
Cohesion: 0.25
Nodes (3): Fact, Vector, TabDragTests

### Community 411 - "csv/table.ts"
Cohesion: 0.04
Nodes (57): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+49 more)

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

### Community 416 - "mermaidPolicy.ts"
Cohesion: 0.02
Nodes (145): ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue(), CLOBBER_PREFIX (+137 more)

### Community 417 - "PaneWindow"
Cohesion: 0.12
Nodes (12): RECT, Dispatcher, DllImport, Height, int, IntPtr, Process, Thread (+4 more)

### Community 418 - "FolderWatchTests"
Cohesion: 0.31
Nodes (5): FolderEntryChange, Fact, Func, string, FolderWatchTests

### Community 419 - ".Dispose"
Cohesion: 0.13
Nodes (3): Fact, Task, EditorWebViewTests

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

### Community 424 - "TabDragTracker"
Cohesion: 0.16
Nodes (12): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragDecision (+4 more)

### Community 425 - ".Run"
Cohesion: 0.06
Nodes (28): BitmapDecoder, BitmapPalette, MouseButton, PixelFormat, BitmapSource, Fact, ClipboardDibToPngTests, Fact (+20 more)

### Community 426 - "FakeDisplay"
Cohesion: 0.08
Nodes (30): CancellationToken, IReadOnlyList, Task, TimeSpan, DisplayOpenCommand, DisplayOpened, DisplayRenderReport, IDisplayHandler (+22 more)

### Community 427 - "CopyRichTextTests"
Cohesion: 0.22
Nodes (12): CancellationToken, Task, byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Func (+4 more)

### Community 428 - ".Decide"
Cohesion: 0.14
Nodes (14): double, int, ReadOnlySpan, string, DisplayCheck, DisplaySignal, DisplaySignalReading, DisplayVerdict (+6 more)

### Community 429 - "HtmlExportTests"
Cohesion: 0.20
Nodes (12): CancellationToken, Task, AssembledHtmlDocument, byte, DocumentTabViewModel, Fact, FakeDialogs, Func (+4 more)

### Community 430 - "ClipboardImageBlockTests"
Cohesion: 0.12
Nodes (14): int, ReadOnlySpan, uint, DibFile, byte, ReadOnlySpan, PngBlock, byte (+6 more)

### Community 431 - "WhatChanged"
Cohesion: 0.09
Nodes (9): HostChangeListener, ReloadInfo, ADR-0352, ADR-0821, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup (+1 more)

### Community 432 - "UiaDriver"
Cohesion: 0.10
Nodes (20): Application, ILogger, string, App, SnapElement, AutomationElement, CancellationToken, Func (+12 more)

### Community 433 - "DisplayEndpoint"
Cohesion: 0.23
Nodes (7): CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, DisplayEndpoint, DisplayOpenPayload

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.14
Nodes (18): string, Uri, UserContentHost, Editor, Fact, Func, Html, ITestOutputHelper (+10 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.13
Nodes (17): Envelope, TextEdit, TextRange, CancellationToken, ConcurrentDictionary, ConcurrentQueue, Dictionary, Func (+9 more)

### Community 436 - "GcPauseRecorder"
Cohesion: 0.07
Nodes (20): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, object, string (+12 more)

### Community 437 - "LatexSources"
Cohesion: 0.15
Nodes (8): GeneratedRegex, int, IReadOnlyList, ReadOnlySpan, Regex, LatexSources, Fact, LatexSourcesTests

### Community 438 - "DefaultAppViewModelTests"
Cohesion: 0.22
Nodes (7): FakeQuery, Fact, InlineData, RecordingLauncher, string, Theory, DefaultAppViewModelTests

### Community 439 - "PdfViewTests"
Cohesion: 0.12
Nodes (20): Pdf, KeyEventArgs, ListBox, MouseButtonEventArgs, string, LatexErrorPanel, DependencyObject, Editor (+12 more)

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
Cohesion: 0.14
Nodes (11): ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func, HashSet, ILogger (+3 more)

### Community 445 - "CrashDiagnosticsTests"
Cohesion: 0.13
Nodes (12): int, string, StringBuilder, UTF8Encoding, CrashReport, CrashReportInfo, Exception, Fact (+4 more)

### Community 446 - "CommandRegistry"
Cohesion: 0.04
Nodes (47): ICommand, DelegateCommand, CancellationToken, Func, IReadOnlyList, Task, CommandPaletteViewModel, PaletteItem (+39 more)

### Community 447 - "ShellActivation"
Cohesion: 0.06
Nodes (27): ShowPlan, CommandPaletteWindowPresenter, QuickOpenWindowPresenter, int, IReadOnlyList, long, Task, TaskCompletionSource (+19 more)

### Community 448 - ".StartAsync"
Cohesion: 0.11
Nodes (23): Fact, string, Task, ContentPolicyTests, Func, Task, TimeSpan, Action (+15 more)

### Community 449 - "ExportResources"
Cohesion: 0.16
Nodes (15): Charset, CancellationToken, Css, Dictionary, HashSet, IReadOnlyList, long, string (+7 more)

### Community 450 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.12
Nodes (12): IEnumerable, IReadOnlyCollection, IReadOnlyList, KeyValuePair, BackgroundPrimaryLaunch, IEnumerable, StringBuilder, WindowsCommandLine (+4 more)

### Community 451 - "Win32ClipboardWriter"
Cohesion: 0.19
Nodes (8): int, IReadOnlyList, LibraryImport, MarshalAs, nint, uint, ClipboardBlock, Win32ClipboardWriter

### Community 452 - "Win32ClipboardReader"
Cohesion: 0.15
Nodes (9): RawImage, Func, int, LibraryImport, MarshalAs, uint, Win32ClipboardReader, ClipboardAttempt (+1 more)

### Community 453 - ".Write"
Cohesion: 0.05
Nodes (31): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+23 more)

### Community 454 - "EditorHostContext"
Cohesion: 0.08
Nodes (19): LatexServices, EditorSettings, ThemeInfo, DocumentTabViewModel, Task, IDocumentLinkOpener, bool, double (+11 more)

### Community 455 - "Folio.Snap"
Cohesion: 0.13
Nodes (8): Folio.Snap.Tests, Folio.Snap, int, string, ErrorCodes, IpcProtocol, MessageTypes, ChromeGuard

### Community 456 - ".Create"
Cohesion: 0.11
Nodes (14): DiskState, ReadOnlyReason, int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact (+6 more)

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
Cohesion: 0.08
Nodes (22): FakeAutomation, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, ConcurrentQueue (+14 more)

### Community 462 - "nodes.ts"
Cohesion: 0.12
Nodes (17): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+9 more)

### Community 463 - "TemplatePartNames"
Cohesion: 0.17
Nodes (8): SizeChangedEventArgs, bool, ButtonBase, DependencyObject, Dictionary, TemplatePartNames, Fact, TemplatePartNamesTests

### Community 464 - "TabColorTests"
Cohesion: 0.08
Nodes (23): Brush, IMultiValueConverter, SolidColorBrush, CultureInfo, Dictionary, Type, TabColorBrushConverter, TabColorBrushes (+15 more)

### Community 465 - "RenderProbe"
Cohesion: 0.13
Nodes (12): BitmapInfoHeader, Centre, Share, ProbeReading, byte, IReadOnlyList, LibraryImport, TimeSpan (+4 more)

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.14
Nodes (8): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, string, TimeSpan, DocumentChangeStateMachineTests, MachineHarness

### Community 467 - ".RewriteAsync"
Cohesion: 0.23
Nodes (10): Import, Seen, Css, Fact, Func, InlineData, Task, Theory (+2 more)

### Community 468 - ".Post"
Cohesion: 0.13
Nodes (9): bool, HashSet, ILogger, IReadOnlyCollection, NotifyCollectionChangedEventArgs, Pending, WaitTracker, SettingsChangedEventArgs (+1 more)

### Community 469 - "RequestBlocker"
Cohesion: 0.06
Nodes (26): Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2DownloadStartingEventArgs, CoreWebView2Environment, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs (+18 more)

### Community 470 - "IDefaultAppsLauncher"
Cohesion: 0.15
Nodes (9): Uri, DefaultAppStartup, ShellDefaultAppsLauncher, TestAssociationQuery, TestDefaultAppsLauncher, Uri, IDefaultAppsLauncher, Uri (+1 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.05
Nodes (38): HoldAt, JsonSerializerContext, BridgeJsonContext, IpcJsonContext, Dictionary, GeneratedRegex, int, IReadOnlyDictionary (+30 more)

### Community 474 - "markdown/table.ts"
Cohesion: 0.21
Nodes (19): Pos, Alignment, alignmentOf(), cellSpans(), delimiterCell(), displayWidth(), findTable(), formatRows() (+11 more)

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "IClipboard"
Cohesion: 0.18
Nodes (9): Task, TimeSpan, ClipboardImage, ClipboardRichText, ClipboardUnavailableException, IClipboard, IOException, Task (+1 more)

### Community 478 - "ExportCss"
Cohesion: 0.25
Nodes (6): End, Func, string, StringBuilder, Task, ExportCss

### Community 479 - "EditorViewState"
Cohesion: 0.18
Nodes (6): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates

### Community 480 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 481 - "EncodingAndLineEndingTests"
Cohesion: 0.13
Nodes (10): Label, Encoding, Id, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task (+2 more)

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.20
Nodes (8): int, string, UserContentScripts, Fact, InlineData, string, Theory, UserContentScriptsTests

### Community 484 - "InterfaceScaling"
Cohesion: 0.21
Nodes (8): DependencyProperty, double, Lock, Window, BaseSize, InterfaceScaling, Fact, InterfaceScaleTests

### Community 486 - "IRegistryAccess"
Cohesion: 0.08
Nodes (19): Guid, IReadOnlyList, string, ExplorerPreviewRegistration, ExplorerPreviewResult, IRegistryAccess, RegistryData, RegistryValueType (+11 more)

### Community 488 - ".Choose"
Cohesion: 0.18
Nodes (9): Left, IReadOnlyList, string, TestMonitor, Fact, InlineData, Theory, TestMonitorTests (+1 more)

### Community 493 - "DocumentTabControl"
Cohesion: 0.09
Nodes (18): ContextMenuEventArgs, DpiScale, MouseEventArgs, bool, DependencyObject, DependencyProperty, double, FrameworkElement (+10 more)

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
Nodes (83): ClipboardRichSelectionResult, ExportImage, RichClipboardImage, CleanedSelection, cleanSelection(), CODE_FONT_CLASSES, codeTokenStyle(), finish() (+75 more)

### Community 499 - "SettingsWindow"
Cohesion: 0.15
Nodes (7): DependencyObject, EventArgs, KeyEventArgs, PropertyChangedEventArgs, RoutedEventArgs, TextBox, SettingsWindow

### Community 501 - ".Rich_text_written_while_the_clipboard_is_held_briefly_puts_html_rtf_and_text_after_the_hold"
Cohesion: 0.28
Nodes (7): Task, Fact, Func, ITestOutputHelper, Task, TimeSpan, WpfClipboardWriteTests

### Community 502 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+7 more)

### Community 503 - "UpdateOffer"
Cohesion: 0.18
Nodes (13): Action, CancellationToken, IReadOnlyList, Task, IUpdateService, UpdateOffer, AppViewModel, bool (+5 more)

### Community 504 - "ClipboardHolder"
Cohesion: 0.21
Nodes (9): DllImport, Exception, ManualResetEventSlim, MarshalAs, nint, Stopwatch, Thread, TimeSpan (+1 more)

### Community 505 - "DisplayProtocolTests"
Cohesion: 0.10
Nodes (21): CancellationToken, IReadOnlyList, JsonTypeInfo, Task, TimeSpan, DisplayClient, DisplayTab, CancellationToken (+13 more)

### Community 506 - ".A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture"
Cohesion: 0.17
Nodes (9): ClipboardRichSelectionResult, RichClipboardImage, DependencyObject, Fact, IEnumerable, string, Task, RichClipboardPasteTests (+1 more)

### Community 507 - "Window"
Cohesion: 0.05
Nodes (46): CanExpand, Color, Visible, DisplayColor, ExpandName, HasPath, IsAutomatic, IsFile (+38 more)

### Community 508 - "EditorHarness"
Cohesion: 0.20
Nodes (11): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+3 more)

### Community 509 - "FakeConfirmation"
Cohesion: 0.18
Nodes (10): IConfirmation, Answer, ConfirmScreen, IReadOnlyList, FakeConfirmation, Answer, ConfirmScreen, IReadOnlyList (+2 more)

### Community 510 - "WelcomeInstallInfo"
Cohesion: 0.21
Nodes (8): string, FirstRunWelcome, WelcomeInstallInfo, Fact, InlineData, string, Theory, FirstRunWelcomeTests

### Community 511 - ".Open"
Cohesion: 0.21
Nodes (12): Call, CancellationToken, Fact, Func, IProgress, IReadOnlyList, Task, TaskCompletionSource (+4 more)

### Community 512 - ".ConnectAsync"
Cohesion: 0.30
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

### Community 516 - "PrintDocumentView"
Cohesion: 0.06
Nodes (35): COMException, Action, bool, byte, CancellationToken, CoreWebView2, CoreWebView2Controller, CoreWebView2Environment (+27 more)

### Community 517 - "SemanticVersion"
Cohesion: 0.18
Nodes (6): IComparable, IEquatable, GeneratedRegex, Regex, string, SemanticVersion

### Community 518 - "TestUpdateService"
Cohesion: 0.11
Nodes (17): Action, bool, CancellationToken, Func, ILogger, int, string, Task (+9 more)

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "PreviewHandlerProcessTests"
Cohesion: 0.17
Nodes (7): BitmapSource, Color, BitmapSource, Color, DllImport, TimeSpan, PreviewHandlerProcessTests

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
Cohesion: 0.14
Nodes (12): Detail, Control, Text, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs (+4 more)

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 528 - "ComStream"
Cohesion: 0.24
Nodes (8): CancellationToken, Guid, long, nint, uint, ulong, ComStream, StatStg

### Community 529 - ".TearOffPlacement"
Cohesion: 0.16
Nodes (7): TabDragCompletedEventArgs, IReadOnlyList, Point, Size, Vector, ITabDropShell, TabDropHandler

### Community 530 - "LoopbackHttpServer"
Cohesion: 0.19
Nodes (8): Body, Head, TcpClient, CancellationTokenSource, Func, Task, TcpListener, LoopbackHttpServer

### Community 531 - "0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports"
Cohesion: 0.29
Nodes (6): 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports, Alternatives considered, Consequences, Context, Decision, References

### Community 532 - "IAutomationHandler"
Cohesion: 0.34
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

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

### Community 537 - "Native"
Cohesion: 0.18
Nodes (9): char, Dictionary, int, LibraryImport, MarshalAs, nint, uint, Native (+1 more)

### Community 538 - "PrintDocumentRequest"
Cohesion: 0.14
Nodes (15): PageReplacement, CancellationToken, Task, IDocumentPrinter, PdfPrintRequest, PdfRenderResult, PrintDocumentRequest, PrintResult (+7 more)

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

### Community 545 - "Folio.Core.Session"
Cohesion: 0.06
Nodes (15): Folio.ViewModels.TabColors, Folio.Core.Diagnostics, Folio.Core.Tests.Session, Folio.Core.Tests.TabColors, Folio.Core.Tests.Diagnostics, Folio.ViewModels.Session, Folio.App.Wpf.TabColors, Folio.Core.TabColors (+7 more)

### Community 546 - "TestOutputLogger"
Cohesion: 0.17
Nodes (9): ILogger, EventId, Exception, Func, IDisposable, ITestOutputHelper, LogLevel, Stopwatch (+1 more)

### Community 547 - "ViewSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, ViewSettingsTests

### Community 548 - "themes.spec.ts"
Cohesion: 0.14
Nodes (7): FIXTURES, open(), payload(), ADR-0234, ADR-0270, ADR-0272, ADR-0815

### Community 549 - "VelopackUpdateService"
Cohesion: 0.12
Nodes (15): Action, bool, CancellationToken, ILogger, Lock, Task, VelopackAsset, VelopackUpdateService (+7 more)

### Community 550 - "UpdateFeed"
Cohesion: 0.18
Nodes (9): GeneratedRegex, Regex, string, Uri, UpdateFeed, Fact, InlineData, Theory (+1 more)

### Community 551 - "IpcException"
Cohesion: 0.21
Nodes (12): AutomationConnectionRefusedException, AutomationException, AutomationUnavailableException, DisplayException, DisplayUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException (+4 more)

### Community 552 - ".Decode"
Cohesion: 0.14
Nodes (9): IReadOnlyDictionary, JsonElement, BridgeException, int, DecodeResult, EnvelopeCodec, ErrorCode, ErrorCodeJsonConverter (+1 more)

### Community 553 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, short, uint (+4 more)

### Community 554 - "ThemeService"
Cohesion: 0.15
Nodes (10): Dispatcher, bool, ILogger, string, UserPreferenceChangedEventArgs, ThemeService, IThemeService, ThemeVariant (+2 more)

### Community 555 - "UpdateDownloadTests"
Cohesion: 0.17
Nodes (9): CancellationToken, Action, CancellationToken, Exception, Fact, Task, TaskCompletionSource, GatedDownload (+1 more)

### Community 556 - "RecentStoreOptions"
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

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
Cohesion: 0.16
Nodes (10): FakePrinter, byte, DocumentTabViewModel, Fact, FakePage, InlineData, string, Task (+2 more)

### Community 561 - ".WaitForRegion"
Cohesion: 0.10
Nodes (20): Item, AutomationElement, CancellationToken, Fact, Id, MenuItem, Report, string (+12 more)

### Community 562 - "UninstallCleanupTests"
Cohesion: 0.23
Nodes (7): Action, TimeSpan, UninstallCleanup, UninstallCleanupResult, Dictionary, Fact, UninstallCleanupTests

### Community 563 - "UserControl"
Cohesion: 0.20
Nodes (9): DetailsLabel, HasDetails, RevealError, ShowDetailsCommand, UserControl, VisibleWhen, Detail, DismissCommand (+1 more)

### Community 564 - "NativeClipboard"
Cohesion: 0.32
Nodes (6): DllImport, IntPtr, MarshalAs, uint, NativeClipboard, UIntPtr

### Community 565 - "ContentZoomTests"
Cohesion: 0.19
Nodes (4): DocumentTabViewModel, Fact, Task, ContentZoomTests

### Community 566 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 567 - "IWorkspaceFileSystem"
Cohesion: 0.08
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
Cohesion: 0.05
Nodes (39): Frames, IAsyncLifetime, PayloadChars, Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan (+31 more)

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "DefaultAppBanner"
Cohesion: 0.15
Nodes (7): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, BannerPeer, DefaultAppBanner, UserControl

### Community 576 - "FakeUpdateService"
Cohesion: 0.17
Nodes (13): ExitWrites, Offer, Restart, Action, CancellationToken, Fact, Func, InlineData (+5 more)

### Community 577 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 578 - "Folio.PreviewHandler.Tests.Infrastructure"
Cohesion: 0.13
Nodes (6): Folio.PreviewHandler.Tests.Infrastructure, Folio.PreviewHandler.Tests, Dispatcher, Thread, ComThread, TestPaths

### Community 579 - "DisplayCheckTests"
Cohesion: 0.30
Nodes (4): Fact, InlineData, Theory, DisplayCheckTests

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
Cohesion: 0.11
Nodes (13): CoreWebView2WebResourceResponse, bool, CancellationToken, Color, CoreWebView2Controller, CoreWebView2Environment, CoreWebView2WebMessageReceivedEventArgs, CoreWebView2WebResourceRequestedEventArgs (+5 more)

### Community 584 - "TabColorService"
Cohesion: 0.12
Nodes (13): Dictionary, IEnumerable, IReadOnlyDictionary, object, RepositoryColors, bool, Dictionary, Func (+5 more)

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
Cohesion: 0.21
Nodes (6): IReadOnlyList, string, FileAssociations, FileTypeRegistration, RegistryEntry, FileAssociationSettings

### Community 589 - "BridgeSessionFocusTests"
Cohesion: 0.32
Nodes (7): DocumentTabViewModel, Fact, FakeDialogs, Func, Task, TempDir, BridgeSessionFocusTests

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "FakeDropShell"
Cohesion: 0.16
Nodes (7): Placement, Point, Size, Window, FakeDropShell, FakeLocator, LiveLocator

### Community 592 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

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
Nodes (29): Folio.UiTests, TimeSpan, CopyRichTextTests, TimeSpan, DisplayAwakeFixture, EditorTests, CancellationToken, Fact (+21 more)

### Community 602 - "AutomationCaptureTests"
Cohesion: 0.16
Nodes (11): Int32Rect, NativeRect, BitmapSource, CancellationToken, Color, Fact, FrameworkElement, NativeRect (+3 more)

### Community 603 - "TempDirectory"
Cohesion: 0.18
Nodes (3): Lazy, TempDirectory, TestFiles

### Community 604 - "FakeDispatcher"
Cohesion: 0.26
Nodes (6): Action, CountingDispatcher, Action, Lock, Queue, FakeDispatcher

### Community 605 - ".RunIntegrationHook"
Cohesion: 0.31
Nodes (5): Action, ILogger, VelopackStartup, Task, VelopackApp

### Community 606 - "syntaxMark.ts"
Cohesion: 0.19
Nodes (11): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+3 more)

### Community 607 - "LauncherProcessTests"
Cohesion: 0.20
Nodes (9): ProcessStartInfo, Fact, Name, Result, string, TimeSpan, LauncherProcessTests, Result (+1 more)

### Community 608 - ".SaveAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, IReadOnlyList, string, Task, SaveBatch

### Community 609 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.08
Nodes (26): 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats, 5.10 General (+18 more)

### Community 610 - "FakeReporter"
Cohesion: 0.22
Nodes (5): IReporter, ShowDialog, Message, FakeReporter, SilentReporter

### Community 611 - ".Parse"
Cohesion: 0.18
Nodes (8): InlineValue, char, IReadOnlyList, Name, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 612 - "FakeTimeProvider"
Cohesion: 0.25
Nodes (6): DateTimeOffset, ITimer, TimerCallback, TimeSpan, FakeTimeProvider, FakeTimer

### Community 613 - "monacoSetup.ts"
Cohesion: 0.10
Nodes (21): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+13 more)

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - "Host"
Cohesion: 0.25
Nodes (4): Func, IDisposable, IReadOnlyList, Host

### Community 616 - "DefaultAppsTests"
Cohesion: 0.21
Nodes (6): Dictionary, Fact, string, SupportedOSPlatform, DefaultAppsTests, FakeAssociationQuery

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.22
Nodes (8): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Amendment (2026-12-11, folio-00c), Amendment 2 (2026-12-11, folio-00c: the remaining stall was one layout pass, not the deliveries), Context, Decision, Measured, References

### Community 618 - "HtmlDocumentExportTests"
Cohesion: 0.27
Nodes (8): byte, DocumentTabViewModel, Fact, SaveFileRequest, string, Task, TestApp, HtmlDocumentExportTests

### Community 619 - "required"
Cohesion: 0.18
Nodes (11): chunkChars, defaultTimeoutMs, maxConcurrentTransfers, maxIdLength, maxMessageBytes, maxTransferChars, transferIdleTimeoutMs, ProtocolConstants (+3 more)

### Community 620 - "HandlerServer"
Cohesion: 0.18
Nodes (8): DllImport, Guid, Process, StrategyBasedComWrappers, string, TimeSpan, uint, HandlerServer

### Community 621 - "AppPaths"
Cohesion: 0.12
Nodes (13): ILogger, CancellationToken, ILogger, STAThread, Program, Func, string, AutomationLaunchPolicy (+5 more)

### Community 622 - "WindowsTextScale"
Cohesion: 0.19
Nodes (8): bool, double, Guid, ILogger, LibraryImport, string, UserPreferenceChangedEventArgs, WindowsTextScale

### Community 623 - "Program"
Cohesion: 0.29
Nodes (6): IReadOnlyList, string, Task, TimeSpan, Program, SnapOptions

### Community 624 - "ChromeGuardTests"
Cohesion: 0.27
Nodes (7): Fact, int, Task, ChromeGuardTests, Action, Func, Task

### Community 625 - "UserControl"
Cohesion: 0.17
Nodes (11): CheckAgainCommand, DontAskAgainCommand, IsOffer, IsWaiting, MakeDefaultCommand, NoticeDetail, NoticeMessage, UserControl (+3 more)

### Community 626 - "ShellKeyMap"
Cohesion: 0.18
Nodes (11): bool, FrozenDictionary, FrozenSet, HashSet, int, IReadOnlySet, long, AcceleratorKey (+3 more)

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

### Community 633 - "RecoveryBanner"
Cohesion: 0.17
Nodes (6): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, BannerPeer, RecoveryBanner

### Community 634 - ".Find_in_Files_searches_the_folder_lists_results_by_file_and_opens_a_match_at_its_line"
Cohesion: 0.23
Nodes (7): AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan, FindInFilesTests

### Community 635 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 636 - ".Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file"
Cohesion: 0.27
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, QuickOpenTests

### Community 637 - ".Dispose"
Cohesion: 0.12
Nodes (5): Offering, ValueTask, DocumentTabViewModel, WindowViewModel, Fixture

### Community 638 - "PreviewTheme"
Cohesion: 0.18
Nodes (7): B, G, R, string, PreviewTheme, InlineData, Theory

### Community 639 - "SessionJson"
Cohesion: 0.07
Nodes (19): JsonNode, JsonObject, JsonSerializerOptions, ReadOnlySpan, string, SessionJson, int, SessionModel (+11 more)

### Community 640 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 641 - ".RunAsync"
Cohesion: 0.24
Nodes (11): Action, CancellationToken, Task, ExternalProcessExit, ExternalProcessRunner, ExternalProcessStart, IExternalProcessRunner, StreamReader (+3 more)

### Community 642 - "6. Bridge v1 protocol"
Cohesion: 0.15
Nodes (13): 6.10 Export to PDF and Print (SPEC 5.8, M6, folio-u6y.1, ADR 0610 to 0612; HTML documents folio-hgo, ADR 0613), 6.11 Copy as Rich Text (SPEC 5.8, M6, folio-u6y.3, ADR 0620 to 0622), 6.12 Content zoom and interface size (M7, folio-4x5.16, ADR 0734), 6.1 Transport, 6.2 Envelope, 6.3 Versioning and compatibility, 6.4 Origin checks (both ends), 6.5 Size limits and chunking (+5 more)

### Community 643 - "fragment.ts"
Cohesion: 0.36
Nodes (7): findFragmentHeading(), FragmentRevealDeps, FragmentTarget, matchFragment(), revealFragment(), ADR-0284, doc

### Community 644 - "DefaultAppBannerTests"
Cohesion: 0.15
Nodes (9): DependencyObject, Dictionary, Fact, FrameworkElement, string, Uri, DefaultAppBannerTests, NoLauncher (+1 more)

### Community 645 - "EventArgs"
Cohesion: 0.24
Nodes (7): EventArgs, EditorActionEventArgs, OutlineToggleEventArgs, PreviewHeadingRevealEventArgs, HtmlFindEventArgs, DocumentChangeCause, DocumentChangedEventArgs

### Community 646 - ".Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again"
Cohesion: 0.29
Nodes (5): Rectangle, Fact, int, Window, SettingsWindowPlacementTests

### Community 647 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 648 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 649 - "UpdateDownloadViewModel"
Cohesion: 0.12
Nodes (9): GatedDownload, bool, CancellationTokenSource, int, IRelayCommand, UpdateDownloadState, UpdateDownloadViewModel, WindowViewModel (+1 more)

### Community 650 - "0830-latex-export-and-print-use-the-compiled-pdf.md"
Cohesion: 0.04
Nodes (43): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References, 0201. LaTeX is back in scope, Consequences, Context, Decision (+35 more)

### Community 651 - "EditorFocusTests"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 652 - ".The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes"
Cohesion: 0.45
Nodes (5): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests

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
Cohesion: 0.11
Nodes (9): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, string, FindInFilesPanel, PanePeer (+1 more)

### Community 657 - "UserControl"
Cohesion: 0.15
Nodes (12): CancelCommand, IsDownloading, IsFinished, Percent, PercentText, ShowsProgress, Progress, UserControl (+4 more)

### Community 658 - "StatusZoomButton"
Cohesion: 0.25
Nodes (8): EncodingDisplay, IsZoomed, LineEndingDisplay, ZoomDisplay, StatusEncodingButton, StatusLineEndingButton, StatusZoomButton, Button

### Community 659 - "KeyDecision"
Cohesion: 0.27
Nodes (3): ItemCollection, MenuItem, KeyDecision

### Community 660 - "OwnedWindowCaptureTests"
Cohesion: 0.21
Nodes (7): double, Fact, Func, int, string, Task, OwnedWindowCaptureTests

### Community 661 - "Folio.slnx"
Cohesion: 0.14
Nodes (12): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, xunit.v3.mtp-v2 (+4 more)

### Community 662 - "StalledTimerClock"
Cohesion: 0.11
Nodes (14): DateTimeOffset, FakeClock, ITimer, long, TimerCallback, TimeSpan, ValueTask, NeverTimer (+6 more)

### Community 663 - ".Parse"
Cohesion: 0.31
Nodes (5): Descriptors, IEnumerable, IReadOnlyList, Url, ExportSrcSet

### Community 664 - "DisplayProtocol"
Cohesion: 0.31
Nodes (6): int, string, TimeSpan, DisplayProtocol, ErrorCodes, MessageTypes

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

### Community 673 - ".ConnectAsync"
Cohesion: 0.07
Nodes (36): ClientPid, Request, JsonTypeInfo, Task, bool, CancellationToken, Func, IReadOnlyList (+28 more)

### Community 674 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.29
Nodes (6): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Amendment 2026-12-10 (folio-53e), Amendment 2026-12-12 (folio-64r), Consequences, Context, Decision

### Community 675 - ".Build"
Cohesion: 0.16
Nodes (8): DockPanel, UIElement, AutomationPeer, Border, TextBox, ToggleButton, UIElement, IsolatedFindBar

### Community 676 - ".RunAsync"
Cohesion: 0.08
Nodes (27): CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, SemaphoreSlim, Task, TimeSpan, WebViewDocumentPrinter (+19 more)

### Community 677 - "Contributing to Folio"
Cohesion: 0.25
Nodes (8): Before you write code, Conduct, Contributing to Folio, Licensing of contributions, Pull request checklist, Run the checks, The rules for a pull request, Ways to help

### Community 678 - "DisplayScale"
Cohesion: 0.16
Nodes (7): bool, double, EventArgs, Lock, DisplayScale, IWindowsTextScale, FakeTextScale

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.14
Nodes (12): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified, 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Alternatives considered, Consequences (+4 more)

### Community 680 - "ConsoleAndDialogReporter"
Cohesion: 0.47
Nodes (3): bool, ConsoleAndDialogReporter, TextWriter

### Community 681 - "FileChangeMonitorDependencyWatcher"
Cohesion: 0.10
Nodes (15): Action, Dictionary, IDisposable, object, Task, ValueTask, FileChangeMonitorDependencyWatcher, ILatexDependencyWatcher (+7 more)

### Community 682 - "Folio user guide"
Cohesion: 0.13
Nodes (15): Accessibility, Diff view, Export, print and copy, File Explorer preview pane, Find and Replace, Folders, Quick Open, Find in Files and outline, Folio user guide, LaTeX (+7 more)

### Community 683 - "TabColorStore"
Cohesion: 0.13
Nodes (14): Action, bool, Dictionary, Exception, IEnumerable, int, IReadOnlyList, JsonNode (+6 more)

### Community 684 - "0520. Workspace tree: what it lists, how it filters, and how it follows the active tab"
Cohesion: 0.33
Nodes (5): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References

### Community 685 - ".Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts"
Cohesion: 0.31
Nodes (5): AutomationElement, Fact, string, Window, HtmlPreviewUiTests

### Community 686 - "Folio 0.9.7 beta"
Cohesion: 0.29
Nodes (6): Changed, Fixed, Folio 0.9.7 beta, Good to know, Install, New

### Community 687 - "folio on PATH (folio-4x5.3)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, folio on PATH (folio-4x5.3), Known issues, Package (version `0.0.1-local.20261211061700`, with the launcher)

### Community 688 - "SuspensionTests"
Cohesion: 0.40
Nodes (4): Fact, Task, TimeSpan, SuspensionTests

### Community 689 - "Folio"
Cohesion: 0.12
Nodes (17): Build from source, Command line, Documentation, Download, Folio, How this was built, Keyboard shortcuts, Known limits (+9 more)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.06
Nodes (31): Built, Built, Built, Built, Built, Copy rendered selection as rich text (folio-u6y.3), Decisions, Decisions (+23 more)

### Community 692 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 694 - "KnownFolders"
Cohesion: 0.39
Nodes (4): Guid, LibraryImport, SupportedOSPlatform, KnownFolders

### Community 695 - "PathPolicy"
Cohesion: 0.24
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
Cohesion: 0.26
Nodes (5): int, LibraryImport, MarshalAs, uint, ProcessIntegrity

### Community 700 - "WindowsAssociationQuery"
Cohesion: 0.31
Nodes (4): int, LibraryImport, uint, WindowsAssociationQuery

### Community 701 - "0712. MCP tool schemas and error shapes"
Cohesion: 0.40
Nodes (4): 0712. MCP tool schemas and error shapes, Consequences, Context, Decision

### Community 702 - "0828-tex-file-association-toggle-returns.md"
Cohesion: 0.05
Nodes (31): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31), 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download, Alternatives considered, Consequences (+23 more)

### Community 703 - "Folio.Core.Paths"
Cohesion: 0.04
Nodes (30): Folio.Core.Tests.Ipc, Folio.Core.Tests.Mcp, Folio.Core.Tests.CommandLine, Folio.App.Wpf.Updates, Folio.Core.Tests.Recent, Folio.Core.Paths, Folio.Core.Mcp, Folio.Core.Tests.Logging (+22 more)

### Community 704 - "index.ts"
Cohesion: 0.19
Nodes (15): ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), addTaskMarkers(), checkboxOf() (+7 more)

### Community 705 - "enum"
Cohesion: 0.25
Nodes (8): editor, outline, preview, whatChanged, PageRegion, description, enum, type

### Community 706 - "M8 Hardening  (status: gate passed, tag m8, 2026-12-12; sections below the gate entry are per task)"
Cohesion: 0.03
Nodes (58): Accessibility pass (folio-8gx.2), Automatic reload test (folio-efz), Clipboard busy (folio-9om), Clipboard writes without a freeze (folio-264), Code signing preparation (folio-uuf), Concurrent waiting launches test: pipe connects held the thread pool (folio-n1f), Crash handler (folio-8gx.3), Dark PDF page colour (folio-eat) (+50 more)

### Community 707 - "bridge/protocol.ts"
Cohesion: 0.02
Nodes (96): ADR-0024, ADR-0244, ADR-0407, ADR-0825, ApplyEditsReason, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload (+88 more)

### Community 708 - "Program"
Cohesion: 0.33
Nodes (4): Folio.Cli.TestEditor, LibraryImport, string, Program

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
Cohesion: 0.18
Nodes (11): DataContext.IsFiltering, Row.Breadcrumb, Row.Glyph, Row.Label, Breadcrumb, Glyph, Icon, Label (+3 more)

### Community 715 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 716 - "0734. Content zoom for every view of a tab, interface size for the shell, Windows text size"
Cohesion: 0.22
Nodes (9): 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size, 1. Content zoom: one zoom per tab, for every view of it, 2. Interface size, 3. Windows text size, 4. Settings window, Consequences, Context, Decision (+1 more)

### Community 717 - "0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors"
Cohesion: 0.22
Nodes (9): 0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors, Alternatives considered, Automatic repository colors (setting, per run, never saved), Consequences, Context, Decision, Dialog (the only editing UI), Model (Core, `Folio.Core.TabColors`) (+1 more)

### Community 718 - "UpdateDownloadBar"
Cohesion: 0.22
Nodes (5): AutomationPeer, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, UpdateDownloadBar

### Community 719 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 720 - "0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH"
Cohesion: 0.25
Nodes (7): 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH, Alternatives considered, Amendment (2026-12-11, folio-4x5.12, owner decision q15), Consequences, Context, Decision, References

### Community 721 - ".Register"
Cohesion: 0.25
Nodes (6): Dispatcher, ILogger, MethodImpl, string, TestCrashCommands, FolioCommand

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

### Community 728 - "Decision"
Cohesion: 0.04
Nodes (50): 0180. The Windows read-only attribute is file state, shown from the first paint, Consequences, Context, Decision, References, 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks, Alternatives considered, Consequences (+42 more)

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
Nodes (31): Background primary never takes focus (folio-cat), Built, Built, Built, Built, Built, Built, Decisions (+23 more)

### Community 741 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 742 - "nint"
Cohesion: 0.33
Nodes (9): byte, char, int, nint, uint, HighContrast, Msg, PaintStruct (+1 more)

### Community 743 - "construct"
Cohesion: 0.47
Nodes (4): construct(), escape(), inside(), open()

### Community 744 - "definitions"
Cohesion: 0.05
Nodes (41): crlf, css, dark, highContrast, host, lf, light, raw (+33 more)

### Community 745 - "Security policy"
Cohesion: 0.33
Nodes (6): Known and out of scope, Reporting a vulnerability, Security policy, Supported versions, What counts, What to expect

### Community 746 - "render"
Cohesion: 0.40
Nodes (5): main(), Image, Path, Renders Folio's icons from the SVG sources in assets/brand to multi-size .ico…, render()

### Community 747 - "Fixture"
Cohesion: 0.15
Nodes (9): ActivationWindow, IEnumerable, IReadOnlyDictionary, Menu, IInputElement, Menu, MenuItem, ValueTask (+1 more)

### Community 748 - "Folio.UiTests.csproj"
Cohesion: 0.33
Nodes (5): net10.0-windows, FlaUI.Core, FlaUI.UIA3, xunit.v3.mtp-v2, Microsoft.NET.Sdk

### Community 749 - "Code signing policy"
Cohesion: 0.33
Nodes (6): Code signing policy, How a release is signed, Privacy, Reporting a problem, Team roles, What is signed

### Community 750 - "editingHarness.ts"
Cohesion: 0.39
Nodes (8): SelectionLike, applyEdits(), Doc, offsetOf(), parse(), render(), source(), format()

### Community 751 - "0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content"
Cohesion: 0.40
Nodes (4): 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content, Consequences, Context, Decision

### Community 752 - "DllImport"
Cohesion: 0.36
Nodes (3): DllImport, IntPtr, MarshalAs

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

### Community 761 - "ComSecurity"
Cohesion: 0.31
Nodes (4): DllImport, Lazy, uint, ComSecurity

### Community 762 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 763 - "NarrowSearchBox"
Cohesion: 0.67
Nodes (4): SearchText, NarrowSearchBox, SearchBox, TextBox

### Community 764 - "Monaco"
Cohesion: 0.32
Nodes (4): ADR-0281, Monaco, TaskToggler, Edit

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

### Community 771 - "WindowsShellChangeNotifier"
Cohesion: 0.27
Nodes (5): int, LibraryImport, nint, uint, WindowsShellChangeNotifier

### Community 772 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 773 - "PreviewHandlerFactory"
Cohesion: 0.25
Nodes (3): Guid, StrategyBasedComWrappers, PreviewHandlerFactory

### Community 774 - "0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user"
Cohesion: 0.11
Nodes (17): 0736. Explorer preview pane for Markdown: an out-of-process COM local server with WebView2, opt-in per user, Alternatives considered, Amendment 1 (2026-12-11, folio-4x5.18): the handler runs at Low integrity, Amendment 2 (2026-12-11, folio-4x5.19): the preview follows Windows' light or dark mode, not Folio's theme, Consequences, Context, Decision, Decision (+9 more)

### Community 775 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 776 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 777 - "FindInFilesFileViewModel"
Cohesion: 0.39
Nodes (7): bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind

### Community 778 - ".A_frozen_browser_process_does_not_block_the_UI_thread_during_a_new_tabs_lifetime"
Cohesion: 0.25
Nodes (5): ValueTask, double, Fact, Task, WebViewThreadTests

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

### Community 789 - "0805. The HTML view's live reload pauses above the preview limit"
Cohesion: 0.40
Nodes (4): 0805. The HTML view's live reload pauses above the preview limit, Consequences, Context, Decision

### Community 790 - "LatexBuildFolderPrunerTests"
Cohesion: 0.12
Nodes (14): CancellationToken, FileStream, Task, TimeProvider, TimeSpan, CacheFileLock, DateTimeOffset, Fact (+6 more)

### Community 791 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.10
Nodes (18): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Amendment 2026-12-12 (folio-64r), Amendment 2026-12-16 (folio-s67), Consequences, Context, Decision, Measurements (+10 more)

### Community 792 - "Header"
Cohesion: 0.67
Nodes (3): Header, NavPane, DockPanel

### Community 793 - "Reset"
Cohesion: 0.18
Nodes (11): Row.HasTag, Row.IsChanged, Row.ResetCommand, Row.ResetName, Row.ResetToolTip, Row.UnavailableReason, Reset, Tag (+3 more)

### Community 794 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 795 - "UserControl"
Cohesion: 0.18
Nodes (10): AutomationName, CanJump, DiagnosticsSummary, IsError, Location, Summary, UserControl, Detail (+2 more)

### Community 796 - "WorkspaceTreeView"
Cohesion: 0.20
Nodes (5): DependencyProperty, ICommand, KeyEventArgs, WorkspaceTreeView, TreeView

### Community 797 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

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

### Community 802 - "ReleaseNotesViewer"
Cohesion: 0.25
Nodes (6): bool, Func, string, Task, Uri, ReleaseNotesViewer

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
Cohesion: 0.08
Nodes (24): [0.9.0] - 2026-12-12, [0.9.1] - 2026-12-13, [0.9.2] - 2026-12-13, [0.9.3] - 2026-12-13, [0.9.4] - 2026-12-13, [0.9.5] - 2026-12-13, [0.9.6] - 2026-12-14, [0.9.7] - 2026-12-16 (+16 more)

### Community 811 - "ItemPeer"
Cohesion: 0.20
Nodes (7): IInvokeProvider, ListBoxItemAutomationPeer, PatternInterface, ItemPeer, PatternInterface, DataItemPeer, TreeViewDataItemAutomationPeer

### Community 813 - "LatexProblemList"
Cohesion: 0.20
Nodes (7): ListBox, ListBoxAutomationPeer, AutomationPeer, Func, ItemAutomationPeer, LatexProblemList, ListPeer

### Community 814 - "FolioSettings"
Cohesion: 0.16
Nodes (19): double, int, long, AutosaveSettings, DefaultViewMode, DisplaySettings, EditorSettings, FolioSettings (+11 more)

### Community 815 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 816 - "ChoiceGroupPanel"
Cohesion: 0.18
Nodes (7): AutomationPeer, ChoiceGroupPanel, SettingText, SettingTextAutomationPeer, TextBlock, TextBlockAutomationPeer, WrapPanel

### Community 817 - "BridgeRecords.g.cs"
Cohesion: 0.06
Nodes (33): IReadOnlyDictionary, IReadOnlyList, ClipboardRichSelectionPayload, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload, ContentReadDataResult (+25 more)

### Community 818 - "0711. Display commands on the instance pipe: an additive "display" capability on protocol v1"
Cohesion: 0.40
Nodes (4): 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1, Consequences, Context, Decision

### Community 819 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 820 - ".RetryUntilStoppedAsync"
Cohesion: 0.43
Nodes (5): CancellationToken, Fact, Task, TimeSpan, PipeConnectThreadPoolTests

### Community 821 - "LatexBuildBar"
Cohesion: 0.25
Nodes (6): DependencyObject, DependencyPropertyChangedEventArgs, PropertyChangedEventArgs, string, UIElement, LatexBuildBar

### Community 822 - "M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M2 results, Known issues, M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)

### Community 823 - ".Create"
Cohesion: 0.29
Nodes (4): Gesture, Id, IEnumerable, IReadOnlyDictionary

### Community 824 - "ApplyReplaceButton"
Cohesion: 0.67
Nodes (3): Replace.CanApply, Replace.TotalsText, ApplyReplaceButton

### Community 825 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 826 - "First-run Welcome and opt-in PATH (folio-4x5.12)"
Cohesion: 0.50
Nodes (4): Built, First-run Welcome and opt-in PATH (folio-4x5.12), Not verified yet, Results (worktree agent run; the orchestrator has not re-run them)

### Community 827 - "FakeBuilds"
Cohesion: 0.29
Nodes (4): FakeBuild, ValueTask, FakeBuilds, Shell

### Community 828 - "SummaryList"
Cohesion: 0.67
Nodes (3): Replace.Summary, SummaryList, ListBox

### Community 829 - ".PdfFillColours"
Cohesion: 0.50
Nodes (3): B, G, R

### Community 830 - "Folio.Core.Documents"
Cohesion: 0.07
Nodes (12): Folio.Core.Tests.Changes, Folio.ViewModels.Search, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Search, Folio.Core.Changes, Folio.Core.Tests.Watching, Folio.Core.Text (+4 more)

### Community 831 - "Export an HTML document (folio-u6y.5)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, Export an HTML document (folio-u6y.5), Known issues, Results (2026-12-11, run by the agent; the orchestrator has not re-run them)

### Community 833 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 834 - ".Main"
Cohesion: 0.33
Nodes (4): Options, IReadOnlyList, STAThread, Options

### Community 835 - "0826. Update download progress: a bar under the menu, with Cancel"
Cohesion: 0.29
Nodes (6): 0826. Update download progress: a bar under the menu, with Cancel, Alternatives considered, Consequences, Context, Decision, References

### Community 836 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 837 - "TestEnvironment"
Cohesion: 0.14
Nodes (11): Fixture, Fact, Task, EditorTabOrderTests, DllImport, int, IntPtr, long (+3 more)

### Community 838 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 839 - "ProjectRoot.cs"
Cohesion: 0.33
Nodes (4): string, ProjectRoot, ProjectRootKind, ProjectRootResult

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

### Community 844 - "EditorHostOptions"
Cohesion: 0.32
Nodes (6): Func, int, string, TimeSpan, EditorHostOptions, ViewLabel

### Community 845 - "BitmapInfoHeader"
Cohesion: 0.33
Nodes (6): int, uint, ushort, BitmapInfoHeader, MonitorInfo, NativeRect

### Community 846 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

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

### Community 853 - "0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)"
Cohesion: 0.40
Nodes (5): 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR), Amendment (2026-12-11, folio-cat), Consequences, Context, Decision

### Community 854 - "Progress"
Cohesion: 0.10
Nodes (20): Blockers, Built, Built, Built, Decisions, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions), Deferred (+12 more)

### Community 855 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 858 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 859 - "0540. Quick Open scoring: subsequence match, best alignment, filename over folder"
Cohesion: 0.40
Nodes (5): 0540. Quick Open scoring: subsequence match, best alignment, filename over folder, Consequences, Context, Decision, References

### Community 861 - "0806. The host reads chunked page payloads as UTF-8 without pooled buffers"
Cohesion: 0.40
Nodes (4): 0806. The host reads chunked page payloads as UTF-8 without pooled buffers, Consequences, Context, Decision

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

### Community 871 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 872 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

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
Cohesion: 0.15
Nodes (12): Diagnostics, List, StringBuilder, Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests (+4 more)

### Community 880 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 881 - "0525. Opening a folder: the window's workspace, or a new window"
Cohesion: 0.50
Nodes (4): 0525. Opening a folder: the window's workspace, or a new window, Context, Decision, References

### Community 882 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 883 - "Intermittent ViewModels tests (folio-hks)"
Cohesion: 0.50
Nodes (4): Built, Intermittent ViewModels tests (folio-hks), Known issues, Results (worktree agent run; the orchestrator has not re-run them)

### Community 885 - "0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel"
Cohesion: 0.33
Nodes (5): 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel, Consequences, Context, Decision, References

### Community 887 - "0601. HTML export images: page tokens, embedded by the host under the preview's own rules"
Cohesion: 0.33
Nodes (5): 0601. HTML export images: page tokens, embedded by the host under the preview's own rules, Consequences, Context, Decision, Not verified

### Community 889 - "0819. Folio on winget"
Cohesion: 0.33
Nodes (5): 0819. Folio on winget, Consequences, Context, Decision, Findings (2026-12-12)

### Community 891 - "DefaultAppNotice"
Cohesion: 0.67
Nodes (3): App.DefaultApp, DefaultAppNotice, DefaultAppBanner

### Community 894 - "RecoveryNotice"
Cohesion: 0.67
Nodes (3): App.RecoveryNotice, RecoveryNotice, RecoveryBanner

### Community 895 - "Folio 0.9.2 beta"
Cohesion: 0.33
Nodes (5): Changed, Fixed, Folio 0.9.2 beta, Install, New

### Community 896 - "UpdateDownloadNotice"
Cohesion: 0.67
Nodes (3): App.UpdateDownload, UpdateDownloadNotice, UpdateDownloadBar

### Community 897 - "Row"
Cohesion: 0.67
Nodes (3): Row, FullPath, StackPanel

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

### Community 906 - "Node"
Cohesion: 0.40
Nodes (4): INotifyPropertyChanged, bool, IReadOnlyList, Node

### Community 907 - "0713. Render report: a `render.report` bridge request read from the preview DOM"
Cohesion: 0.40
Nodes (4): 0713. Render report: a `render.report` bridge request read from the preview DOM, Consequences, Context, Decision

### Community 910 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 911 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 913 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 914 - "Peer"
Cohesion: 0.40
Nodes (4): ItemAutomationPeer, Peer, TreeViewAutomationPeer, TreeViewItemAutomationPeer

### Community 917 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 921 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 922 - "0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows"
Cohesion: 0.40
Nodes (4): 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows, Consequences, Context, Decision

### Community 923 - "0804. HTML files above the preview limit open in the raw view"
Cohesion: 0.40
Nodes (4): 0804. HTML files above the preview limit open in the raw view, Consequences, Context, Decision

### Community 924 - "0810. A launch that cannot reach or become the primary says why when nobody can see stderr"
Cohesion: 0.40
Nodes (4): 0810. A launch that cannot reach or become the primary says why when nobody can see stderr, Consequences, Context, Decision

### Community 925 - ".GetPageRegionsAsync"
Cohesion: 0.50
Nodes (3): CancellationToken, PageRegionsAnswer, Task

### Community 928 - "Export to PDF and Print (folio-u6y.1)"
Cohesion: 0.40
Nodes (5): Built, Deferred (Beads follow-ups, discovered from folio-u6y.1), Export to PDF and Print (folio-u6y.1), Known issues, Results (2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 942 - "0245. Minimal page-to-host request helper"
Cohesion: 0.50
Nodes (3): 0245. Minimal page-to-host request helper, Amended at merge (2026-12-10), Decision

### Community 953 - "Description"
Cohesion: 0.67
Nodes (3): Row.Description, Description, SettingText

## Knowledge Gaps
- **3848 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+3843 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **51 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `List` connect `List` to `PrintDocumentView`, `RecoveryNoticeViewModel`, `LoopbackHttpServer`, `LatexPrintExportTests`, `Native`, `PrintDocumentRequest`, `.StartWatching`, `.WaitForRegion`, `HtmlFindViewModel`, `.RunAsync`, `RecordingTransport`, `FakeUpdateService`, `TabEditor`, `PdfPreviewView`, `.TryDelete`, `FindInFilesRun`, `BridgeEndpointTests`, `FakeDropShell`, `BridgeSession`, `SessionStore`, `FolioActivationWatcher`, `ReleaseNotesFlowTests`, `FakeReporter`, `SettingsViewModel`, `FakeTimeProvider`, `RecentStore`, `HtmlDocumentExportTests`, `FakeDialogs`, `DocumentTabViewModel`, `ChromeGuardTests`, `HtmlPreviewSessionTests`, `AppViewModel`, `FileChangeMonitor`, `SessionJson`, `.RunAsync`, `UiThreadMonitor`, `DocumentChangeStateMachine`, `JumpListService`, `Pipeline`, `SettingsStore`, `OwnedWindowCaptureTests`, `ChangeMonitorEngine`, `.OpenAndTabsAsync`, `UiStallSampler`, `.ConnectAsync`, `ForegroundWatcher`, `EngineHarness`, `UserStyleStoreTests`, `AutomationHost`, `CaptureNativeMethods`, `BridgeSessionContentTests`, `HtmlDocumentExport`, `HtmlNetworkPathTests`, `ClipboardRetryTests`, `.ComputeEdits`, `HtmlDocumentExportTests`, `SettingsCatalog`, `RecordingLoggerFactory`, `FrameworkImageWarmup`, `ReplaceInFilesTests`, `.Harness`, `JitMethodMap`, `WindowsRegistryAccess`, `FakeWindowManager`, `.FetchAsync`, `Fixture`, `FindInFilesEngineTests`, `SessionSnapshot`, `WorkspaceViewModelTests`, `SelfSaveSuppressor`, `LatexPreviewSessionTests`, `WelcomeViewModel`, `UserControl`, `.StartAsync`, `RootBuild`, `FakeBuilds`, `.PdfFillColours`, `FindInFilesViewModel`, `.OpenFolderAsync`, `WorkspaceTreeLister`, `.HasVisibleChild`, `TectonicLogParser`, `TabColorDialogViewModel`, `WorkspaceFileIndex`, `BridgeSessionDiffTests`, `ReplaceInFilesViewModel`, `GlobPattern`, `IDisposable`, `TextSearcher`, `QuickOpenViewModel`, `FuzzyMatcherTests`, `FileChangeMonitorTests`, `IWorkspaceShell`, `HtmlPreviewView`, `FolderWatchTests`, `UiaDriver`, `BridgeTestPage`, `GcPauseRecorder`, `RecordingLauncher`, `CommandRegistry`, `ShellActivation`, `ExportResources`, `BackgroundPrimaryLaunchTests`, `EditorHostContext`, `DocumentChangeStateMachineTests`, `.RewriteAsync`, `.Post`, `IDefaultAppsLauncher`, `InterfaceScaling`, `IRegistryAccess`, `.Open`?**
  _High betweenness centrality (0.110) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `EventArgs`, `HtmlPreviewSession`, `DisplaySettingsTests`, `Folio.Core.Preview`, `.TearOffPlacement`, `TabDragTests`, `.GetPageRegionsAsync`, `Folio.Core.Session`, `CopyRichTextTests`, `Folio.ViewModels.Shell`, `HtmlExportTests`, `PrintExportTests`, `HtmlPreviewTests`, `HtmlFindViewModel`, `ContentZoomTests`, `PdfViewTests`, `Folio.Core.Settings`, `BridgeSessionContentTests`, `.RunAsync`, `Folio.Core.Documents`, `FindInFilesViewModel`, `DisplayHost`, `MainWindow`, `.NewDocument`, `TabEditor`, `EditorHostContext`, `SessionCoordinator`, `.Create`, `TabColorService`, `.ApplyEdits`, `EditorWebView`, `DocumentEncoding`, `.Post`, `DialogService`, `.OpenDocumentAsync`, `SessionStore`, `TabColor`, `LatexPreviewSession`, `TabColorDialogViewModel`, `EditorViewState`, `Folio.Core.Bridge.Protocol`, `EncodingAndLineEndingTests`, `BridgeSessionHostEditRaceTests`, `TabColorTests`, `SettingsViewModel`, `.SaveAsync`, `BannerScene`, `WindowViewModel`, `Host`, `RenderReport`, `FakeDialogs`, `TextDocument`, `TabEditorTests`, `DocumentTabControl`, `.SaveAsync`, `ExternalChangeViewModel`, `AppViewModel`?**
  _High betweenness centrality (0.030) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `UpdateDownloadViewModel`, `JumpListService`, `WelcomeViewModel`, `AutosaveService`, `SettingsStore`, `IWorkspaceShell`, `PrintDocumentRequest`, `.Replace_preview_and_summary_render_with_named_rows_and_live_regions`, `Folio.Core.Session`, `FolderWatchTests`, `ReleaseNotesViewer`, `ThemeService`, `FolioSettings`, `ExternalChangeService`, `CommandRegistry`, `DisplayHost`, `EditorHostContext`, `.OpenFolderAsync`, `SessionCoordinator`, `TabColorService`, `ReplaceInFilesTests`, `.Register`, `.Post`, `BridgeSession`, `.OpenDocumentAsync`, `TabColor`, `IClipboard`, `TabColorDialogViewModel`, `UpdateOffer`, `SettingsViewModel`, `BannerScene`, `WindowViewModel`, `RecentStore`, `FakeDialogs`, `DocumentTabViewModel`, `List`, `FileChangeMonitor`, `IDisposable`, `WelcomeInstallInfo`?**
  _High betweenness centrality (0.028) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _3848 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.06060606060606061 - nodes in this community are weakly interconnected._
- **Should `Folio for AI agents: `folio mcp`` be split into smaller, more focused modules?**
  _Cohesion score 0.125 - nodes in this community are weakly interconnected._
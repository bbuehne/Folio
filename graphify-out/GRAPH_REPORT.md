# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 959 files · ~788,924 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 13506 nodes · 31251 edges · 664 communities (614 shown, 50 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 3017 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `15a2d289`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Build Spec: Folio, a Windows document viewer/editor
- SnapIntegrationTests
- compilerOptions
- Folio.Core.csproj
- .Compute
- generate-large.mjs
- devDependencies
- Folio: standing rules for agents
- ReferenceRulesTests
- 0009. Installer and updates: Velopack
- Execution plan
- M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)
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
- Third-Party Notices
- AGENTS.md
- playwright.config.ts
- bridge
- markdown/README.md
- render/README.md
- views/README.md
- vitest.config.ts
- largefile/README.md
- vite.config.ts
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
- WindowViewModel
- .RunAsync
- TabEditor
- CurrentUserPipeTests
- monacoAdapter.ts
- .NewIdentity
- CommandLineParserTests
- mapDraw.ts
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- EditorWebView
- client.ts
- .RestoreAsync
- SessionCoordinator
- .WriteAllBytes
- FindInFilesRun
- protocol.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeSession
- csv/table.ts
- Folio.Core.Paths
- Folio.ViewModels.Shell
- SettingsSchema
- toHast.ts
- blockPolicy.ts
- .OpenDocumentAsync
- SessionStore
- SnapStepTests
- preview.ts
- .LoadAsync
- DocumentTabControl
- TextDocument
- EncodingAndLineEndingTests
- properties
- StoreRecorder
- DocumentCodecTests
- .Find
- SettingsViewModel
- Window
- mermaidPolicy.ts
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- RenderResponse
- DocumentDataFilesTests
- .SaveAsync
- .NewDocument
- AutosaveTests
- main.ts
- BridgeMessages
- ExternalChangeViewModel
- AppViewModel
- CommandPaletteWindow
- Folio.Core.Documents
- docId
- WebViewBridgeTransport
- SessionCoordinatorTests
- .Split
- JumpListTests
- .Resolve
- DocumentEncoding
- MonitorInterop
- CommandTests
- SnapRunner
- dependencies
- Task
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- TestEnvironment
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- client.test.ts
- AutomationEndpoint
- harness.ts
- JumpListService
- Pipeline
- SessionJson
- AutosaveService
- decisions/README.md
- SettingsStore
- properties
- ChangeMonitorEngine
- .Update
- pageHost.test.ts
- .FetchTextAsync
- properties
- .Create
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- .FindChild
- UiLatencyProbe
- ForegroundWatcher
- highlight.ts
- SessionRestoreTests
- EngineHarness
- grammars.ts
- UserStyleStoreTests
- .RunMs
- IAutomationSurface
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
- map.test.ts
- AutosaveStatusViewModel
- FakeFileSystem
- TransferRef
- DiffView
- ThreadCpuClock
- BridgeSessionContentTests
- asyncBlockHost.ts
- EditorHostContext
- PasteImageTests
- GcPauseRecorder
- UiaDriver
- MainWindow
- .ComputeEdits
- BackgroundPrimaryProcess
- ForwardedShortcut
- ReplaceRenameCollisionTests
- .Of
- FileChangeMonitor
- AutomationCaptureTests
- RecordingLoggerFactory
- asyncBlocks.ts
- TextRange
- IFileSystemAccess
- WhatChanged
- CommandPaletteViewModel
- NativeStack
- FindInFilesViewModel
- ViewMode
- BrowserFreezer
- ScrollSync
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- TabDragDecision
- FolioApp
- .MakeNonActivating
- RemoteAddressGuard
- ExternalChangeServiceTests
- DocFlushResult
- ExternalChangeService
- BridgeSessionHostEditRaceTests
- required
- SnapManifest.cs
- Folio.UiTests
- ViewMode
- BannerScene
- BannerPeer
- FakeWindowManager
- Selection
- TextEdit
- UserControl
- FindInFilesEngineTests
- processor.ts
- gen-bridge.ts
- mermaidConfig.ts
- .Args
- Position
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- DocumentTypes.cs
- GlobPattern
- HostEditRebaseTests
- .FlushAsync
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- WorkspaceTreeView
- SessionTypes.cs
- WorkspaceViewModelTests
- ResourceDictionary
- BridgeEndpointOptions
- .Normalize
- CommandPaletteFilter
- OutlinePanel
- SelfSaveSuppressor
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- RemoteResourceProxy
- reload.spec.ts
- .HostFor
- AutomationProtocol
- properties
- ChangePipelineIntegrationTests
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
- patch.ts
- AutosaveStatusTests
- WorkspaceFileOperationsTests
- .Resolve
- TabDragTests
- BridgeSessionReloadTests
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- IExternalLauncher
- 0200. LaTeX is out of the initial release
- required
- ContentPolicy
- QuickOpenViewModelTests
- InstanceServer
- Folio.Snap
- BridgeTestPage
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- .FetchAsync
- markdownHelpers.ts
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- helpers.ts
- AppPaths
- WorkspaceTreeLister
- .With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- .CopyFixture
- tokenizeAbbrDefinition
- .EnumerateCore
- Folio.UiTests
- index.ts
- .IsAppOrigin
- .StartWatching
- Folio.Core.Bridge.Protocol
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- urlPolicy.ts
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- .ResolveAllowedAsync
- BridgeSessionDiffTests
- .SeedAsync
- BridgeRecords.g.cs
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- AgentSim
- WorkspaceFileEnumeratorTests
- WebViewHostWindow
- version
- .CreateKeyBindings
- package.json
- TabHost
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- TestUiThread
- .Normalize
- .CaptureComposed
- UserControl
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- TextSearcher
- 0217. Bidirectional scroll sync and preview scroll preservation
- FindInFilesViewModelTests
- EditorKeyRouterTests
- UserContentTests
- QuickOpenViewModel
- mermaid.ts
- .ParseArgs
- BridgeSessionCustomCssTests
- FuzzyMatcherTests
- FileChangeMonitorTests
- IDocumentLinkOpener
- ShellActivation
- docId
- nodes.ts
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- syntaxMark.ts
- markdown/table.ts
- .DisposeAsync
- Folio.Core.Preview
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- ShellDialog
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- Settings/SettingsTestSupport.cs
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .SaveNew
- HtmlPreviewView
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- TableView
- FakeTimeProvider
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- FolderWatchTests
- syntaxMathText.ts
- styleFilter.ts
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- WorkspaceFileIndex
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- WorkspaceFileIndexTests
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- definitions
- HtmlPreviewTests
- TestWorkspace
- 0182. Prune the recent list after first paint, on the thread pool
- IWorkspaceFileSystem
- PlacementRect
- HtmlPreviewSessionTests
- EditorHelpersTests
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- Folio.Core.Ipc
- csv/README.md
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0292. What a document may configure in Mermaid
- .ReadAllBytes
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- .StartAsync
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- properties
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- preview.spec.ts
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- .FitTo
- ShellKeyMap
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- IFileOperation
- ThemeService
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- TabInsertionAdorner
- IShellItem
- mdast-util-definition-list
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- DocumentChangeStateMachineTests
- Window
- shiki
- NavigationGuard
- 0235. Content policy bridge messages and the page's typed `request()`
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest
- WaitTracker
- mermaidElk.ts
- mermaidKatex.ts
- hast-util-raw
- hast-util-sanitize
- PreserveSig
- micromark-util-character
- EditorHarness
- micromark-util-resolve-all
- .Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects
- .ListIn
- unified
- remark-gfm
- topojson-client
- SuspensionTests
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- 0320. Render-complete waits for the images of the render
- LoopbackHttpServer
- 0322. Snapshot baselines are compared in CI with a tolerance
- Folio.Core.Workspace
- vega-interpreter
- topojson-client.d.ts
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- Folio.Core.Logging
- FindInFilesPanel
- .ReadTextAsync
- FakeClock
- UiThreadMailbox
- csvReload.spec.ts
- .SendAsync
- ShellRecycleBin
- micromark-util-symbol
- Folio.ViewModels.QuickOpen
- IDisposable
- vega
- Monaco
- .A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones
- TabDragTracker
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism
- 0324. The host confirms the page's render state before a capture
- .Run
- Kind
- 0342. Polling fallback and poll-only network and WSL paths
- RecentStoreOptions
- FolioSettings
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- github-slugger
- record-mermaid.ts
- 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- Gesture
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- AppPagePolicyTests
- FuzzyMatcher
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- sort.ts
- 0340. File change monitor: watcher, coalescer, probe, events
- 0341. Self-save suppression: registration before the write, no time window after it
- StatusEncodingButton
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- PendingRequest
- UserContentLockdown
- 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows
- 0510. Host edits converge on the page and rebase past a racing keystroke
- RequestBlocker
- 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places
- .GetFileInformationByHandle
- HtmlViewKeys
- IShellItem
- .TearOffPlacement
- IUiDispatcher
- .Ten_thousand_matches_stream_into_the_shown_panel_without_blocking_the_UI_thread
- .StopAsync
- .TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched
- .ApplyReloadAsync
- mermaid.test.ts
- .Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file
- ShellRecycleBinTests
- .Log
- .IsInMenu
- PathPolicy
- 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second
- 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate
- imageSettle.test.ts
- xssCorpus.ts
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view
- Folio.ViewModels.Search
- BridgeVersion.cs
- 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does
- Lru
- 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0332. The map scope allowlist
- 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- ObservableObject
- .Apply
- ApplyEditsReason
- .Format
- 0513. Reopening the page from Core reads and folds the page's text first
- 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- .Create
- 0521. Workspace file operations never overwrite
- 0522. Delete moves to the Recycle Bin only, through IFileOperation
- 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice
- ValueTask
- MainMenu
- OpenRecentMenu
- SettingsWindowLoadTests
- editingHarness.ts
- Fixture
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0221. Line-ending conversion and the page's model EOL
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- 0523. Live tree updates: one folder watch per workspace, routed by root
- Folio.Snap
- ThemeCustomCssPayload
- 0281. A task toggle is one Monaco edit, verified against the buffer
- 0323. Snapshots neutralize charts with relative data (temporary)
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- Row
- WorkspaceTree
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- mdast-util-from-markdown
- mdast-util-math
- micromark-extension-math
- property-information
- remark-frontmatter
- Icon
- SidebarColumn
- SidebarHeader
- WorkspaceContextMenu
- unist-util-visit
- vega-lite
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- FolioLogging
- ChangeOrigin
- LogLevel
- 0508. The folders Find in Files skips stay a constant for now (no settings key)
- 0540. Quick Open scoring: subsequence match, best alignment, filename over folder
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- M3 External change detection  (status: gate passed, tag m3, 2026-12-10)
- M4 HTML  (status: gate passed, tag m4, 2026-12-10)
- Workspace folder tree (folio-y2u.1)
- Find in Files panel (folio-y2u.6)
- M1 Shell  (status: gate passed, tag m1, 2026-12-10)
- enum
- IFindInFilesHost
- .CheckWebMessage
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0321. Playwright snapshot tests over the fixtures
- 0390. Raw HTML with an author background and no colour gets a contrasting text colour
- 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped
- 0542. Quick Open without a folder: recent files and Open Folder
- 0543. Quick Open command, shortcut and window
- M5 Workspace  (status: in progress; sections below are per task, the milestone entry is written at its gate)
- AppPagePolicy
- Point
- FindPanel
- 0132. Every save first flushes the page and checks the LF hash
- 0222. Status bar: word count, render status and clickable items
- 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility
- 0512. Inventory of host edits and how each meets a racing keystroke
- Progress
- .Gestures_are_shown_the_way_they_are_printed_on_keys
- yaml

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 121 edges
2. `BridgeSession` - 114 edges
3. `TextDocument` - 111 edges
4. `HtmlPreviewView` - 91 edges
5. `Folio.Core.Documents` - 83 edges
6. `AppViewModel` - 83 edges
7. `EditorWebView` - 82 edges
8. `WindowViewModel` - 77 edges
9. `LivePreview` - 74 edges
10. `BridgeEndpoint` - 67 edges

## Surprising Connections (you probably didn't know these)
- `BridgeTestPage` --references--> `DiffOpenPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `UiaDriver` --references--> `Application`  [EXTRACTED]
  tools/Folio.Snap/UiaDriver.cs → src/Folio.App.Wpf/App.xaml
- `FakeSurface` --implements--> `IAutomationSurface`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/AutomationCaptureTests.cs → src/Folio.App.Wpf/Automation/AutomationSurfaces.cs
- `TabDragTests` --references--> `TabStripTarget`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs

## Import Cycles
- None detected.

## Communities (664 total, 50 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.05
Nodes (37): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+29 more)

### Community 2 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.07
Nodes (27): Folio, 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats (+19 more)

### Community 3 - "SnapIntegrationTests"
Cohesion: 0.11
Nodes (13): ExitCode, ImageStats, StdErr, StdOut, Fact, string, TimeSpan, ImageStats (+5 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 5 - "Folio.Core.csproj"
Cohesion: 0.05
Nodes (40): CommunityToolkit.Mvvm, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.TimeProvider.Testing, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk, net10.0 (+32 more)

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
Cohesion: 0.21
Nodes (6): Assembly, Folio.Architecture.Tests, ArchitectureRules, Fact, string, ReferenceRulesTests

### Community 11 - "0009. Installer and updates: Velopack"
Cohesion: 0.29
Nodes (6): 0009. Installer and updates: Velopack, Alternatives considered, Consequences, Context, Decision, References

### Community 12 - "Execution plan"
Cohesion: 0.22
Nodes (8): 1. Beads layout, 2. Graphify, 3. Who does what (subagent model policy), 4. Parallelism, 5. Subagent brief template, 6. Gates, 7. Known risks to watch, Execution plan

### Community 13 - "M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, Gate M0 results (2026-12-09), Known issues / follow-ups, M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)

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
Cohesion: 0.14
Nodes (18): ADR-0123, ForwardedShortcut, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike (+10 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "Third-Party Notices"
Cohesion: 0.50
Nodes (3): Development and test only (not shipped), License rule, Third-Party Notices

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 37 - "vite.config.ts"
Cohesion: 0.09
Nodes (13): ADR-0304, ADR-0306, ADR-0333, OutputChunk, ADR-0121, ADR-0133, ADR-0213, ADR-0263 (+5 more)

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
Nodes (12): ItemCollection, bool, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, IEnumerable, KeyEventArgs (+4 more)

### Community 48 - "0022. Vega relative data files are read through the bridge, not CORS"
Cohesion: 0.33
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

### Community 58 - "WindowViewModel"
Cohesion: 0.05
Nodes (24): Placement, Dispatcher, ITabDropShell, Dictionary, EditorHostService, MainWindow, Point, Size (+16 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (10): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+2 more)

### Community 60 - "TabEditor"
Cohesion: 0.04
Nodes (45): Adopted, ColumnDefinition, Created, Grid, SpareEditor, EditorHostPanel, bool, Dictionary (+37 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.07
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (36): ADR-0124, MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange (+28 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (41): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+33 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (13): InlineValue, Name, char, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult (+5 more)

### Community 65 - "mapDraw.ts"
Cohesion: 0.07
Nodes (46): RFC-7946, checkPair(), checkTopoGeometry(), clip(), describeProperties(), drawMap(), fmt(), GRATICULE_STEPS (+38 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (30): PendingRequest, Action, bool, CancellationToken, CancellationTokenSource, Channel, ConcurrentDictionary, Dictionary (+22 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.12
Nodes (18): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+10 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.04
Nodes (45): Decorator, PageMessagesBefore, Policy, CoreWebView2Environment, Dispatcher, Func, Lock, string (+37 more)

### Community 70 - "client.ts"
Cohesion: 0.05
Nodes (56): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+48 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.19
Nodes (12): Session, Buffer, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+4 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.06
Nodes (25): Document, Problem, CancellationToken, Task, ISessionPersistence, AppViewModel, bool, CancellationToken (+17 more)

### Community 73 - ".WriteAllBytes"
Cohesion: 0.11
Nodes (18): ICollection, CancellationToken, Exception, FileStream, int, List, ReadOnlySpan, AtomicWriter (+10 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.06
Nodes (31): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, List, Lock (+23 more)

### Community 75 - "protocol.ts"
Cohesion: 0.03
Nodes (102): ADR-0024, ADR-0122, ADR-0244, fromMonacoChanges(), ApplyEditsReason, ChangeOrigin, ClipboardPasteImagePayload, ClipboardPasteImageResult (+94 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.12
Nodes (15): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, Exception, FileStream (+7 more)

### Community 77 - "editing.ts"
Cohesion: 0.12
Nodes (31): Anchor, assemble(), carries(), comparePos(), DraftEdit, endOfText(), Group, isPasteableUrl() (+23 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.16
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.15
Nodes (10): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+2 more)

### Community 81 - "BridgeSession"
Cohesion: 0.05
Nodes (33): CorePush, EditorActionEventArgs, PageEdit, TabRenderState, Action, bool, CancellationToken, DocumentChangedEventArgs (+25 more)

### Community 82 - "csv/table.ts"
Cohesion: 0.08
Nodes (36): RFC-4180, changedRowIndexes(), headerChanged(), ADR-0370, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited() (+28 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.06
Nodes (16): Folio.Core.Tests.Session, Folio.App.Wpf.Services, Folio.App.Wpf.Automation, Folio.ViewModels.Session, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs, Folio.ViewModels, Folio.Core.Paths (+8 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.08
Nodes (10): Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Workspace, Folio.ViewModels.Autosave, Folio.ViewModels.Shell, Folio.ViewModels.Documents, FormatKind (+2 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (20): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+12 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - "blockPolicy.ts"
Cohesion: 0.03
Nodes (73): ADR-0302, BLOCK_ATTRIBUTE, BLOCK_KINDS, BlockKind, classAllowed(), CODE_PROPERTIES, codeDeclaration(), KATEX_CLASSES (+65 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.14
Nodes (8): CancellationToken, Task, OpenDocumentResult, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.11
Nodes (25): IReadOnlyDictionary, HotExitReference, SessionTab, SessionWindow, TabViewState, bool, CancellationToken, ConditionalWeakTable (+17 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.14
Nodes (8): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair

### Community 91 - "preview.ts"
Cohesion: 0.06
Nodes (41): RenderCompletedPayload, TaskToggleOutcome, TaskToggleRequest, PatchStats, DEFAULT_PREVIEW_THRESHOLD_BYTES, EMPTY_TABLE, exceedsUtf8Bytes(), formatBytes() (+33 more)

### Community 92 - ".LoadAsync"
Cohesion: 0.16
Nodes (7): EncodingFitReport, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests

### Community 93 - "DocumentTabControl"
Cohesion: 0.12
Nodes (12): MouseEventArgs, bool, DependencyObject, DependencyProperty, double, FrameworkElement, ICommand, KeyEventArgs (+4 more)

### Community 94 - "TextDocument"
Cohesion: 0.07
Nodes (23): Encoder, IncrementalHash, DiskState, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle, int (+15 more)

### Community 95 - "EncodingAndLineEndingTests"
Cohesion: 0.14
Nodes (9): Id, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests (+1 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "StoreRecorder"
Cohesion: 0.12
Nodes (11): EventArgs, RecentChangedEventArgs, IReadOnlyList, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs, EditorActionEventArgs, DocumentChangedEventArgs, List (+3 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.12
Nodes (8): Column, Line, Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - ".Find"
Cohesion: 0.18
Nodes (10): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, Fact, TimeSpan (+2 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.11
Nodes (17): NumericParse, AsyncRelayCommand, bool, CultureInfo, Dictionary, double, Func, IAsyncRelayCommand (+9 more)

### Community 101 - "Window"
Cohesion: 0.05
Nodes (38): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+30 more)

### Community 102 - "mermaidPolicy.ts"
Cohesion: 0.04
Nodes (60): scopedStyleText(), dedupeGanttAxisTicks(), ADR-0391, Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID (+52 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (19): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+11 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.16
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.04
Nodes (44): Message, IReadOnlyList, Task, DialogService, byte, string, Task, WpfClipboard (+36 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.15
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.07
Nodes (24): SaveResult, ReadOnlySpan, WordCounter, Task, bool, CancellationToken, Exception, Func (+16 more)

### Community 109 - "RenderResponse"
Cohesion: 0.07
Nodes (22): AsyncBlockCounts, DEBOUNCE_MS, PreviewDocument, RenderBackend, RenderRequest, RenderResponse, createWorkerBackend(), ADR-0213 (+14 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.17
Nodes (9): CancellationToken, Task, DocumentFile, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform, Task (+1 more)

### Community 112 - ".NewDocument"
Cohesion: 0.13
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.23
Nodes (11): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+3 more)

### Community 114 - "main.ts"
Cohesion: 0.03
Nodes (44): ADR-0356, PAGE_BUILD_ID, ADR-0133, createMonacoScrollSurface(), asyncBlocks, boot(), changes, codeTools (+36 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.05
Nodes (46): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+38 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.09
Nodes (16): RelayCommand, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand, IDisposable (+8 more)

### Community 117 - "AppViewModel"
Cohesion: 0.03
Nodes (46): ICommand, DelegateCommand, SettingsWindowPresenter, IRecycleBin, bool, CancellationToken, Dictionary, EventArgs (+38 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.08
Nodes (12): Folio.Core.Tests.Changes, Folio.Core.Tests.IO, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Tests.Documents, Folio.Core.Changes, Folio.Core.Tests.Watching, Folio.Core.IO (+4 more)

### Community 120 - "docId"
Cohesion: 0.10
Nodes (21): DiffOpenPayload, DocFlushPayload, DocGetTextPayload, ViewStatePayload, properties, type, description, properties (+13 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.13
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.13
Nodes (11): ILogger, Task, ShellSession, IReadOnlyList, SessionRestoreReport, CancellationToken, Fact, Guid (+3 more)

### Community 123 - ".Split"
Cohesion: 0.14
Nodes (16): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+8 more)

### Community 124 - "JumpListTests"
Cohesion: 0.13
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.11
Nodes (19): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+11 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.15
Nodes (13): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+5 more)

### Community 128 - "CommandTests"
Cohesion: 0.16
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.17
Nodes (16): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+8 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (33): dompurify, gemoji, hast-util-to-html, mdast-util-to-hast, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+25 more)

### Community 131 - "Task"
Cohesion: 0.08
Nodes (27): FakeAutomation, IAsyncLifetime, CancellationToken, Task, TimeSpan, AutomationCaptured, AutomationOpenWindow, AutomationRendered (+19 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.14
Nodes (13): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+5 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.07
Nodes (20): CoreWebView2AcceleratorKeyPressedEventArgs, string, Uri, UserContentHost, bool, byte, DocumentChangedEventArgs, DocumentTabViewModel (+12 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "TestEnvironment"
Cohesion: 0.06
Nodes (17): Fact, Task, EditorWebViewTests, TestEnvironment, double, Fact, InlineData, int (+9 more)

### Community 136 - "NativeMethods"
Cohesion: 0.09
Nodes (15): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+7 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.10
Nodes (12): IReadOnlyList, BridgeTextEdits, int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo (+4 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.11
Nodes (22): DiskComparison, DiskComparisonResult, DiskContent, bool, DateTimeOffset, int, IReadOnlyList, List (+14 more)

### Community 140 - "client.test.ts"
Cohesion: 0.05
Nodes (53): DiagnosticLevel, TransferChunk, TransferRef, isHigh(), isLow(), LfHash, lfSha256(), normalizeToLf() (+45 more)

### Community 141 - "AutomationEndpoint"
Cohesion: 0.05
Nodes (50): ClientPid, Request, AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan (+42 more)

### Community 142 - "harness.ts"
Cohesion: 0.02
Nodes (112): ADR-0017, ADR-0090, ADR-0321, ADR-0323, ADR-0510, DocChangedPayload, DocOpenPayload, LinkOpenPayload (+104 more)

### Community 143 - "JumpListService"
Cohesion: 0.09
Nodes (18): JumpItemsRemovedEventArgs, JumpTask, Application, JumpListEntry, Action, bool, ILogger, int (+10 more)

### Community 144 - "Pipeline"
Cohesion: 0.17
Nodes (9): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, List, TimeSpan, ChangePipelineTests (+1 more)

### Community 145 - "SessionJson"
Cohesion: 0.14
Nodes (10): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+2 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (64): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision, 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision, 0216. Interim preview link and image policy until sanitization and remote content land (+56 more)

### Community 148 - "SettingsStore"
Cohesion: 0.10
Nodes (21): FileRead, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList, JsonSerializerOptions (+13 more)

### Community 149 - "properties"
Cohesion: 0.10
Nodes (20): edits, highlight, keepScroll, reason, $ref, DocApplyEditsPayload, description, properties (+12 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (27): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+19 more)

### Community 151 - ".Update"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "pageHost.test.ts"
Cohesion: 0.09
Nodes (17): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+9 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.10
Nodes (18): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, RemoteDataFetcher (+10 more)

### Community 154 - "properties"
Cohesion: 0.06
Nodes (37): DocOpenPayload, type, description, properties, type, properties, properties, description (+29 more)

### Community 155 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (20): Competitors, ReadyThreads, Stall, bool, byte, Dictionary, DllImport, double (+12 more)

### Community 159 - ".FindChild"
Cohesion: 0.10
Nodes (16): IReadOnlyList, Process, ProcessResult, Bitmap, Fact, Window, ShellTests, AutomationElement (+8 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.11
Nodes (14): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+6 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "highlight.ts"
Cohesion: 0.03
Nodes (13): ADR-0265, ALIASES, codeElement(), fontClasses(), HIGHLIGHT_MAX_LINE, LANGUAGES, lineElement(), Loader (+5 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.26
Nodes (7): Seed, AutomationElement, CancellationToken, Fact, Task, Window, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (20): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+12 more)

### Community 165 - "grammars.ts"
Cohesion: 0.11
Nodes (18): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+10 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - ".RunMs"
Cohesion: 0.14
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "IAutomationSurface"
Cohesion: 0.15
Nodes (12): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+4 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.27
Nodes (6): Fixture, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - "LivePreview"
Cohesion: 0.10
Nodes (6): ContentPolicy, connectHost(), LivePreview, interpolate(), lineForY(), yForLine()

### Community 171 - "Folio.App.Wpf.WebHost"
Cohesion: 0.10
Nodes (7): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Controls, Folio.Core.Bridge, Folio.Core.Tests.Bridge, Folio.App.Wpf.Tests.Infrastructure, TransferStatus

### Community 172 - ".CaptureFrame"
Cohesion: 0.20
Nodes (10): Int32Rect, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint (+2 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (89): ADR-0301, vegaBlocks, createDataReader(), DataReader, ChartBackend, elementsNamed(), prefixIds(), readCssTheme() (+81 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - "QuickOpenWindow"
Cohesion: 0.07
Nodes (26): DirectorySegments, NameSegments, FileList, OpenButton, OpenFolderButton, QueryBox, Window, AccessibleName (+18 more)

### Community 176 - "Window"
Cohesion: 0.06
Nodes (35): App.Theme, Children, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Error, ExternalChange, ExternalChange.IsMarked (+27 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.16
Nodes (13): Private, Sample, Action, Count, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.17
Nodes (14): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+6 more)

### Community 179 - "WorkspaceViewModel"
Cohesion: 0.07
Nodes (25): Entries, Error, bool, ObservableCollection, ReadOnlyObservableCollection, string, WorkspaceItemKind, WorkspaceItemViewModel (+17 more)

### Community 180 - "properties"
Cohesion: 0.06
Nodes (33): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, description, items (+25 more)

### Community 181 - "map.test.ts"
Cohesion: 0.07
Nodes (22): isScopedTag(), buildMapSvg(), Cached, Lru, MapBlocks, MapBlocksOptions, MapDrawApi, messageOf() (+14 more)

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.16
Nodes (10): Detail, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string, WindowViewModel (+2 more)

### Community 183 - "FakeFileSystem"
Cohesion: 0.10
Nodes (9): Action, CancellationToken, DateTime, Dictionary, Func, IReadOnlyList, long, FakeFile (+1 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "DiffView"
Cohesion: 0.07
Nodes (26): ADR-0354, DiffCloseReason, DiffKind, DiffOpenPayload, DiffOpenResult, hunkAtLine(), hunkCaption(), hunkEdit() (+18 more)

### Community 186 - "ThreadCpuClock"
Cohesion: 0.29
Nodes (5): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.16
Nodes (13): RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, List, Path, RecordingLauncher (+5 more)

### Community 188 - "asyncBlockHost.ts"
Cohesion: 0.07
Nodes (22): ADR-0266, AsyncBlockHost, AsyncBlockHostOptions, BLOCK_STATE_ATTRIBUTE, BlockRun, BlockRunResult, DEFAULT_BLOCK_TIMEOUT_MS, message() (+14 more)

### Community 189 - "EditorHostContext"
Cohesion: 0.10
Nodes (20): CancellationToken, CancellationToken, Func, ValueTask, EditorWebViewOptions, DocOpenPayload, EditorSettings, HelloPayload (+12 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): FakeClipboard, byte, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.14
Nodes (11): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+3 more)

### Community 192 - "UiaDriver"
Cohesion: 0.19
Nodes (13): SnapElement, AutomationElement, CancellationToken, Func, IEnumerable, int, List, string (+5 more)

### Community 193 - "MainWindow"
Cohesion: 0.09
Nodes (12): CancelEventArgs, GridLength, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, RoutedEventArgs (+4 more)

### Community 194 - ".ComputeEdits"
Cohesion: 0.12
Nodes (14): A, B, Hunk, Dictionary, int, IReadOnlyList, List, Hunk (+6 more)

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.06
Nodes (29): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+21 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - "ReplaceRenameCollisionTests"
Cohesion: 0.17
Nodes (14): Blocked, Elapsed, Ops, Renames, Result, Action, CancellationToken, InlineData (+6 more)

### Community 198 - ".Of"
Cohesion: 0.19
Nodes (6): Page, DocChangedPayload, Column, Line, LfText, Version

### Community 199 - "FileChangeMonitor"
Cohesion: 0.08
Nodes (26): Input, Live, CancellationTokenSource, Channel, ChannelReader, Exception, Func, int (+18 more)

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.18
Nodes (10): Color, NativeRect, BitmapSource, CancellationToken, Fact, FrameworkElement, NativeRect, Task (+2 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "asyncBlocks.ts"
Cohesion: 0.06
Nodes (40): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+32 more)

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "IFileSystemAccess"
Cohesion: 0.12
Nodes (15): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, IFileSystemAccess, PhysicalFileSystemAccess (+7 more)

### Community 205 - "WhatChanged"
Cohesion: 0.11
Nodes (8): HostChangeListener, ReloadInfo, ADR-0352, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup, ADR-0352

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.16
Nodes (8): CommandPaletteWindowPresenter, Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, ICommandPalettePresenter, List, FakePalettePresenter

### Community 207 - "NativeStack"
Cohesion: 0.20
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 208 - "FindInFilesViewModel"
Cohesion: 0.09
Nodes (16): bool, DocumentTabViewModel, Func, int, ITimer, List, Lock, object (+8 more)

### Community 209 - "ViewMode"
Cohesion: 0.15
Nodes (10): ViewMode, ViewModeJsonConverter, ViewModeWire, EditorViewState, Position, Selection, ViewSetModePayload, ViewStatePayload (+2 more)

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "ScrollSync"
Cohesion: 0.09
Nodes (9): EditorScrollSurface, buildScrollMap(), Expectation, ScrollSurface, ScrollSync, ScrollSyncOptions, Side, ADR-0217 (+1 more)

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

### Community 213 - "JitMethodMap"
Cohesion: 0.14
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

### Community 217 - "TabDragDecision"
Cohesion: 0.22
Nodes (6): Control, Host, Point, TabDragDecision, Rect, Window

### Community 218 - "FolioApp"
Cohesion: 0.09
Nodes (20): CheckBox, ControlType, AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan (+12 more)

### Community 219 - ".MakeNonActivating"
Cohesion: 0.17
Nodes (10): MouseButton, Fact, UIElement, DocumentTabControlTests, DllImport, int, IntPtr, long (+2 more)

### Community 220 - "RemoteAddressGuard"
Cohesion: 0.10
Nodes (19): HttpRequestException, SocketsHttpConnectionContext, SocketsHttpHandler, CancellationToken, Func, IPAddress, IReadOnlyCollection, Lock (+11 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "ExternalChangeService"
Cohesion: 0.12
Nodes (13): TimeSpan, DocumentChangeOptions, ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func (+5 more)

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.25
Nodes (10): FakeChangeSource, DocumentTabViewModel, Fact, FakeDialogs, FakeTimeProvider, Func, string, Task (+2 more)

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - "SnapManifest.cs"
Cohesion: 0.07
Nodes (19): Exception, JsonSerializerContext, BridgeJsonContext, DocumentEncodingException, IpcJsonContext, SimulatedCrashException, BridgeGenException, DeleteFileStep (+11 more)

### Community 227 - "Folio.UiTests"
Cohesion: 0.07
Nodes (15): Folio.UiTests, EditorTests, CancellationToken, Window, EncodingStatusTests, AutomationElement, Fact, string (+7 more)

### Community 228 - "ViewMode"
Cohesion: 0.10
Nodes (19): ViewMode, outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0531 (+11 more)

### Community 229 - "BannerScene"
Cohesion: 0.09
Nodes (19): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+11 more)

### Community 230 - "BannerPeer"
Cohesion: 0.12
Nodes (8): Border, FrameworkElementAutomationPeer, AutomationControlType, BannerPeer, AutomationControlType, AutomationPeer, Region, RegionAutomationPeer

### Community 231 - "FakeWindowManager"
Cohesion: 0.27
Nodes (7): DocumentTabViewModel, From, List, Tab, WindowViewModel, FakeWindowManager, To

### Community 232 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 233 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 234 - "UserControl"
Cohesion: 0.13
Nodes (14): CloseCommand, Offers, ShowChangesLabel, DismissCommand, KeepMineCommand, KeepOpenAsUnsavedCommand, Message, Notice (+6 more)

### Community 235 - "FindInFilesEngineTests"
Cohesion: 0.24
Nodes (9): Files, Summary, Fact, InlineData, List, Task, Theory, TimeSpan (+1 more)

### Community 236 - "processor.ts"
Cohesion: 0.13
Nodes (22): AbbrDefinition, markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast() (+14 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.10
Nodes (32): channels(), COLOR_KEYS, ColorKey, deepMerge(), DEFAULT_PALETTES, DOCUMENT_LAYOUTS, DOCUMENT_SECTIONS, filterDocumentConfig() (+24 more)

### Community 239 - ".Args"
Cohesion: 0.17
Nodes (15): Fact, Fact, Task, Fact, Fact, Task, Fact, PreviewTests (+7 more)

### Community 240 - "Position"
Cohesion: 0.14
Nodes (16): column, line, $ref, Position, ViewRevealPayload, $ref, description, properties (+8 more)

### Community 241 - "0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome"
Cohesion: 0.20
Nodes (9): 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome, Alternatives considered, Amendment (2026-12-10, folio-6rf): the client checks the server process's user and elevation, Amendment (2026-12-10, folio-72m.33): pipe security by user SID, not `PipeOptions.CurrentUserOnly`, Amendment (2026-12-10, folio-72m.34): a foreign pipe or mutex ends the launch with exit 3, Consequences, Context, Decision (+1 more)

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

### Community 246 - "DocumentTypes.cs"
Cohesion: 0.40
Nodes (3): ReadOnlyMemory, EncodedDocument, UnrepresentableCharacter

### Community 247 - "GlobPattern"
Cohesion: 0.10
Nodes (14): Regex, string, StringBuilder, TimeSpan, GlobPattern, IEnumerable, int, IReadOnlyList (+6 more)

### Community 248 - "HostEditRebaseTests"
Cohesion: 0.13
Nodes (12): End, Random, Column, IReadOnlyList, Line, HostEditRebase, Start, Column (+4 more)

### Community 249 - ".FlushAsync"
Cohesion: 0.11
Nodes (13): Task, SessionFlushResult, SessionRestoreResult, SessionSnapshot, bool, CancellationToken, Func, object (+5 more)

### Community 250 - "0130. Tab editors: one panel per window, created on first show, capped at 8 live"
Cohesion: 0.22
Nodes (8): 0130. Tab editors: one panel per window, created on first show, capped at 8 live, Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread, Amendment 2026-12-10 (folio-72m.10, folio-72m.28), Amendment 2026-12-10 (folio-72m.27): the spare is built, Consequences and unverified points, Context, Decision, Measurements

### Community 251 - "0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client"
Cohesion: 0.22
Nodes (8): 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client, Alternatives considered, Amendment (2026-12-10, folio-72m.33): the started primary's token, Consequences, Context, Decision, Not verified, References

### Community 252 - "WorkspaceTreeView"
Cohesion: 0.08
Nodes (18): IInvokeProvider, ItemAutomationPeer, PatternInterface, AutomationPeer, DependencyObject, DependencyProperty, ICommand, KeyEventArgs (+10 more)

### Community 253 - "SessionTypes.cs"
Cohesion: 0.11
Nodes (19): Action, Exception, int, long, TimeProvider, TimeSpan, BufferUnavailable, Clean (+11 more)

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.22
Nodes (10): CancellationToken, CancellationToken, Fact, IEnumerable, List, string, Task, WindowViewModel (+2 more)

### Community 255 - "ResourceDictionary"
Cohesion: 0.19
Nodes (9): Chrome, Glyph, Label, ResourceDictionary, SelectedBar, TextBlock, Fact, TabStyleTests (+1 more)

### Community 256 - "BridgeEndpointOptions"
Cohesion: 0.12
Nodes (13): Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan, ValueTask, BridgeDiagnosticLevel, BridgeEndpointOptions (+5 more)

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - "OutlinePanel"
Cohesion: 0.07
Nodes (28): DocumentObserver, ObservedDocument, collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings() (+20 more)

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
Cohesion: 0.25
Nodes (7): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Consequences, Context, Decision, References, Regression guard (folio-72m.32)

### Community 267 - "0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe"
Cohesion: 0.25
Nodes (7): 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe, Consequences, Context, Decision, Findings, Measurements (local, Debug, longest foreground wait per run), References

### Community 268 - "RemoteResourceProxy"
Cohesion: 0.10
Nodes (17): HttpRequestMessage, Lazy, RemoteContentProxies, Exception, HashSet, HttpClient, HttpResponseMessage, IReadOnlySet (+9 more)

### Community 269 - "reload.spec.ts"
Cohesion: 0.13
Nodes (15): ANIMATED, BASE, docOpen(), emit(), lineOf(), modelText(), open(), openScrolled() (+7 more)

### Community 270 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 271 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - "ChangePipelineIntegrationTests"
Cohesion: 0.38
Nodes (5): CancellationToken, Fact, Task, TimeSpan, ChangePipelineIntegrationTests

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
Cohesion: 0.14
Nodes (18): Monitor, FileChange, FileChangeKind, FileContentSnapshot, FolderEntryChangeKind, Temp, TimeSpan, AgentWrites (+10 more)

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

### Community 313 - "patch.ts"
Cohesion: 0.03
Nodes (82): ADR-0216, checkedAttributeValue(), isAllowedAttributeName(), isAllowedTag(), blockKindOf(), isSvgTag(), scopedAttributeValue(), SVG_NAMESPACE (+74 more)

### Community 314 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.14
Nodes (7): HashSet, WorkspaceFileOperations, IReadOnlyList, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.16
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 317 - "TabDragTests"
Cohesion: 0.25
Nodes (3): Fact, Vector, TabDragTests

### Community 318 - "BridgeSessionReloadTests"
Cohesion: 0.31
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, string, Task, TempDir, BridgeSessionReloadTests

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

### Community 323 - "IExternalLauncher"
Cohesion: 0.17
Nodes (9): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher, Uri (+1 more)

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - "QuickOpenViewModelTests"
Cohesion: 0.22
Nodes (9): Model, Opened, Task, Fact, Func, List, string, Task (+1 more)

### Community 328 - "InstanceServer"
Cohesion: 0.20
Nodes (11): Action, CancellationTokenSource, ConcurrentDictionary, Exception, int, NamedPipeServerStream, OpenRequestHandler, string (+3 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.29
Nodes (6): Folio.Snap, Manifest (version 1), Run, Safety, Settings and afterLoad steps (external-change shots, ADR 0376), What "rendered" means today

### Community 330 - "BridgeTestPage"
Cohesion: 0.10
Nodes (27): Cause, IAsyncDisposable, TextEdit, TextRange, DocumentTabViewModel, Fact, FakeDialogs, Func (+19 more)

### Community 331 - "GitIgnoreFile"
Cohesion: 0.12
Nodes (11): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, Fact, MemberData (+3 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.17
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - ".FetchAsync"
Cohesion: 0.22
Nodes (10): CancellationToken, Stream, Task, RemoteFetchRequest, Fact, Func, IPAddress, IReadOnlyList (+2 more)

### Community 335 - "markdownHelpers.ts"
Cohesion: 0.16
Nodes (9): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, EditPlan, imageMarkdown() (+1 more)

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

### Community 340 - "helpers.ts"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 341 - "AppPaths"
Cohesion: 0.09
Nodes (17): CancellationToken, ILogger, Program, Func, string, AutomationLaunchPolicy, IReadOnlyList, LaunchOptions (+9 more)

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.13
Nodes (13): FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList, Lock, Prefix (+5 more)

### Community 343 - ".With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content"
Cohesion: 0.17
Nodes (15): Fact, string, Task, TimeSpan, Window, AgentSimulatorTests, AutomationElement, CancellationToken (+7 more)

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - ".CopyFixture"
Cohesion: 0.11
Nodes (16): Dictionary, Fact, JsonElement, Lazy, MemberData, Task, Theory, TheoryData (+8 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - ".EnumerateCore"
Cohesion: 0.13
Nodes (12): CancellationToken, IEnumerable, int, IReadOnlyList, long, Prefix, Rules, WorkspaceDefaults (+4 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "index.ts"
Cohesion: 0.19
Nodes (15): ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), addTaskMarkers(), checkboxOf() (+7 more)

### Community 350 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 351 - ".StartWatching"
Cohesion: 0.22
Nodes (9): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, IReadOnlyList (+1 more)

### Community 352 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.13
Nodes (14): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge.Protocol, Folio.Core.Settings, Folio.ViewModels.Editor, long, ProtocolConstants (+6 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "urlPolicy.ts"
Cohesion: 0.06
Nodes (47): ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, CLOBBER_PREFIX, ID_REFERENCES, TAG_SET (+39 more)

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - ".ResolveAllowedAsync"
Cohesion: 0.20
Nodes (9): Task, CancellationToken, Fact, Func, InlineData, IPAddress, Task, Theory (+1 more)

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.29
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, List, Task, TempDir, BridgeSessionDiffTests

### Community 360 - ".SeedAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

### Community 361 - "BridgeRecords.g.cs"
Cohesion: 0.07
Nodes (27): IReadOnlyDictionary, ClipboardPasteImagePayload, ClipboardPasteImageResult, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload, ContentReadDataResult (+19 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "AgentSim"
Cohesion: 0.18
Nodes (8): IReadOnlyList, JsonElement, List, Lock, Process, string, TimeSpan, AgentSim

### Community 364 - "WorkspaceFileEnumeratorTests"
Cohesion: 0.18
Nodes (8): Action, ConcurrentQueue, IEnumerable, IReadOnlyCollection, CountingFileSystem, Fact, List, WorkspaceFileEnumeratorTests

### Community 365 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 366 - "version"
Cohesion: 0.10
Nodes (21): description, $ref, type, DocApplyEditsResult, DocGetTextResult, description, properties, required (+13 more)

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.12
Nodes (14): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+6 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "TabHost"
Cohesion: 0.13
Nodes (17): CloseTab, DataContext.Window.ShowsWorkspaceTree, Window.ActiveTab, Window.ShowsLeftPane, Window.Tabs, Window.Tabs.Count, Window.Workspace, Window.Workspace.Name (+9 more)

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

### Community 375 - "TestUiThread"
Cohesion: 0.20
Nodes (7): BlockingCollection, SendOrPostCallback, SynchronizationContext, Action, Thread, Context, TestUiThread

### Community 376 - ".Normalize"
Cohesion: 0.07
Nodes (24): DirectoryInfo, FileSystemInfo, IEnumerator, IReadOnlyDictionary, Dictionary, HashSet, IReadOnlyDictionary, long (+16 more)

### Community 377 - ".CaptureComposed"
Cohesion: 0.18
Nodes (9): Image, BitmapSource, List, Surface, Window, BitmapSource, IReadOnlyList, CaptureOverlay (+1 more)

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

### Community 383 - "FindInFilesViewModelTests"
Cohesion: 0.20
Nodes (10): CountingDispatcher, FakeHost, Seed, CancellationToken, Fact, Func, Task, TimeProvider (+2 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.28
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 385 - "UserContentTests"
Cohesion: 0.07
Nodes (22): CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict (+14 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.13
Nodes (17): Items, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func, HashSet (+9 more)

### Community 387 - "mermaid.ts"
Cohesion: 0.14
Nodes (13): Cached, MermaidBlocks, MermaidBlocksOptions, messageOf(), paletteAt(), ADR-0290, ADR-0293, widthOf() (+5 more)

### Community 388 - ".ParseArgs"
Cohesion: 0.33
Nodes (6): IReadOnlyList, string, Task, TimeSpan, Program, SnapOptions

### Community 389 - "BridgeSessionCustomCssTests"
Cohesion: 0.40
Nodes (4): Fact, FakeDialogs, Task, BridgeSessionCustomCssTests

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.17
Nodes (6): CancellationToken, Func, IReadOnlyList, Fact, List, FuzzyMatcherTests

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.16
Nodes (11): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, List, Task, TimeSpan (+3 more)

### Community 392 - "IDocumentLinkOpener"
Cohesion: 0.24
Nodes (7): DocumentTabViewModel, IDocumentLinkOpener, IReadOnlyList, List, Uri, RecordingLauncher, RecordingOpener

### Community 394 - "docId"
Cohesion: 0.06
Nodes (38): altVersionId, baseVersion, blockErrors, changes, content, displayName, docId, durationMs (+30 more)

### Community 395 - "nodes.ts"
Cohesion: 0.10
Nodes (22): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+14 more)

### Community 396 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.25
Nodes (7): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 397 - "syntaxMark.ts"
Cohesion: 0.19
Nodes (11): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+3 more)

### Community 398 - "markdown/table.ts"
Cohesion: 0.23
Nodes (18): Alignment, alignmentOf(), cellSpans(), delimiterCell(), displayWidth(), findTable(), formatRows(), Formatted (+10 more)

### Community 399 - ".DisposeAsync"
Cohesion: 0.18
Nodes (8): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.16
Nodes (5): Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Preview, Folio.Core.Net, HtmlViewActivityKind

### Community 401 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 402 - "ShellDialog"
Cohesion: 0.27
Nodes (7): IReadOnlyList, object, DialogButton, DialogTextInput, ShellDialog, TextBox, Window

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.05
Nodes (44): JsonConverter, JsonSerializerOptions, Type, DiffCloseReason, DiffCloseReasonJsonConverter, DiffCloseReasonWire, DiffKind, DiffKindJsonConverter (+36 more)

### Community 404 - "scripts"
Cohesion: 0.22
Nodes (9): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+1 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.15
Nodes (9): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, Queue (+1 more)

### Community 406 - "Settings/SettingsTestSupport.cs"
Cohesion: 0.25
Nodes (4): Folio.Core.Tests.Settings, JsonNode, JsonObject, SettingsSchemaTestAccess

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - ".SaveNew"
Cohesion: 0.17
Nodes (12): DateTimeOffset, HashSet, int, long, ReadOnlySpan, string, ImageAssets, SavedAsset (+4 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.04
Nodes (45): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ScriptDialogOpeningEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, Action, bool (+37 more)

### Community 410 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 411 - "TableView"
Cohesion: 0.13
Nodes (9): TableBackend, TableResponse, createTableWorkerBackend(), ADR-0252, Waiter, formatCount(), TableView, setup() (+1 more)

### Community 412 - "FakeTimeProvider"
Cohesion: 0.13
Nodes (7): DateTimeOffset, ITimer, TimerCallback, TimeSpan, ValueTask, FakeTimeProvider, FakeTimer

### Community 413 - "ModeToggleButton"
Cohesion: 0.29
Nodes (4): EventArgs, ICommand, ModeToggleButton, ToggleButton

### Community 414 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 415 - "0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser"
Cohesion: 0.33
Nodes (5): 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser, Alternatives considered, Consequences, Context, Decision

### Community 416 - "0346. Deleted files: a 3 s grace window, renamed away is deleted"
Cohesion: 0.40
Nodes (4): 0346. Deleted files: a 3 s grace window, renamed away is deleted, Consequences, Context, Decision

### Community 417 - "0347. A reload never discards input: applied in the page first, taken into Core from the echo"
Cohesion: 0.40
Nodes (4): 0347. A reload never discards input: applied in the page first, taken into Core from the echo, Consequences, Context, Decision

### Community 418 - "FolderWatchTests"
Cohesion: 0.28
Nodes (6): FolderEntryChange, Fact, Func, List, string, FolderWatchTests

### Community 419 - "syntaxMathText.ts"
Cohesion: 0.29
Nodes (10): eventAt(), mathTextConstruct, resolveMathText(), tokenizeMathText(), between(), data(), sequenceClose(), sequenceOpen() (+2 more)

### Community 420 - "styleFilter.ts"
Cohesion: 0.13
Nodes (21): ADR-0231, clamp(), component(), functional(), hex(), linear(), luminance(), NAMED (+13 more)

### Community 421 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 422 - "WorkspaceFileIndex"
Cohesion: 0.13
Nodes (13): bool, CancellationTokenSource, DateTime, HashSet, int, IReadOnlyList, List, object (+5 more)

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet"
Cohesion: 0.33
Nodes (5): 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet, Consequences, Context, Decision, Revisit

### Community 425 - "WorkspaceFileIndexTests"
Cohesion: 0.28
Nodes (8): CancellationToken, Task, CancellationToken, Fact, List, Task, TimeSpan, WorkspaceFileIndexTests

### Community 426 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.33
Nodes (5): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Amendment 2026-12-10 (folio-53e), Consequences, Context, Decision

### Community 427 - "0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation"
Cohesion: 0.40
Nodes (4): 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation, Alternatives considered, Consequences, Decision

### Community 428 - "0252. Table view: parse in a worker, cap rows, reuse the preview's render state"
Cohesion: 0.40
Nodes (4): 0252. Table view: parse in a worker, cap rows, reuse the preview's render state, Alternatives considered, Consequences, Decision

### Community 429 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 430 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 431 - "0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content"
Cohesion: 0.40
Nodes (4): 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content, Consequences, Context, Decision

### Community 432 - "0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore"
Cohesion: 0.40
Nodes (4): 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore, Consequences, Context, Decision

### Community 433 - "definitions"
Cohesion: 0.05
Nodes (39): acceptHunk, crlf, dark, editor, eolChange, highContrast, host, lf (+31 more)

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.15
Nodes (20): Editor, Fact, Func, Html, ITestOutputHelper, JsonElement, RecordingLauncher, RecordingOpener (+12 more)

### Community 435 - "TestWorkspace"
Cohesion: 0.20
Nodes (8): TestWorkspace, AutomationElement, CancellationToken, Fact, string, Task, Window, ShellFeatureTests

### Community 436 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 437 - "IWorkspaceFileSystem"
Cohesion: 0.11
Nodes (11): EnumerationOptions, IEnumerable, IWorkspaceFileSystem, PhysicalWorkspaceFileSystem, WorkspaceEntry, IEnumerable, ManualResetEventSlim, SlowFileSystem (+3 more)

### Community 438 - "PlacementRect"
Cohesion: 0.11
Nodes (13): Left, IReadOnlyList, IReadOnlyList, IReadOnlyList, string, TestMonitor, PlacementRect, IReadOnlyList (+5 more)

### Community 439 - "HtmlPreviewSessionTests"
Cohesion: 0.17
Nodes (14): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, List, Path (+6 more)

### Community 440 - "EditorHelpersTests"
Cohesion: 0.16
Nodes (9): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Fact, InlineData, Theory (+1 more)

### Community 441 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 442 - "Folio.Core.Ipc"
Cohesion: 0.05
Nodes (30): Folio.Core.Tests.Ipc, Folio.Core.Tests.CommandLine, Folio.Core.CommandLine, Folio.Core.Ipc, int, ExitCodes, OpenTarget, AutomationException (+22 more)

### Community 444 - "0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`"
Cohesion: 0.40
Nodes (4): 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`, Consequences, Context, Decision

### Community 445 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 446 - ".ReadAllBytes"
Cohesion: 0.16
Nodes (10): Buffer, CancellationToken, Count, FileShare, SafeFileHandle, Task, SharedFile, Fact (+2 more)

### Community 447 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 448 - ".StartAsync"
Cohesion: 0.12
Nodes (22): Fact, string, Task, ContentPolicyTests, Func, Task, TimeSpan, Action (+14 more)

### Community 449 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 450 - "properties"
Cohesion: 0.11
Nodes (18): description, $ref, RenderCompletedPayload, ViewReadyPayload, description, type, blockErrors, durationMs (+10 more)

### Community 451 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 452 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 453 - "preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 454 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 455 - "0331. Maps: static, inline data only, properties as plain text, checked input with limits"
Cohesion: 0.40
Nodes (4): 0331. Maps: static, inline data only, properties as plain text, checked input with limits, Consequences, Context, Decision

### Community 456 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 457 - "ShellKeyMap"
Cohesion: 0.19
Nodes (11): bool, FrozenSet, HashSet, int, IReadOnlySet, long, AcceleratorKey, EditorKeyRouter (+3 more)

### Community 458 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 459 - "IFileOperation"
Cohesion: 0.14
Nodes (3): IFileOperationProgressSink, IntPtr, IFileOperation

### Community 460 - "ThemeService"
Cohesion: 0.15
Nodes (10): bool, ILogger, string, ThemeService, ThemeMode, IThemeService, ThemeVariant, FixedTheme (+2 more)

### Community 461 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 462 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 463 - "IShellItem"
Cohesion: 0.13
Nodes (4): IShellItem, bool, string, DeleteSink

### Community 465 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.13
Nodes (9): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, List, string, TimeSpan, DocumentChangeStateMachineTests (+1 more)

### Community 467 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+7 more)

### Community 469 - "NavigationGuard"
Cohesion: 0.16
Nodes (6): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard

### Community 470 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest"
Cohesion: 0.16
Nodes (15): Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList, JsonElement, KeyValuePair, Regex (+7 more)

### Community 474 - "WaitTracker"
Cohesion: 0.19
Nodes (8): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 481 - "EditorHarness"
Cohesion: 0.13
Nodes (15): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+7 more)

### Community 483 - ".Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects"
Cohesion: 0.13
Nodes (11): PngServer, CoreWebView2Settings, CancellationTokenSource, Fact, int, IPAddress, string, Task (+3 more)

### Community 484 - ".ListIn"
Cohesion: 0.39
Nodes (4): Fact, IReadOnlyList, List, WorkspaceTreeListerTests

### Community 488 - "SuspensionTests"
Cohesion: 0.15
Nodes (11): IReadOnlyList, List, object, EventLog, Fact, Task, TimeSpan, SuspensionTests (+3 more)

### Community 493 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 494 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 495 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 496 - "LoopbackHttpServer"
Cohesion: 0.18
Nodes (9): Body, Head, TcpClient, CancellationTokenSource, Func, List, Task, TcpListener (+1 more)

### Community 497 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 498 - "Folio.Core.Workspace"
Cohesion: 0.15
Nodes (7): Folio.Core.Search, Folio.Core.Workspace, Folio.Core.Tests.Search, Folio.Core.Tests.Workspace, IOException, RecycleBinException, WorkspaceOperationException

### Community 501 - "0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits"
Cohesion: 0.40
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 502 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 503 - "Folio.Core.Logging"
Cohesion: 0.12
Nodes (8): Folio.Core.Tests.Logging, Folio.Core.Logging, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, LogPrivacy

### Community 504 - "FindInFilesPanel"
Cohesion: 0.13
Nodes (9): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, FindInFilesPanel, PanePeer, UserControl (+1 more)

### Community 505 - ".ReadTextAsync"
Cohesion: 0.20
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 506 - "FakeClock"
Cohesion: 0.24
Nodes (7): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, TimeProvider, TimeZoneInfo

### Community 507 - "UiThreadMailbox"
Cohesion: 0.09
Nodes (13): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, ConcurrentQueue (+5 more)

### Community 508 - "csvReload.spec.ts"
Cohesion: 0.16
Nodes (7): ANIMATED, open(), REDUCED, reload(), request(), ADR-0352, ADR-0370

### Community 509 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

### Community 510 - "ShellRecycleBin"
Cohesion: 0.24
Nodes (7): CancellationToken, DllImport, int, Task, uint, FileOperationClass, ShellRecycleBin

### Community 512 - "Folio.ViewModels.QuickOpen"
Cohesion: 0.20
Nodes (8): Folio.App.Wpf.QuickOpen, Folio.ViewModels.QuickOpen, DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText, TextSegment

### Community 513 - "IDisposable"
Cohesion: 0.06
Nodes (27): Exclude, Handle, IDisposable, Root, ChangeEvent, ChannelReader, Func, IDisposable (+19 more)

### Community 515 - "Monaco"
Cohesion: 0.19
Nodes (10): ADR-0281, DiffViewOptions, initMonaco(), Monaco, ADR-0025, ADR-0121, TaskToggler, ADR-0280 (+2 more)

### Community 516 - ".A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones"
Cohesion: 0.23
Nodes (7): AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan, WorkspaceTreeTests

### Community 517 - "TabDragTracker"
Cohesion: 0.15
Nodes (12): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragTracker (+4 more)

### Community 518 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 520 - "0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism"
Cohesion: 0.25
Nodes (7): 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 521 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 522 - ".Run"
Cohesion: 0.07
Nodes (25): AutomationHost, DispatcherUnhandledExceptionEventArgs, ILogger, string, App, bool, CancellationToken, DispatcherTimer (+17 more)

### Community 523 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 525 - "RecentStoreOptions"
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

### Community 526 - "FolioSettings"
Cohesion: 0.24
Nodes (11): double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings, HtmlSettings (+3 more)

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 529 - "record-mermaid.ts"
Cohesion: 0.17
Nodes (9): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+1 more)

### Community 530 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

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

### Community 536 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 537 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 538 - "AppPagePolicyTests"
Cohesion: 0.23
Nodes (5): Uri, Fact, InlineData, Theory, AppPagePolicyTests

### Community 539 - "FuzzyMatcher"
Cohesion: 0.24
Nodes (7): int, List, FuzzyHit, FuzzyMatch, FuzzyMatcher, FuzzyRanking, MatchRange

### Community 540 - "0511. A confirmed Revert, Reopen or Reload discards only what the user saw"
Cohesion: 0.33
Nodes (5): 0511. A confirmed Revert, Reopen or Reload discards only what the user saw, Alternatives, Consequences, Context, Decision

### Community 541 - "sort.ts"
Cohesion: 0.35
Nodes (10): createCollator(), isBlank(), isNumericColumn(), nextSort(), parseNumber(), SortDirection, sortedOrder(), ADR-0251 (+2 more)

### Community 542 - "0340. File change monitor: watcher, coalescer, probe, events"
Cohesion: 0.33
Nodes (5): 0340. File change monitor: watcher, coalescer, probe, events, Amendment 2026-12-10 (folio-53e): a read can make another program's atomic save fail, Consequences, Context, Decision

### Community 543 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 544 - "StatusEncodingButton"
Cohesion: 0.40
Nodes (5): EncodingDisplay, LineEndingDisplay, StatusEncodingButton, StatusLineEndingButton, Button

### Community 545 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

### Community 546 - "PendingRequest"
Cohesion: 0.20
Nodes (8): CancellationTokenRegistration, ITimer, TaskCompletionSource, TimeSpan, IncomingItem, PendingRequest, TransferTimeoutItem, WorkItem

### Community 547 - "UserContentLockdown"
Cohesion: 0.22
Nodes (6): CoreWebView2ContextMenuItem, CoreWebView2ContextMenuRequestedEventArgs, IList, CoreWebView2Settings, FrozenSet, UserContentLockdown

### Community 548 - "0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows"
Cohesion: 0.40
Nodes (4): 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows, Consequences, Context, Decision

### Community 549 - "0510. Host edits converge on the page and rebase past a racing keystroke"
Cohesion: 0.40
Nodes (4): 0510. Host edits converge on the page and rebase past a racing keystroke, Consequences, Context, Decision

### Community 550 - "RequestBlocker"
Cohesion: 0.16
Nodes (11): Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2Environment, CoreWebView2WebResourceRequestedEventArgs, Func, string (+3 more)

### Community 551 - "0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places"
Cohesion: 0.40
Nodes (5): 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47), Consequences, Context, Decision

### Community 552 - ".GetFileInformationByHandle"
Cohesion: 0.25
Nodes (8): ByHandleFileInformation, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation, FileLinks

### Community 553 - "HtmlViewKeys"
Cohesion: 0.25
Nodes (7): FrozenDictionary, HashSet, int, Key, ModifierKeys, HtmlKeyDecision, HtmlViewKeys

### Community 555 - ".TearOffPlacement"
Cohesion: 0.20
Nodes (7): DpiScale, Vector, TabDragCompletedEventArgs, Point, Size, Vector, TabDropHandler

### Community 556 - "IUiDispatcher"
Cohesion: 0.10
Nodes (11): Action, Task, WpfUiDispatcher, IUiDispatcher, Action, InlineDispatcher, Action, CountingDispatcher (+3 more)

### Community 557 - ".Ten_thousand_matches_stream_into_the_shown_panel_without_blocking_the_UI_thread"
Cohesion: 0.24
Nodes (7): DependencyObject, double, Fact, FrameworkElement, string, Task, FindInFilesPanelTests

### Community 558 - ".StopAsync"
Cohesion: 0.18
Nodes (5): Task, Task, long, Task, UiResponsiveness

### Community 559 - ".TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched"
Cohesion: 0.29
Nodes (6): Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests, Trait

### Community 560 - ".ApplyReloadAsync"
Cohesion: 0.27
Nodes (8): ReloadOutcome, Action, PageEdit, CancellationToken, Task, IEditorPageLink, PageEditOutcome, PageReplacement

### Community 561 - "mermaid.test.ts"
Cohesion: 0.28
Nodes (5): MermaidApi, block(), Fake, page(), ADR-0290

### Community 562 - ".Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file"
Cohesion: 0.31
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, QuickOpenTests

### Community 563 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 564 - ".Log"
Cohesion: 0.24
Nodes (6): EventId, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 565 - ".IsInMenu"
Cohesion: 0.32
Nodes (3): DependencyObject, IInputElement, KeyboardFocusChangedEventArgs

### Community 566 - "PathPolicy"
Cohesion: 0.24
Nodes (4): PathPolicy, StringComparer, InlineData, Theory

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
Cohesion: 0.29
Nodes (7): 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate, Alternatives considered, Amendment 2026-12-10 (ADR 0407; folio-7kw.11), Consequences, Context, Decision, References

### Community 572 - "imageSettle.test.ts"
Cohesion: 0.27
Nodes (6): DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled(), loading, original, released

### Community 573 - "xssCorpus.ts"
Cohesion: 0.24
Nodes (7): ADR-0230, ADR-0260, ADR-0300, ADR-0331, XssCase, MERMAID_XSS_CORPUS, ADR-0290

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view"
Cohesion: 0.33
Nodes (5): 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view, Consequences, Context, Decision, References

### Community 576 - "Folio.ViewModels.Search"
Cohesion: 0.22
Nodes (3): Folio.ViewModels.Search, Folio.App.Wpf.Input, HtmlKeyAction

### Community 577 - "BridgeVersion.cs"
Cohesion: 0.50
Nodes (3): long, BridgeVersion, HandshakeOutcome

### Community 578 - "0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does"
Cohesion: 0.29
Nodes (7): 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does, Alternatives considered, Consequences, Context, Decision, How the time-of-check/time-of-use gap is closed, References

### Community 580 - "0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle"
Cohesion: 0.29
Nodes (6): 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences, Context, Decision, References

### Community 581 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 582 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 583 - "0332. The map scope allowlist"
Cohesion: 0.40
Nodes (4): 0332. The map scope allowlist, Consequences, Context, Decision

### Community 584 - "0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)"
Cohesion: 0.40
Nodes (4): 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR), Consequences, Context, Decision

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "ObservableObject"
Cohesion: 0.36
Nodes (8): ObservableObject, bool, int, IReadOnlyList, string, FindInFilesFileViewModel, FindInFilesMatchViewModel, FindInFilesRowKind

### Community 587 - ".Apply"
Cohesion: 0.52
Nodes (3): UTF8Encoding, SnapFiles, SnapStep

### Community 588 - "ApplyEditsReason"
Cohesion: 0.33
Nodes (5): ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, IReadOnlyList, DocApplyEditsPayload

### Community 589 - ".Format"
Cohesion: 0.36
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted"
Cohesion: 0.50
Nodes (3): 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted, Decision, Tests

### Community 592 - "0520. Workspace tree: what it lists, how it filters, and how it follows the active tab"
Cohesion: 0.33
Nodes (5): 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab, Alternatives considered, Context, Decision, References

### Community 594 - "0521. Workspace file operations never overwrite"
Cohesion: 0.33
Nodes (5): 0521. Workspace file operations never overwrite, Alternatives considered, Context, Decision, References

### Community 595 - "0522. Delete moves to the Recycle Bin only, through IFileOperation"
Cohesion: 0.33
Nodes (5): 0522. Delete moves to the Recycle Bin only, through IFileOperation, Context, Decision, References, Verification

### Community 596 - "0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice"
Cohesion: 0.33
Nodes (5): 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice, Alternatives considered, Context, Decision, References

### Community 600 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 601 - "editingHarness.ts"
Cohesion: 0.39
Nodes (8): SelectionLike, applyEdits(), Doc, offsetOf(), parse(), render(), source(), format()

### Community 602 - "Fixture"
Cohesion: 0.25
Nodes (7): ActivationWindow, IInputElement, List, Menu, MenuItem, ValueTask, Fixture

### Community 603 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 604 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 605 - "0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network"
Cohesion: 0.40
Nodes (4): 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network, Consequences, Context, Decision

### Community 606 - "0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`"
Cohesion: 0.40
Nodes (4): 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`, Consequences, Context, Decision

### Community 607 - "0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page"
Cohesion: 0.40
Nodes (5): 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page, Amendment 2026-12-10 (ADR 0407; folio-s47), Consequences, Context, Decision

### Community 608 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 609 - "0523. Live tree updates: one folder watch per workspace, routed by root"
Cohesion: 0.40
Nodes (4): 0523. Live tree updates: one folder watch per workspace, routed by root, Context, Decision, References

### Community 611 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 612 - "0281. A task toggle is one Monaco edit, verified against the buffer"
Cohesion: 0.50
Nodes (3): 0281. A task toggle is one Monaco edit, verified against the buffer, Alternatives rejected, Decision

### Community 613 - "0323. Snapshots neutralize charts with relative data (temporary)"
Cohesion: 0.50
Nodes (3): 0323. Snapshots neutralize charts with relative data (temporary), Context, Decision

### Community 614 - "0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing"
Cohesion: 0.29
Nodes (6): 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing, Alternatives considered, Consequences, Context, Decision, References

### Community 615 - "Row"
Cohesion: 0.67
Nodes (3): Row, FullPath, StackPanel

### Community 616 - "WorkspaceTree"
Cohesion: 0.67
Nodes (3): WorkspaceTree, Items, WorkspaceTreeView

### Community 617 - "0505. Find in Files results reach the UI thread in coalesced batches, sorted by path"
Cohesion: 0.29
Nodes (6): 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path, Alternatives considered, Context, Decision, Measured, References

### Community 630 - "0506. Opening a Find in Files match: the window's open path, then view.reveal at the match"
Cohesion: 0.29
Nodes (6): 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match, Alternatives considered, Consequences, Context, Decision, References

### Community 631 - "0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes"
Cohesion: 0.29
Nodes (6): 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes, Alternatives considered, Consequences, Context, Decision, References

### Community 632 - "0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes"
Cohesion: 0.29
Nodes (6): 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes, Consequences and limits, Context, Decision, Measured, References

### Community 633 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

### Community 634 - "ChangeOrigin"
Cohesion: 0.48
Nodes (3): ChangeOrigin, ChangeOriginJsonConverter, ChangeOriginWire

### Community 635 - "LogLevel"
Cohesion: 0.48
Nodes (3): LogLevel, LogLevelJsonConverter, LogLevelWire

### Community 636 - "0508. The folders Find in Files skips stay a constant for now (no settings key)"
Cohesion: 0.33
Nodes (5): 0508. The folders Find in Files skips stay a constant for now (no settings key), Consequences, Context, Decision, References

### Community 637 - "0540. Quick Open scoring: subsequence match, best alignment, filename over folder"
Cohesion: 0.33
Nodes (5): 0540. Quick Open scoring: subsequence match, best alignment, filename over folder, Consequences, Context, Decision, References

### Community 638 - "M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M2 results, Known issues, M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)

### Community 639 - "M3 External change detection  (status: gate passed, tag m3, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M3 results, Known issues, M3 External change detection  (status: gate passed, tag m3, 2026-12-10)

### Community 640 - "M4 HTML  (status: gate passed, tag m4, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M4 results, Known issues, M4 HTML  (status: gate passed, tag m4, 2026-12-10)

### Community 641 - "Workspace folder tree (folio-y2u.1)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-y2u.1 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Workspace folder tree (folio-y2u.1)

### Community 642 - "Find in Files panel (folio-y2u.6)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Find in Files panel (folio-y2u.6), Known issues / unverified, Results (folio-y2u.6 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 643 - "M1 Shell  (status: gate passed, tag m1, 2026-12-10)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M1 results, Known issues, M1 Shell  (status: gate passed, tag m1, 2026-12-10)

### Community 644 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 645 - "IFindInFilesHost"
Cohesion: 0.33
Nodes (4): IFindInFilesHost, FindHost, DocumentTabViewModel, FakeHost

### Community 647 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 648 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 649 - "0390. Raw HTML with an author background and no colour gets a contrasting text colour"
Cohesion: 0.40
Nodes (4): 0390. Raw HTML with an author background and no colour gets a contrasting text colour, Consequences, Context, Decision

### Community 650 - "0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped"
Cohesion: 0.40
Nodes (4): 0391. Gantt axis: drop duplicate neighbouring ticks; the raw HTML `<sub>` is not clipped, Consequences, Context, Decision

### Community 651 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 652 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 653 - "M5 Workspace  (status: in progress; sections below are per task, the milestone entry is written at its gate)"
Cohesion: 0.40
Nodes (5): Keystrokes during a reopen from Core (folio-ea2), M5 Workspace  (status: in progress; sections below are per task, the milestone entry is written at its gate), Outline panel (folio-y2u.2), Quick Open (folio-y2u.3), Rendering fixes (folio-cdg, folio-124)

### Community 656 - "FindPanel"
Cohesion: 0.50
Nodes (4): IsOpen, Window.FindInFiles, FindPanel, FindInFilesPanel

### Community 657 - "0132. Every save first flushes the page and checks the LF hash"
Cohesion: 0.50
Nodes (3): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision

### Community 658 - "0222. Status bar: word count, render status and clickable items"
Cohesion: 0.50
Nodes (3): 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision

### Community 659 - "0356. The "What changed" bar: placement, lifetime, keyboard, accessibility"
Cohesion: 0.50
Nodes (3): 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility, Consequences, Decision

### Community 660 - "0512. Inventory of host edits and how each meets a racing keystroke"
Cohesion: 0.50
Nodes (3): 0512. Inventory of host edits and how each meets a racing keystroke, Decision, Known gap

## Knowledge Gaps
- **2417 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+2412 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **50 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `TextDocument` connect `TextDocument` to `HtmlPreviewSession`, `DocumentChangeStateMachine`, `Pipeline`, `SessionRestoreTests`, `.ApplyReloadAsync`, `BridgeSessionReloadTests`, `.ComputeEdits`, `.Of`, `.RestoreAsync`, `SessionCoordinator`, `.ApplyEdits`, `BridgeSession`, `ViewMode`, `DocumentChangeStateMachineTests`, `SessionStore`, `.LoadAsync`, `BridgeSessionHostEditRaceTests`, `StoreRecorder`, `DocumentCodecTests`, `.SeedAsync`, `.ApplyEdits`, `DocumentTabViewModel`, `.SaveAsync`, `ExternalChangeViewModel`, `SessionCoordinatorTests`, `DocumentEncoding`?**
  _High betweenness centrality (0.041) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `IDisposable`, `BridgeSessionCustomCssTests`, `IUiDispatcher`, `.ApplyReloadAsync`, `BridgeSessionContentTests`, `TabEditor`, `EditorHostContext`, `BridgeSessionReloadTests`, `.RunAsync`, `PasteImageTests`, `BridgeEndpoint`, `EditorWebView`, `.Of`, `BridgeTestPage`, `ApplyEditsReason`, `BridgeEndpointTests`, `ViewMode`, `TextDocument`, `Folio.Core.Bridge.Protocol`, `BridgeSessionHostEditRaceTests`, `BridgeSessionDiffTests`, `BridgeRecords.g.cs`, `FakeDialogs`, `ExternalChangeViewModel`, `AppViewModel`?**
  _High betweenness centrality (0.039) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `IFindInFilesHost`, `IDocumentLinkOpener`, `.Run`, `.TearOffPlacement`, `.ApplyReloadAsync`, `HtmlPreviewTests`, `WindowViewModel`, `WorkspaceFileOperationsTests`, `TabEditor`, `EditorHostContext`, `PasteImageTests`, `TabDragTests`, `MainWindow`, `SessionCoordinator`, `ObservableObject`, `.ApplyEdits`, `BridgeSession`, `Folio.ViewModels.Shell`, `.OpenDocumentAsync`, `SessionStore`, `WaitTracker`, `TabDragDecision`, `DocumentTabControl`, `TextDocument`, `EncodingAndLineEndingTests`, `Folio.Core.Bridge.Protocol`, `BridgeSessionHostEditRaceTests`, `BannerScene`, `TabEditorTests`, `FakeDialogs`, `.SaveAsync`, `.NewDocument`, `ExternalChangeViewModel`, `AppViewModel`, `Folio.Core.Documents`, `DocumentEncoding`?**
  _High betweenness centrality (0.031) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _2417 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05263157894736842 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
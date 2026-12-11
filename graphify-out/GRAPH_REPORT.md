# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 1067 files · ~882,363 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 14975 nodes · 34849 edges · 711 communities (663 shown, 48 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 3214 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `b549a627`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- 6. Bridge v1 protocol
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
- Progress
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
- AppViewModel
- .RunAsync
- preview.ts
- .NewIdentity
- monacoAdapter.ts
- .StartAsync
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
- session.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeSession
- TabEditor
- Folio.Core.Paths
- Folio.ViewModels.Shell
- SettingsSchema
- toHast.ts
- .Create
- WindowViewModelTests
- SessionStore
- SnapStepTests
- RenderResponse
- .LoadAsync
- DocumentTabControl
- .CreateRestored
- EncodingAndLineEndingTests
- properties
- .NewDocument
- DocumentCodecTests
- .Find
- SettingsViewModel
- Window
- blockPolicy.ts
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- exporter.test.ts
- DocumentDataFilesTests
- .SaveAsync
- AppViewModelTests
- .Advance
- main.ts
- BridgeMessages
- ExternalChangeViewModel
- .Run
- CommandPaletteWindow
- Folio.Core.Documents
- docId
- WebViewBridgeTransport
- richCopy.test.ts
- .Split
- JumpListTests
- .Resolve
- DocumentEncoding
- PlacementRect
- CommandTests
- SnapRunner
- dependencies
- CancellationToken
- SpareEditorTests
- HtmlPreviewSession
- UiThreadMonitor
- IDisposable
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- PrintJobChoicesTests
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
- .WriteSettings
- pageHost.test.ts
- .FetchTextAsync
- properties
- .RenderPdfAsync
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- .FindChild
- UiLatencyProbe
- ForegroundWatcher
- highlight.ts
- TestWorkspace
- EngineHarness
- Monaco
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
- ExternalChangeService
- mermaidPolicy.ts
- protocol.ts
- TransferRef
- DiffView
- CommandRegistry
- BridgeSessionContentTests
- HtmlDocumentExport
- EditorHostContext
- PasteImageTests
- GcPauseRecorder
- UiaDriver
- MainWindow
- .ComputeEdits
- TabDragTracker
- ForwardedShortcut
- ReplaceRenameCollisionTests
- HtmlDocumentExportTests
- FileChangeMonitor
- AutomationCaptureTests
- RecordingLoggerFactory
- asyncBlocks.ts
- TextRange
- .BuildAsync
- WhatChanged
- CommandPaletteViewModel
- NativeStack
- FindInFilesViewModel
- EditorHelpersTests
- AppPaths
- ScrollSync
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- IClipboard
- FolioApp
- session.test.ts
- RemoteAddressGuard
- ExternalChangeServiceTests
- DocFlushResult
- FakeFolderChangeSource
- BridgeSessionHostEditRaceTests
- required
- TextDocument
- Folio.UiTests
- diff.spec.ts
- BannerScene
- BannerPeer
- Folio.Core.Workspace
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
- HtmlExportImagesTests
- GlobPattern
- HostEditRebaseTests
- .ReadAllBytes
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- WorkspaceTreeView
- vegaPolicy.ts
- WorkspaceViewModelTests
- ResourceDictionary
- TabDragTests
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
- renderer.ts
- AutosaveStatusTests
- WorkspaceFileOperationsTests
- .Resolve
- rtf.ts
- BridgeSessionReloadTests
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- LinkOpenOutcome
- 0200. LaTeX is out of the initial release
- AutosaveStatusViewModel
- ContentPolicy
- QuickOpenViewModelTests
- InstanceClient
- Folio.Snap
- IAsyncDisposable
- GitIgnoreFile
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- .FetchAsync
- HtmlExportTests
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- helpers.ts
- Task
- WorkspaceTreeLister
- .With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- ExportResources
- tokenizeAbbrDefinition
- .EnumerateCore
- Folio.UiTests
- index.ts
- .IsAppOrigin
- .StartWatching
- Folio.Core.Bridge.Protocol
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- asyncBlocksPage.test.ts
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
- .Parse
- .Normalize
- WindowCapture
- UserControl
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- TextSearcher
- 0217. Bidirectional scroll sync and preview scroll preservation
- FindInFilesViewModelTests
- EditorKeyRouterTests
- UserContentTests
- QuickOpenViewModel
- .#render
- preview.spec.ts
- TestUiThread
- FuzzyMatcherTests
- FileChangeMonitorTests
- ChromeCheckTests
- IEditorPageLink
- .From
- mermaid.ts
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- FakeFileSystem
- snapshots.spec.ts
- .Dispose
- Folio.Core.Preview
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- DialogService
- BridgeEnums.g.cs
- scripts
- IWorkspaceShell
- Settings/SettingsTestSupport.cs
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- .SaveNew
- HtmlPreviewView
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- csv/table.ts
- nodes.ts
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- FolderWatchTests
- syntaxMathText.ts
- styleFilter.ts
- PrintDocumentView
- WorkspaceFileIndex
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- WorkspaceFileIndexTests
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- CopyRichTextTests
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- Window
- Folio.Core.Logging
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- definitions
- HtmlPreviewTests
- BridgeTestPage
- .EmbedAsync
- GatedFileSystem
- .Choose
- HtmlPreviewSessionTests
- .Parse
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- .Create
- csv/README.md
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0292. What a document may configure in Mermaid
- .CheckUrl
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- .StartAsync
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- BackgroundPrimaryProcess
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- PdfExportFileTests
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- .FitTo
- ShellKeyMap
- RichClipboardTests
- IFileOperation
- ThemeService
- HtmlExportFileTests
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- IShellItem
- mdast-util-definition-list
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- DocumentChangeStateMachineTests
- .RewriteAsync
- shiki
- NavigationGuard
- changedRegions.ts
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- SnapManifest.cs
- InstanceIdentityTests
- mermaidElk.ts
- mermaidKatex.ts
- navigate.ts
- ExportCss
- PreserveSig
- micromark-util-character
- Task
- micromark-util-resolve-all
- UserContentScriptsTests
- .ListIn
- unified
- remark-gfm
- topojson-client
- ForeignPipeTests
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- syntaxMark.ts
- 0320. Render-complete waits for the images of the render
- LoopbackHttpServer
- .QueryScheduling
- Parsers
- vega-interpreter
- topojson-client.d.ts
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- ShellTests
- FindInFilesPanel
- .ReadTextAsync
- .A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture
- UiThreadMailbox
- DllImport
- .SendAsync
- ShellRecycleBin
- micromark-util-symbol
- ThemeCustomCssPayload
- IAutomationHandler
- vega
- BrowserFreezer
- themes.spec.ts
- FakeTimeProvider
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- 0501. Find in Files defaults and limits: skipped folders, size and match caps, regex timeout, parallelism
- 0324. The host confirms the page's render state before a capture
- NativeClipboard
- Kind
- 0342. Polling fallback and poll-only network and WSL paths
- RecentStoreOptions
- .MakeNonActivating
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- .ShellRenderedAsync
- record-mermaid.ts
- 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted
- 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules
- 0503. Find in Files engine contract: a run with a result stream, a summary that never throws, newest search wins
- Gesture
- .Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file
- HighlightedText
- RecordingLauncher
- 0511. A confirmed Revert, Reopen or Reload discards only what the user saw
- TinyHttpServer
- 0340. File change monitor: watcher, coalescer, probe, events
- 0341. Self-save suppression: registration before the write, no time window after it
- StatusEncodingButton
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- ChromeGuardTests
- Sidebar
- 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows
- 0510. Host edits converge on the page and rebase past a racing keystroke
- RequestBlocker
- SnapCommandStepTests
- .A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones
- HtmlViewKeys
- IShellItem
- Export an HTML document (folio-u6y.5)
- FakeDispatcher
- .CaptureComposed
- IDialogService
- .File_Export_PDF_writes_a_pdf_of_an_html_document_and_reports_that_its_scripts_did_not_run
- PrintExportTests
- mermaid.test.ts
- .ConnectAsync
- ShellRecycleBinTests
- NullToCollapsed
- .IsInMenu
- PathPolicy
- 0400. The rendered HTML view runs in its own WebView2 environment, on its own thread, with no bridge
- 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable
- 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position
- 0403. The HTML view never navigates away: clicked links go to the system browser or open in Folio, at most once a second
- 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate
- TestApp
- IBridgeTransport
- 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored
- 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view
- .ReopenFromCoreAsync
- AnyType
- 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does
- Lru
- 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle
- 0532. view.reveal selects a range: optional endLine and endColumn
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- 0332. The map scope allowlist
- .Log
- 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet
- UserContentWebEnvironment
- WaitCompletion
- ValueTask
- EolKind
- 0513. Reopening the page from Core reads and folds the page's text first
- enum
- 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab
- .Create
- 0521. Workspace file operations never overwrite
- 0522. Delete moves to the Recycle Bin only, through IFileOperation
- 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice
- fragment.ts
- 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script
- 0534. View > Toggle Outline: a host command and the view.toggleOutline event
- .Run
- gemoji
- FakeClock
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0221. Line-ending conversion and the page's model EOL
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- 0523. Live tree updates: one folder watch per workspace, routed by root
- 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request
- 0601. HTML export images: page tokens, embedded by the host under the preview's own rules
- 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP
- required
- 0504. Find in Files query: Ctrl+Shift+F, the selection as seed, search while typing
- Row
- WorkspaceTree
- 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path
- mdast-util-from-markdown
- mdast-util-math
- micromark-extension-math
- property-information
- remark-frontmatter
- .Format
- PrintSettingsTests
- 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures
- unist-util-visit
- vega-lite
- 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match
- 0507. Find in Files panel: in the window's left pane, in place of the folder tree; Escape cancels, then closes
- 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes
- 0611. Print the export document in a hidden, locked-down WebView2
- Export to PDF and Print (folio-u6y.1)
- 0508. The folders Find in Files skips stay a constant for now (no settings key)
- 0540. Quick Open scoring: subsequence match, best alignment, filename over folder
- M2 Editor and Markdown  (status: gate passed, tag m2, 2026-12-10)
- M3 External change detection  (status: gate passed, tag m3, 2026-12-10)
- M4 HTML  (status: gate passed, tag m4, 2026-12-10)
- Workspace folder tree (folio-y2u.1)
- Find in Files panel (folio-y2u.6)
- M1 Shell  (status: gate passed, tag m1, 2026-12-10)
- ShellActivation
- Host
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0321. Playwright snapshot tests over the fixtures
- 0390. Raw HTML with an author background and no colour gets a contrasting text colour
- 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view
- 0542. Quick Open without a folder: recent files and Open Folder
- 0543. Quick Open command, shortcut and window
- M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)
- 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme
- FolioLogging
- TabInsertionAdorner
- hast-util-sanitize
- 0072. Shell UI tests never send real input to the foreground window
- .Parse
- 0216. Interim preview link and image policy until sanitization and remote content land
- yaml
- 0360. The change banner and the tab marker
- Copy rendered selection as rich text (folio-u6y.3)
- 0182. Prune the recent list after first paint, on the thread pool
- IpcProtocol
- construct
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text
- 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes
- 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting
- 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places
- 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page
- DocumentPrintingTests
- 0235. Content policy bridge messages and the page's typed `request()`
- 0612. Print and PDF scope: Markdown only for 1.0 work so far
- 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame
- WpfUiDispatcher
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0284. A relative link's `#fragment` reveals the heading, through `editor.action`
- 0525. Opening a folder: the window's workspace, or a new window
- 0603. In no-activate mode the Save dialog is the shell's own path prompt
- 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source
- 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host
- Self-contained HTML export (folio-u6y.2)
- hast-util-raw
- M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)
- htmlDocumentExport.spec.ts
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0322. Snapshot baselines are compared in CI with a tolerance
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- Print and PDF of HTML documents (folio-hgo)
- 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows
- 0379. Folio.Snap rejects a capture that has no WPF chrome
- IpcException
- IExternalLauncher
- FindPanel
- BridgeException
- 0253. Table view: scroll sync by source line, off while sorted
- 0133. One build id, stamped into Folio.exe and the editor bundle
- 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted
- 0245. Minimal page-to-host request helper
- BridgeConstants.g.cs
- CommandIds.cs
- Icon
- MainMenu
- OpenRecentMenu
- SidebarColumn
- SidebarHeader
- WorkspaceContextMenu
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- 0283. Task toggle tests: what is covered where
- 0323. Snapshots neutralize charts with relative data (temporary)
- 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility
- .Gestures_are_shown_the_way_they_are_printed_on_keys

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 153 edges
2. `BridgeSession` - 124 edges
3. `TextDocument` - 112 edges
4. `HtmlPreviewView` - 94 edges
5. `AppViewModel` - 89 edges
6. `Folio.Core.Documents` - 88 edges
7. `EditorWebView` - 82 edges
8. `WindowViewModel` - 77 edges
9. `LivePreview` - 75 edges
10. `Folio.ViewModels.Shell` - 70 edges

## Surprising Connections (you probably didn't know these)
- `BridgeTestPage` --references--> `DiffOpenPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `BridgeTestPage` --references--> `ClipboardRichSelectionPayload`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/Generated/BridgeRecords.g.cs
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `UiaDriver` --references--> `Application`  [EXTRACTED]
  tools/Folio.Snap/UiaDriver.cs → src/Folio.App.Wpf/App.xaml
- `TabDragTests` --references--> `TabStripTarget`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs

## Import Cycles
- None detected.

## Communities (711 total, 48 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "6. Bridge v1 protocol"
Cohesion: 0.05
Nodes (40): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+32 more)

### Community 2 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.07
Nodes (27): Folio, 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats (+19 more)

### Community 3 - "SnapIntegrationTests"
Cohesion: 0.12
Nodes (13): ExitCode, ImageStats, StdErr, StdOut, Fact, string, TimeSpan, ImageStats (+5 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 5 - "Folio.Core.csproj"
Cohesion: 0.05
Nodes (41): AngleSharp, CommunityToolkit.Mvvm, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.TimeProvider.Testing, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk (+33 more)

### Community 6 - ".Compute"
Cohesion: 0.09
Nodes (19): Folio.Core.Tests, CancellationToken, ReadOnlySpan, Stream, Task, ContentHash, Fact, string (+11 more)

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

### Community 13 - "Progress"
Cohesion: 0.22
Nodes (8): Blockers, Built, Decisions, Deferred, Gate M0 results (2026-12-09), Known issues / follow-ups, M0 Scaffold  (status: gate passed, tag m0, 2026-12-09), Progress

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
Cohesion: 0.08
Nodes (14): ADR-0304, ADR-0306, ADR-0333, OutputChunk, ADR-0121, ADR-0133, ADR-0213, ADR-0263 (+6 more)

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

### Community 58 - "AppViewModel"
Cohesion: 0.02
Nodes (64): Placement, Dispatcher, IReadOnlyList, Point, Size, Vector, ITabDropShell, TabDropHandler (+56 more)

### Community 59 - ".RunAsync"
Cohesion: 0.19
Nodes (9): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+1 more)

### Community 60 - "preview.ts"
Cohesion: 0.06
Nodes (37): RenderCompletedPayload, TableBackend, TaskToggleOutcome, TaskToggleRequest, PatchStats, DEFAULT_PREVIEW_THRESHOLD_BYTES, EMPTY_TABLE, formatBytes() (+29 more)

### Community 61 - ".NewIdentity"
Cohesion: 0.06
Nodes (37): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+29 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (40): ADR-0124, MonacoContentChange, EolKind, Selection, TextEdit, TextRange, ThemeInfo, ThemeMode (+32 more)

### Community 63 - ".StartAsync"
Cohesion: 0.08
Nodes (29): HungProcess, InProcessPrimary, NamedWaitHandleOptions, string, InstanceIdentity, Func, int, ManualResetEventSlim (+21 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.12
Nodes (5): Fact, InlineData, string, Theory, CommandLineParserTests

### Community 65 - "mapDraw.ts"
Cohesion: 0.10
Nodes (34): RFC-7946, checkPair(), checkTopoGeometry(), clip(), describeProperties(), drawMap(), fmt(), GRATICULE_STEPS (+26 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (35): PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel, ConcurrentDictionary (+27 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.10
Nodes (25): Payload, ValueTask, CancellationToken, IReadOnlyList, OpenRequest, CancellationToken, ConcurrentQueue, Fact (+17 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.04
Nodes (54): Decorator, PageMessagesBefore, Policy, Uri, CoreWebView2Environment, Dispatcher, Func, Lock (+46 more)

### Community 70 - "client.ts"
Cohesion: 0.03
Nodes (95): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+87 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.18
Nodes (13): Session, SessionWriteStep, Buffer, CancellationToken, Fact, InlineData, Task, Theory (+5 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.07
Nodes (25): Document, RecoveredBuffer, CancellationToken, IReadOnlyList, Task, CloseGuard, CancellationToken, Task (+17 more)

### Community 73 - ".WriteAllBytes"
Cohesion: 0.10
Nodes (20): ICollection, CancellationToken, Exception, FileStream, int, List, ReadOnlySpan, AtomicWriter (+12 more)

### Community 74 - "FindInFilesRun"
Cohesion: 0.07
Nodes (24): IAsyncEnumerable, SearchState, bool, CancellationToken, int, IReadOnlyList, List, Lock (+16 more)

### Community 75 - "session.ts"
Cohesion: 0.05
Nodes (39): ADR-0122, ChangeOrigin, DocApplyEditsPayload, DocApplyEditsResult, DocFlushResult, DocGetTextResult, DocOpenResult, DocSavedPayload (+31 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.12
Nodes (15): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, Exception, FileStream (+7 more)

### Community 77 - "editing.ts"
Cohesion: 0.05
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.16
Nodes (11): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+3 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.15
Nodes (10): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+2 more)

### Community 81 - "BridgeSession"
Cohesion: 0.05
Nodes (32): EditorActionEventArgs, OutlineToggleEventArgs, ClipboardPasteImagePayload, ClipboardPasteImageResult, DiffStatePayload, ErrorReportPayload, RenderCompletedPayload, ViewReadyPayload (+24 more)

### Community 82 - "TabEditor"
Cohesion: 0.04
Nodes (46): Adopted, ColumnDefinition, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken (+38 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.04
Nodes (22): Folio.Snap.Tests, Folio.Core.Tests.Session, Folio.Core.Tests.Ipc, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.ViewModels.Session, Folio.Core.Tests.Recent, Folio.Core.Paths (+14 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.07
Nodes (14): Folio.App.Wpf.QuickOpen, Folio.App.Wpf.Services, Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.App.Wpf.CommandPalette, Folio.App.Wpf.Dialogs, Folio.ViewModels.Workspace (+6 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.10
Nodes (18): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode, JsonObject (+10 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 88 - "WindowViewModelTests"
Cohesion: 0.14
Nodes (5): DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.05
Nodes (53): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken, ConditionalWeakTable, DateTime (+45 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.12
Nodes (10): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair (+2 more)

### Community 91 - "RenderResponse"
Cohesion: 0.06
Nodes (27): AsyncBlockCounts, DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled(), DEBOUNCE_MS, RenderBackend, RenderRequest, RenderResponse (+19 more)

### Community 92 - ".LoadAsync"
Cohesion: 0.12
Nodes (12): EncodingFitReport, Task, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests (+4 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.09
Nodes (20): Control, DpiScale, Host, MouseEventArgs, bool, DependencyObject, DependencyProperty, double (+12 more)

### Community 94 - ".CreateRestored"
Cohesion: 0.22
Nodes (5): Guid, HashSet, Fact, Task, RestoredTabTests

### Community 95 - "EncodingAndLineEndingTests"
Cohesion: 0.14
Nodes (9): Id, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests (+1 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - ".NewDocument"
Cohesion: 0.13
Nodes (12): ILogger, Task, ShellSession, SessionRestoreResult, IReadOnlyList, SessionRestoreReport, CancellationToken, Fact (+4 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (7): Column, Line, Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 99 - ".Find"
Cohesion: 0.13
Nodes (13): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, Fact, Window (+5 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.09
Nodes (31): NumericParse, double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings (+23 more)

### Community 101 - "Window"
Cohesion: 0.04
Nodes (48): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+40 more)

### Community 102 - "blockPolicy.ts"
Cohesion: 0.03
Nodes (126): ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue(), CLOBBER_PREFIX (+118 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (19): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+11 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.16
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.08
Nodes (24): Action, IReadOnlyDictionary, TimeProvider, TimeSpan, BridgeDiagnostic, BridgeEndpointOptions, CancellationToken, DateTimeOffset (+16 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.15
Nodes (12): Message, ChoiceOption, ChoiceRequest, ConfirmRequest, OpenFileRequest, SaveFileRequest, UnsavedChangesChoice, UnsavedDocument (+4 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.05
Nodes (36): SaveResult, ReadOnlySpan, WordCounter, FrozenDictionary, IReadOnlyList, FormatInfo, DocumentTabViewModel, bool (+28 more)

### Community 109 - "exporter.test.ts"
Cohesion: 0.05
Nodes (61): ExportImage, decodeFragment(), DROPPED_ELEMENTS, IMAGE_TOKEN, isInertReference(), isPageAttribute(), isSvg(), newNonce() (+53 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.17
Nodes (9): CancellationToken, Task, DocumentFile, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform, Task (+1 more)

### Community 112 - "AppViewModelTests"
Cohesion: 0.11
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - ".Advance"
Cohesion: 0.23
Nodes (11): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+3 more)

### Community 114 - "main.ts"
Cohesion: 0.03
Nodes (49): ADR-0356, PAGE_BUILD_ID, ADR-0133, EXPORT_STYLES, ADR-0602, asyncBlocks, boot(), changes (+41 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.04
Nodes (52): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+44 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.09
Nodes (16): RelayCommand, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand, IDisposable (+8 more)

### Community 117 - ".Run"
Cohesion: 0.07
Nodes (25): AutomationHost, DispatcherUnhandledExceptionEventArgs, ILogger, string, App, bool, CancellationToken, DispatcherTimer (+17 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.09
Nodes (12): Folio.Core.Tests.Changes, Folio.Core.Tests.IO, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Tests.Documents, Folio.Core.Changes, Folio.Core.Tests.Watching, Folio.Core.IO (+4 more)

### Community 120 - "docId"
Cohesion: 0.06
Nodes (39): docId, headingIndex, line, state, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewReadyPayload (+31 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.13
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "richCopy.test.ts"
Cohesion: 0.03
Nodes (57): BridgeRequestError, ClipboardRichSelectionResult, RichClipboardImage, CleanedSelection, cleanSelection(), CODE_FONT_CLASSES, codeTokenStyle(), finish() (+49 more)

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
Cohesion: 0.10
Nodes (22): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+14 more)

### Community 127 - "PlacementRect"
Cohesion: 0.13
Nodes (15): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+7 more)

### Community 128 - "CommandTests"
Cohesion: 0.15
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.17
Nodes (15): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, CancellationToken, Dictionary, Func (+7 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (33): dompurify, github-slugger, hast-util-to-html, mdast-util-to-hast, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-chunked (+25 more)

### Community 131 - "CancellationToken"
Cohesion: 0.14
Nodes (13): AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationViewMode, AutomationWindowOpened, CancellationToken, Exception (+5 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.19
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "HtmlPreviewSession"
Cohesion: 0.07
Nodes (24): PreviewHeadingRevealEventArgs, Lock, long, TimeProvider, TimeSpan, ExternalLinkGate, ExternalLinkVerdict, bool (+16 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.04
Nodes (40): IDisposable, PngServer, CoreWebView2Settings, Fact, string, Task, CustomCssTests, Fact (+32 more)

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
Cohesion: 0.12
Nodes (21): Live, DiskContent, bool, DateTimeOffset, int, IReadOnlyList, List, string (+13 more)

### Community 140 - "PrintJobChoicesTests"
Cohesion: 0.09
Nodes (20): CoreWebView2PrintColorMode, CoreWebView2PrintDuplex, Duplexing, OutputColor, PageOrientation, double, Height, PageRange (+12 more)

### Community 141 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (33): AutomationId, CommandId, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint (+25 more)

### Community 142 - "harness.ts"
Cohesion: 0.02
Nodes (111): ADR-0017, ADR-0090, ADR-0510, ADR-0610, ADR-0611, DocChangedPayload, DocOpenPayload, ExportHtmlResult (+103 more)

### Community 143 - "JumpListService"
Cohesion: 0.07
Nodes (23): JumpItemsRemovedEventArgs, JumpTask, Application, int, IReadOnlyList, string, JumpListEntry, JumpListMapper (+15 more)

### Community 144 - "Pipeline"
Cohesion: 0.17
Nodes (9): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, List, TimeSpan, ChangePipelineTests (+1 more)

### Community 145 - "SessionJson"
Cohesion: 0.13
Nodes (11): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+3 more)

### Community 146 - "AutosaveService"
Cohesion: 0.06
Nodes (28): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+20 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (65): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision, 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision, 0240. Markdown emphasis toggle (Ctrl+B / Ctrl+I), Decision (+57 more)

### Community 148 - "SettingsStore"
Cohesion: 0.09
Nodes (23): FileRead, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList, JsonSerializerOptions (+15 more)

### Community 149 - "properties"
Cohesion: 0.05
Nodes (42): baseVersion, changes, edits, highlight, keepScroll, origin, reason, $ref (+34 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (26): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+18 more)

### Community 151 - ".WriteSettings"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "pageHost.test.ts"
Cohesion: 0.09
Nodes (17): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+9 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.13
Nodes (14): CancellationToken, Encoding, HttpClient, HttpResponseMessage, IPAddress, Task, TimeSpan, Uri (+6 more)

### Community 154 - "properties"
Cohesion: 0.07
Nodes (34): type, properties, properties, properties, description, $ref, type, $ref (+26 more)

### Community 155 - ".RenderPdfAsync"
Cohesion: 0.13
Nodes (16): CoreWebView2PrintSettings, CancellationToken, CoreWebView2PrintSettings, Exception, SemaphoreSlim, Task, TimeSpan, WebViewDocumentPrinter (+8 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.14
Nodes (14): Stall, bool, byte, Dictionary, double, Func, int, List (+6 more)

### Community 159 - ".FindChild"
Cohesion: 0.17
Nodes (10): Process, AutomationElement, CancellationToken, Fact, Process, Task, TimeSpan, Window (+2 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.06
Nodes (23): AutoResetEvent, Stats, DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock, bool (+15 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "highlight.ts"
Cohesion: 0.03
Nodes (21): ADR-0265, KATEX_CLASSES, ALIASES, codeElement(), fontClasses(), HIGHLIGHT_MAX_CHARS, HIGHLIGHT_MAX_LINE, LANGUAGES (+13 more)

### Community 163 - "TestWorkspace"
Cohesion: 0.22
Nodes (8): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, SessionRestoreTests

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (20): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+12 more)

### Community 165 - "Monaco"
Cohesion: 0.07
Nodes (27): ADR-0281, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage (+19 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - ".RunMs"
Cohesion: 0.14
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "IAutomationSurface"
Cohesion: 0.11
Nodes (16): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+8 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.17
Nodes (13): ActivationWindow, Fixture, Fact, IInputElement, List, Menu, MenuItem, Task (+5 more)

### Community 170 - "LivePreview"
Cohesion: 0.10
Nodes (8): ContentPolicy, connectHost(), revealLinkFragment(), LivePreview, interpolate(), lineForY(), ScrollMap, yForLine()

### Community 171 - "Folio.App.Wpf.WebHost"
Cohesion: 0.10
Nodes (8): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure, HtmlKeyAction

### Community 172 - ".CaptureFrame"
Cohesion: 0.21
Nodes (9): int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint, NativeRect (+1 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (98): ADR-0301, vegaBlocks, createDataReader(), DATA_EXTENSIONS, dataError(), DataReader, DataRequest, DataUrlDecision (+90 more)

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

### Community 181 - "ExternalChangeService"
Cohesion: 0.12
Nodes (13): TimeSpan, DocumentChangeOptions, ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func (+5 more)

### Community 182 - "mermaidPolicy.ts"
Cohesion: 0.06
Nodes (35): Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID, filterValue(), FONT_PROPERTIES, HTML_CLASSES (+27 more)

### Community 183 - "protocol.ts"
Cohesion: 0.03
Nodes (72): ADR-0024, ADR-0244, ADR-0407, ApplyEditsReason, ClipboardPasteImagePayload, ClipboardPasteImageResult, ClipboardRichSelectionPayload, CommandInvokePayload (+64 more)

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "DiffView"
Cohesion: 0.07
Nodes (27): ADR-0354, DiffCloseReason, DiffKind, DiffOpenResult, DiffStatePayload, hunkAtLine(), hunkCaption(), hunkEdit() (+19 more)

### Community 186 - "CommandRegistry"
Cohesion: 0.07
Nodes (25): EventArgs, ICommand, DelegateCommand, CancellationToken, Dictionary, Exception, Func, IReadOnlyList (+17 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.20
Nodes (8): RecordingTarget, Fact, FakeDialogs, RecordingLauncher, RecordingOpener, Task, TempDir, BridgeSessionContentTests

### Community 188 - "HtmlDocumentExport"
Cohesion: 0.15
Nodes (15): IDocument, IElement, INode, CancellationToken, Func, IHtmlDocument, int, IReadOnlyList (+7 more)

### Community 189 - "EditorHostContext"
Cohesion: 0.13
Nodes (12): EditorSettings, HelloResult, ThemeInfo, bool, double, int, object, string (+4 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.12
Nodes (12): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+4 more)

### Community 192 - "UiaDriver"
Cohesion: 0.19
Nodes (13): SnapElement, AutomationElement, CancellationToken, Func, IEnumerable, int, List, string (+5 more)

### Community 193 - "MainWindow"
Cohesion: 0.09
Nodes (12): CancelEventArgs, GridLength, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, RoutedEventArgs (+4 more)

### Community 194 - ".ComputeEdits"
Cohesion: 0.12
Nodes (14): A, Hunk, B, Dictionary, int, IReadOnlyList, List, Hunk (+6 more)

### Community 195 - "TabDragTracker"
Cohesion: 0.12
Nodes (15): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragDecision (+7 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - "ReplaceRenameCollisionTests"
Cohesion: 0.17
Nodes (14): Blocked, Elapsed, Ops, Renames, Result, Action, CancellationToken, InlineData (+6 more)

### Community 198 - "HtmlDocumentExportTests"
Cohesion: 0.19
Nodes (11): byte, CancellationToken, Fact, Func, IHtmlDocument, InlineData, List, string (+3 more)

### Community 199 - "FileChangeMonitor"
Cohesion: 0.09
Nodes (25): Input, CancellationTokenSource, Channel, ChannelReader, Exception, Func, int, ITimer (+17 more)

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.23
Nodes (7): Color, Int32Rect, NativeRect, BitmapSource, Fact, NativeRect, AutomationCaptureTests

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "asyncBlocks.ts"
Cohesion: 0.05
Nodes (50): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+42 more)

### Community 203 - "TextRange"
Cohesion: 0.25
Nodes (8): endColumn, endLine, startColumn, startLine, TextRange, description, required, type

### Community 204 - ".BuildAsync"
Cohesion: 0.09
Nodes (21): ImageSource, PictureSize, Bytes, CancellationToken, Dictionary, End, GeneratedRegex, int (+13 more)

### Community 205 - "WhatChanged"
Cohesion: 0.11
Nodes (8): HostChangeListener, ReloadInfo, ADR-0352, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup, ADR-0352

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.20
Nodes (7): CommandPaletteWindowPresenter, Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, List, FakePalettePresenter

### Community 207 - "NativeStack"
Cohesion: 0.21
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 208 - "FindInFilesViewModel"
Cohesion: 0.06
Nodes (31): ObservableObject, IReadOnlyList, FindInFilesStatus, FindInFilesSummary, bool, int, IReadOnlyList, string (+23 more)

### Community 209 - "EditorHelpersTests"
Cohesion: 0.16
Nodes (9): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Fact, InlineData, Theory (+1 more)

### Community 210 - "AppPaths"
Cohesion: 0.09
Nodes (15): CancellationToken, ILogger, Program, Func, string, AutomationLaunchPolicy, IReadOnlyList, LaunchOptions (+7 more)

### Community 211 - "ScrollSync"
Cohesion: 0.08
Nodes (13): EditorScrollSurface, Anchor, buildScrollMap(), MapPoint, ADR-0212, ADR-0217, Expectation, ScrollSurface (+5 more)

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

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

### Community 217 - "IClipboard"
Cohesion: 0.16
Nodes (10): byte, string, Task, WpfClipboard, Task, ClipboardImage, ClipboardRichText, IClipboard (+2 more)

### Community 218 - "FolioApp"
Cohesion: 0.08
Nodes (20): CheckBox, ControlType, AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan (+12 more)

### Community 219 - "session.test.ts"
Cohesion: 0.11
Nodes (19): fromMonacoChanges(), MonacoRange, ADR-0049, isHigh(), isLow(), LfHash, lfSha256(), normalizeToLf() (+11 more)

### Community 220 - "RemoteAddressGuard"
Cohesion: 0.18
Nodes (11): HttpRequestException, SocketsHttpHandler, Func, IPAddress, IReadOnlyCollection, Lock, long, TimeSpan (+3 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "FakeFolderChangeSource"
Cohesion: 0.08
Nodes (17): Exclude, Handle, Root, ChangeEvent, ChannelReader, Func, IDisposable, IFileChangeSource (+9 more)

### Community 224 - "BridgeSessionHostEditRaceTests"
Cohesion: 0.25
Nodes (10): FakeChangeSource, DocumentTabViewModel, Fact, FakeDialogs, FakeTimeProvider, Func, string, Task (+2 more)

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - "TextDocument"
Cohesion: 0.06
Nodes (28): Encoder, IncrementalHash, DiskComparison, DiskComparisonResult, DiskState, DocumentEncodingException, ReadOnlyReason, UnrepresentableCharacter (+20 more)

### Community 227 - "Folio.UiTests"
Cohesion: 0.05
Nodes (25): Folio.UiTests, TimeSpan, CopyRichTextTests, EditorTests, CancellationToken, Window, EncodingStatusTests, Fact (+17 more)

### Community 228 - "diff.spec.ts"
Cohesion: 0.10
Nodes (17): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+9 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (18): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, FileChangeKind, Channel, DependencyObject (+10 more)

### Community 230 - "BannerPeer"
Cohesion: 0.12
Nodes (8): Border, FrameworkElementAutomationPeer, AutomationControlType, BannerPeer, AutomationControlType, AutomationPeer, Region, RegionAutomationPeer

### Community 231 - "Folio.Core.Workspace"
Cohesion: 0.12
Nodes (6): Folio.ViewModels.Search, Folio.Core.Search, Folio.Core.Workspace, Folio.Core.Tests.Search, Folio.Core.Tests.Workspace, ViewMode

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
Nodes (23): AbbrDefinition, markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast() (+15 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.10
Nodes (32): channels(), COLOR_KEYS, ColorKey, deepMerge(), DEFAULT_PALETTES, DOCUMENT_LAYOUTS, DOCUMENT_SECTIONS, filterDocumentConfig() (+24 more)

### Community 239 - ".Args"
Cohesion: 0.12
Nodes (26): Fact, Fact, Fact, Task, Fact, InlineData, Theory, Fact (+18 more)

### Community 240 - "properties"
Cohesion: 0.06
Nodes (33): column, $ref, Position, ViewRevealPayload, ViewRevealPreviewPayload, description, $ref, description (+25 more)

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
Cohesion: 0.25
Nodes (7): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - "HtmlExportImagesTests"
Cohesion: 0.25
Nodes (9): byte, CancellationToken, Fact, Func, InlineData, string, Task, Theory (+1 more)

### Community 247 - "GlobPattern"
Cohesion: 0.10
Nodes (14): Regex, string, StringBuilder, TimeSpan, GlobPattern, IEnumerable, int, IReadOnlyList (+6 more)

### Community 248 - "HostEditRebaseTests"
Cohesion: 0.13
Nodes (12): Random, Column, IReadOnlyList, Line, HostEditRebase, Column, End, Fact (+4 more)

### Community 249 - ".ReadAllBytes"
Cohesion: 0.16
Nodes (10): Buffer, CancellationToken, Count, FileShare, SafeFileHandle, Task, SharedFile, Fact (+2 more)

### Community 250 - "0130. Tab editors: one panel per window, created on first show, capped at 8 live"
Cohesion: 0.22
Nodes (8): 0130. Tab editors: one panel per window, created on first show, capped at 8 live, Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread, Amendment 2026-12-10 (folio-72m.10, folio-72m.28), Amendment 2026-12-10 (folio-72m.27): the spare is built, Consequences and unverified points, Context, Decision, Measurements

### Community 251 - "0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client"
Cohesion: 0.22
Nodes (8): 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client, Alternatives considered, Amendment (2026-12-10, folio-72m.33): the started primary's token, Consequences, Context, Decision, Not verified, References

### Community 252 - "WorkspaceTreeView"
Cohesion: 0.08
Nodes (18): IInvokeProvider, ItemAutomationPeer, PatternInterface, AutomationPeer, DependencyObject, DependencyProperty, ICommand, KeyEventArgs (+10 more)

### Community 253 - "vegaPolicy.ts"
Cohesion: 0.09
Nodes (23): BY_TAG, Check, colour(), LENGTH, LENGTHS(), LETTER_SPACING, matches(), MAX_PATH_DATA (+15 more)

### Community 254 - "WorkspaceViewModelTests"
Cohesion: 0.22
Nodes (10): CancellationToken, CancellationToken, Fact, IEnumerable, List, string, Task, WindowViewModel (+2 more)

### Community 255 - "ResourceDictionary"
Cohesion: 0.21
Nodes (9): Chrome, Glyph, Label, ResourceDictionary, SelectedBar, TextBlock, Fact, TabStyleTests (+1 more)

### Community 256 - "TabDragTests"
Cohesion: 0.25
Nodes (3): Fact, Vector, TabDragTests

### Community 257 - ".Normalize"
Cohesion: 0.31
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - "OutlinePanel"
Cohesion: 0.07
Nodes (30): DocumentObserver, ObservedDocument, collect(), extractOutline(), gather(), headingTags, headingText(), htmlHeadings() (+22 more)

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
Cohesion: 0.21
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
Cohesion: 0.15
Nodes (17): Monitor, FileChange, FileContentSnapshot, FolderEntryChangeKind, Temp, TimeSpan, AgentWrites, CancellationToken (+9 more)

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

### Community 313 - "renderer.ts"
Cohesion: 0.03
Nodes (73): ADR-0216, attributeOf(), Block, blockKey(), convert(), cyrb53(), LightElement, LightNode (+65 more)

### Community 314 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 315 - "WorkspaceFileOperationsTests"
Cohesion: 0.17
Nodes (6): HashSet, WorkspaceFileOperations, Fact, InlineData, Theory, WorkspaceFileOperationsTests

### Community 316 - ".Resolve"
Cohesion: 0.17
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 317 - "rtf.ts"
Cohesion: 0.15
Nodes (11): BLOCK_TAGS, BlockContext, escapeRtf(), HEADING_HALF_POINTS, InlineState, isBlock(), ListDefinition, ListLevel (+3 more)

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
Cohesion: 0.40
Nodes (5): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References

### Community 323 - "LinkOpenOutcome"
Cohesion: 0.18
Nodes (10): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, DocumentTabViewModel, IDocumentLinkOpener, DocumentTabViewModel, From, List (+2 more)

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - "AutosaveStatusViewModel"
Cohesion: 0.16
Nodes (10): Detail, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string, WindowViewModel (+2 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - "QuickOpenViewModelTests"
Cohesion: 0.22
Nodes (9): Model, Opened, Task, Fact, Func, List, string, Task (+1 more)

### Community 328 - "InstanceClient"
Cohesion: 0.09
Nodes (31): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+23 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.22
Nodes (8): Blank-chrome check (ADR 0379, folio-b21), Capturing a window other than the main window (`captureWindow`, ADR 0378), Folio.Snap, Manifest (version 1), Run, Safety, Settings and afterLoad steps (external-change shots, ADR 0376), What "rendered" means today

### Community 330 - "IAsyncDisposable"
Cohesion: 0.16
Nodes (15): Cause, IAsyncDisposable, DocumentTabViewModel, Fact, FakeDialogs, Func, InlineData, string (+7 more)

### Community 331 - "GitIgnoreFile"
Cohesion: 0.12
Nodes (11): IgnoreRule, IReadOnlyList, GitIgnoreFile, IgnoreRule, IReadOnlyList, IgnoreRules, Fact, MemberData (+3 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.11
Nodes (11): Fact, InlineData, string, Task, Theory, SnapManifestTests, IReadOnlyList, string (+3 more)

### Community 334 - ".FetchAsync"
Cohesion: 0.27
Nodes (8): CancellationToken, Stream, Task, RemoteFetchRequest, Fact, IReadOnlyList, Task, RemoteResourceProxyTests

### Community 335 - "HtmlExportTests"
Cohesion: 0.13
Nodes (18): byte, DocumentTabViewModel, Fact, List, SaveFileRequest, string, Task, TestApp (+10 more)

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

### Community 341 - "Task"
Cohesion: 0.14
Nodes (11): FakeAutomation, IAsyncLifetime, ConcurrentQueue, Fact, InlineData, string, Task, Theory (+3 more)

### Community 342 - "WorkspaceTreeLister"
Cohesion: 0.13
Nodes (13): FolderRules, CancellationToken, Dictionary, Func, HashSet, IReadOnlyList, Lock, Prefix (+5 more)

### Community 343 - ".With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content"
Cohesion: 0.17
Nodes (15): Fact, string, Task, TimeSpan, Window, AgentSimulatorTests, AutomationElement, CancellationToken (+7 more)

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - "ExportResources"
Cohesion: 0.16
Nodes (16): Charset, CancellationToken, Css, Dictionary, HashSet, IReadOnlyList, List, long (+8 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - ".EnumerateCore"
Cohesion: 0.13
Nodes (13): CancellationToken, IEnumerable, int, IReadOnlyList, long, Prefix, Rules, WorkspaceDefaults (+5 more)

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
Cohesion: 0.16
Nodes (13): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, IReadOnlyList (+5 more)

### Community 352 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.10
Nodes (15): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Settings, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long (+7 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "asyncBlocksPage.test.ts"
Cohesion: 0.04
Nodes (43): ADR-0266, AsyncBlockHost, AsyncBlockHostOptions, BLOCK_STATE_ATTRIBUTE, BlockRun, BlockRunResult, DEFAULT_BLOCK_TIMEOUT_MS, message() (+35 more)

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - ".ResolveAllowedAsync"
Cohesion: 0.26
Nodes (7): Task, CancellationToken, Fact, Func, IPAddress, Task, RemoteAddressPolicyTests

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.29
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, List, Task, TempDir, BridgeSessionDiffTests

### Community 360 - ".SeedAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

### Community 361 - "BridgeRecords.g.cs"
Cohesion: 0.05
Nodes (38): IReadOnlyDictionary, IReadOnlyList, ClipboardRichSelectionPayload, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload, ContentReadDataResult (+30 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "AgentSim"
Cohesion: 0.18
Nodes (8): IReadOnlyList, JsonElement, List, Lock, Process, string, TimeSpan, AgentSim

### Community 364 - "WorkspaceFileEnumeratorTests"
Cohesion: 0.20
Nodes (9): Fact, int, Task, TimeSpan, FindInFilesBenchmarkTests, Fact, List, WorkspaceFileEnumeratorTests (+1 more)

### Community 365 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 366 - "version"
Cohesion: 0.06
Nodes (39): altVersionId, content, displayName, languageId, newLineEol, readOnly, version, description (+31 more)

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.12
Nodes (14): KeyBinding, KeyGesture, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key, KeyGestures (+6 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "TabHost"
Cohesion: 0.20
Nodes (11): CloseTab, Window.ActiveTab, Window.ShowsLeftPane, Window.Tabs, Window.Tabs.Count, SidebarSplitter, TabHost, ViewToolbar (+3 more)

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
Cohesion: 0.09
Nodes (19): DirectoryInfo, FileSystemInfo, Dictionary, HashSet, IReadOnlyDictionary, long, DocumentFileProblem, DocumentFileResult (+11 more)

### Community 377 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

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
Cohesion: 0.18
Nodes (10): CountingDispatcher, FakeHost, Seed, CancellationToken, Fact, Func, Task, TimeProvider (+2 more)

### Community 384 - "EditorKeyRouterTests"
Cohesion: 0.28
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 385 - "UserContentTests"
Cohesion: 0.10
Nodes (14): string, Uri, UserContentHost, string, Uri, UserContentPolicy, UserNavigationAction, UserRequestAction (+6 more)

### Community 386 - "QuickOpenViewModel"
Cohesion: 0.11
Nodes (19): Items, MatchRange, IndexedFile, bool, CancellationToken, CancellationTokenSource, EventArgs, Func (+11 more)

### Community 387 - ".#render"
Cohesion: 0.22
Nodes (5): MermaidBlocks, messageOf(), widthOf(), MermaidPalette, paletteKey()

### Community 388 - "preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 389 - "TestUiThread"
Cohesion: 0.16
Nodes (11): BlockingCollection, SendOrPostCallback, SynchronizationContext, Fact, FakeDialogs, Task, BridgeSessionCustomCssTests, Action (+3 more)

### Community 390 - "FuzzyMatcherTests"
Cohesion: 0.12
Nodes (12): CancellationToken, Func, int, IReadOnlyList, List, FuzzyHit, FuzzyMatch, FuzzyMatcher (+4 more)

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.18
Nodes (11): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, List, Task, TimeSpan (+3 more)

### Community 392 - "ChromeCheckTests"
Cohesion: 0.17
Nodes (9): double, Fact, int, ChromeCheckTests, double, int, ReadOnlySpan, ChromeCheck (+1 more)

### Community 393 - "IEditorPageLink"
Cohesion: 0.16
Nodes (11): ReloadOutcome, CancellationToken, Task, RichCopyAttempt, CancellationToken, Task, HtmlExportAttempt, CancellationToken (+3 more)

### Community 394 - ".From"
Cohesion: 0.18
Nodes (10): double, HashSet, Height, Width, PdfPageLayout, PrintPageSize, Fact, InlineData (+2 more)

### Community 395 - "mermaid.ts"
Cohesion: 0.14
Nodes (17): Cached, MermaidBlocksOptions, paletteAt(), ADR-0290, ADR-0293, ADR-0614, expandHex(), normalizePalette() (+9 more)

### Community 396 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.25
Nodes (7): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 397 - "FakeFileSystem"
Cohesion: 0.05
Nodes (25): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, FileStat, IFileSystemAccess (+17 more)

### Community 398 - "snapshots.spec.ts"
Cohesion: 0.10
Nodes (19): ADR-0321, ADR-0323, ServedResource, CONTENT_TYPES, CSV_FIXTURES, DATA_FILES, fitViewportToPreview(), FIXTURES (+11 more)

### Community 399 - ".Dispose"
Cohesion: 0.15
Nodes (10): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask (+2 more)

### Community 400 - "Folio.Core.Preview"
Cohesion: 0.08
Nodes (7): Folio.Core.Tests.Net, Folio.Core.Tests.Preview, Folio.Core.Tests.Export, Folio.Core.Preview, Folio.Core.Net, Folio.Core.Export, HtmlViewActivityKind

### Community 401 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 402 - "DialogService"
Cohesion: 0.17
Nodes (10): IReadOnlyList, object, DialogButton, DialogTextInput, ShellDialog, IReadOnlyList, Task, DialogService (+2 more)

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.05
Nodes (47): JsonConverter, JsonSerializerOptions, Type, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, ChangeOrigin, ChangeOriginJsonConverter (+39 more)

### Community 404 - "scripts"
Cohesion: 0.22
Nodes (9): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+1 more)

### Community 405 - "IWorkspaceShell"
Cohesion: 0.15
Nodes (9): IntPtr, LibraryImport, Task, WorkspaceShellService, Task, IWorkspaceShell, TextPromptRequest, Queue (+1 more)

### Community 406 - "Settings/SettingsTestSupport.cs"
Cohesion: 0.22
Nodes (4): Folio.Core.Tests.Settings, JsonNode, JsonObject, SettingsSchemaTestAccess

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - ".SaveNew"
Cohesion: 0.11
Nodes (15): DateTimeOffset, HashSet, int, long, ReadOnlySpan, string, ImageAssets, SavedAsset (+7 more)

### Community 409 - "HtmlPreviewView"
Cohesion: 0.04
Nodes (42): CoreWebView2BasicAuthenticationRequestedEventArgs, CoreWebView2ClientCertificateRequestedEventArgs, CoreWebView2SaveAsUIShowingEventArgs, CoreWebView2ScreenCaptureStartingEventArgs, CoreWebView2ScriptDialogOpeningEventArgs, CoreWebView2ServerCertificateErrorDetectedEventArgs, Action, bool (+34 more)

### Community 410 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 411 - "csv/table.ts"
Cohesion: 0.05
Nodes (49): RFC-4180, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited(), ParsedTable, ParseOptions, parseWith() (+41 more)

### Community 412 - "nodes.ts"
Cohesion: 0.12
Nodes (17): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+9 more)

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
Nodes (20): ADR-0231, clamp(), component(), functional(), hex(), linear(), luminance(), NAMED (+12 more)

### Community 421 - "PrintDocumentView"
Cohesion: 0.06
Nodes (25): CoreWebView2ContextMenuItem, CoreWebView2ContextMenuRequestedEventArgs, IList, bool, byte, CancellationToken, CoreWebView2, CoreWebView2Controller (+17 more)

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

### Community 427 - "CopyRichTextTests"
Cohesion: 0.22
Nodes (12): CancellationToken, Task, byte, DocumentTabViewModel, Fact, FakeClipboard, FakeDialogs, Func (+4 more)

### Community 428 - "0252. Table view: parse in a worker, cap rows, reuse the preview's render state"
Cohesion: 0.40
Nodes (4): 0252. Table view: parse in a worker, cap rows, reuse the preview's render state, Alternatives considered, Consequences, Decision

### Community 429 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 430 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, CommandList, QueryBox, Window (+7 more)

### Community 431 - "Folio.Core.Logging"
Cohesion: 0.12
Nodes (8): Folio.Core.Tests.Logging, Folio.Core.Logging, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, LogPrivacy

### Community 432 - "0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore"
Cohesion: 0.40
Nodes (4): 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore, Consequences, Context, Decision

### Community 433 - "definitions"
Cohesion: 0.05
Nodes (38): crlf, dark, editor, highContrast, host, lf, light, preview (+30 more)

### Community 434 - "HtmlPreviewTests"
Cohesion: 0.18
Nodes (15): Editor, Fact, Func, Html, ITestOutputHelper, JsonElement, RecordingLauncher, RecordingOpener (+7 more)

### Community 435 - "BridgeTestPage"
Cohesion: 0.15
Nodes (14): TextEdit, TextRange, ConcurrentDictionary, ConcurrentQueue, Dictionary, int, IReadOnlyList, JsonTypeInfo (+6 more)

### Community 436 - ".EmbedAsync"
Cohesion: 0.18
Nodes (12): DataUrl, Bytes, CancellationToken, GeneratedRegex, IReadOnlyList, long, Problem, Regex (+4 more)

### Community 437 - "GatedFileSystem"
Cohesion: 0.07
Nodes (15): EnumerationOptions, IEnumerable, PhysicalWorkspaceFileSystem, WorkspaceEntry, Action, ConcurrentQueue, IEnumerable, IReadOnlyCollection (+7 more)

### Community 438 - ".Choose"
Cohesion: 0.18
Nodes (9): Left, IReadOnlyList, string, TestMonitor, Fact, InlineData, Theory, TestMonitorTests (+1 more)

### Community 439 - "HtmlPreviewSessionTests"
Cohesion: 0.16
Nodes (14): DocumentTabViewModel, Fact, FakeDialogs, FakeDispatcher, FakeTimeProvider, From, List, Path (+6 more)

### Community 440 - ".Parse"
Cohesion: 0.17
Nodes (8): InlineValue, Name, char, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 441 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 442 - ".Create"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, PrintSettingsViewModelTests

### Community 444 - "0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`"
Cohesion: 0.40
Nodes (4): 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`, Consequences, Context, Decision

### Community 445 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 446 - ".CheckUrl"
Cohesion: 0.22
Nodes (5): ReadOnlySpan, Uri, RemoteAddressPolicy, InlineData, Theory

### Community 447 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 448 - ".StartAsync"
Cohesion: 0.05
Nodes (53): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, ContentPolicyTests, DllImport (+45 more)

### Community 449 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 450 - "BackgroundPrimaryProcess"
Cohesion: 0.07
Nodes (25): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+17 more)

### Community 451 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 452 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 453 - "PdfExportFileTests"
Cohesion: 0.16
Nodes (10): byte, PdfExportFile, byte, DllImport, Fact, InlineData, IntPtr, string (+2 more)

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

### Community 458 - "RichClipboardTests"
Cohesion: 0.20
Nodes (8): FormattableString, byte, Fact, InlineData, string, Task, Theory, RichClipboardTests

### Community 459 - "IFileOperation"
Cohesion: 0.14
Nodes (3): IFileOperationProgressSink, IntPtr, IFileOperation

### Community 460 - "ThemeService"
Cohesion: 0.17
Nodes (9): bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme, FakeTheme (+1 more)

### Community 461 - "HtmlExportFileTests"
Cohesion: 0.09
Nodes (19): ByHandleFileInformation, Index, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation (+11 more)

### Community 462 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 463 - "IShellItem"
Cohesion: 0.15
Nodes (4): IShellItem, bool, string, DeleteSink

### Community 465 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.13
Nodes (9): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, List, string, TimeSpan, DocumentChangeStateMachineTests (+1 more)

### Community 467 - ".RewriteAsync"
Cohesion: 0.21
Nodes (11): Import, Seen, Css, Fact, Func, InlineData, List, Task (+3 more)

### Community 469 - "NavigationGuard"
Cohesion: 0.10
Nodes (13): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard, string, AppPagePolicy (+5 more)

### Community 470 - "changedRegions.ts"
Cohesion: 0.18
Nodes (13): changedRowIndexes(), headerChanged(), ADR-0370, CHANGE_HIGHLIGHT_MS, changedLineRanges(), intersectsLines(), lineBreaks(), LineMapping (+5 more)

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 472 - "SnapManifest.cs"
Cohesion: 0.06
Nodes (33): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList (+25 more)

### Community 474 - "InstanceIdentityTests"
Cohesion: 0.31
Nodes (3): Fact, string, InstanceIdentityTests

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 477 - "navigate.ts"
Cohesion: 0.17
Nodes (11): outline, navigateToEntry(), OutlineEditorTarget, OutlineNavigation, OutlinePreviewTarget, ADR-0400, ADR-0406, ADR-0531 (+3 more)

### Community 478 - "ExportCss"
Cohesion: 0.25
Nodes (6): End, Func, string, StringBuilder, Task, ExportCss

### Community 481 - "Task"
Cohesion: 0.17
Nodes (6): Action, IReadOnlyList, Task, InlineDispatcher, NoDialogs, NullClipboard

### Community 483 - "UserContentScriptsTests"
Cohesion: 0.20
Nodes (8): int, string, UserContentScripts, Fact, InlineData, string, Theory, UserContentScriptsTests

### Community 484 - ".ListIn"
Cohesion: 0.39
Nodes (4): Fact, IReadOnlyList, List, WorkspaceTreeListerTests

### Community 488 - "ForeignPipeTests"
Cohesion: 0.23
Nodes (8): CancellationToken, Fact, NamedPipeServerStream, SecurityIdentifier, Task, TimeSpan, ForeignPipeTests, NeverReadyPrimary

### Community 493 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 494 - "syntaxMark.ts"
Cohesion: 0.19
Nodes (11): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+3 more)

### Community 495 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 496 - "LoopbackHttpServer"
Cohesion: 0.14
Nodes (11): Body, Head, TcpClient, CancellationTokenSource, Func, List, Task, TcpListener (+3 more)

### Community 497 - ".QueryScheduling"
Cohesion: 0.27
Nodes (3): Competitors, ReadyThreads, ReadOnlySpan

### Community 498 - "Parsers"
Cohesion: 0.36
Nodes (3): JsonElement, Parsers, TryParse

### Community 501 - "0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits"
Cohesion: 0.40
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 502 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 503 - "ShellTests"
Cohesion: 0.20
Nodes (7): IReadOnlyList, TimeSpan, ProcessResult, Bitmap, Fact, Window, ShellTests

### Community 504 - "FindInFilesPanel"
Cohesion: 0.14
Nodes (8): AutomationControlType, AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, KeyEventArgs, FindInFilesPanel, PanePeer, UserControlAutomationPeer

### Community 505 - ".ReadTextAsync"
Cohesion: 0.20
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 506 - ".A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture"
Cohesion: 0.17
Nodes (9): ClipboardRichSelectionResult, RichClipboardImage, DependencyObject, Fact, IEnumerable, string, Task, RichClipboardPasteTests (+1 more)

### Community 507 - "UiThreadMailbox"
Cohesion: 0.09
Nodes (13): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, ConcurrentQueue (+5 more)

### Community 508 - "DllImport"
Cohesion: 0.36
Nodes (3): DllImport, IntPtr, MarshalAs

### Community 509 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

### Community 510 - "ShellRecycleBin"
Cohesion: 0.15
Nodes (11): IOException, CancellationToken, DllImport, int, Task, uint, FileOperationClass, IRecycleBin (+3 more)

### Community 512 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 513 - "IAutomationHandler"
Cohesion: 0.36
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

### Community 515 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 516 - "themes.spec.ts"
Cohesion: 0.15
Nodes (6): FIXTURES, open(), payload(), ADR-0234, ADR-0270, ADR-0272

### Community 517 - "FakeTimeProvider"
Cohesion: 0.12
Nodes (7): DateTimeOffset, ITimer, TimerCallback, TimeSpan, ValueTask, FakeTimeProvider, FakeTimer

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

### Community 522 - "NativeClipboard"
Cohesion: 0.30
Nodes (6): DllImport, IntPtr, MarshalAs, uint, NativeClipboard, UIntPtr

### Community 523 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 525 - "RecentStoreOptions"
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

### Community 526 - ".MakeNonActivating"
Cohesion: 0.10
Nodes (17): MouseButton, Fact, UIElement, DocumentTabControlTests, DependencyObject, double, Fact, FrameworkElement (+9 more)

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 528 - ".ShellRenderedAsync"
Cohesion: 0.46
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 529 - "record-mermaid.ts"
Cohesion: 0.17
Nodes (9): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+1 more)

### Community 530 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.50
Nodes (4): 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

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

### Community 537 - ".Quick_Open_lists_the_workspace_files_narrows_with_a_fuzzy_query_and_opens_the_chosen_file"
Cohesion: 0.31
Nodes (7): AutomationElement, CancellationToken, Fact, Task, TimeSpan, Window, QuickOpenTests

### Community 538 - "HighlightedText"
Cohesion: 0.36
Nodes (5): DependencyObject, DependencyProperty, DependencyPropertyChangedEventArgs, IReadOnlyList, HighlightedText

### Community 539 - "RecordingLauncher"
Cohesion: 0.38
Nodes (5): IReadOnlyList, List, Uri, RecordingLauncher, RecordingOpener

### Community 540 - "0511. A confirmed Revert, Reopen or Reload discards only what the user saw"
Cohesion: 0.33
Nodes (5): 0511. A confirmed Revert, Reopen or Reload discards only what the user saw, Alternatives, Consequences, Context, Decision

### Community 541 - "TinyHttpServer"
Cohesion: 0.29
Nodes (5): CancellationTokenSource, Func, int, TcpListener, TinyHttpServer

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

### Community 546 - "ChromeGuardTests"
Cohesion: 0.25
Nodes (8): Fact, int, List, Task, ChromeGuardTests, Action, Func, Task

### Community 547 - "Sidebar"
Cohesion: 0.33
Nodes (6): DataContext.Window.ShowsWorkspaceTree, Window.Workspace, Window.Workspace.Name, Sidebar, StatusBarHost, Region

### Community 548 - "0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows"
Cohesion: 0.40
Nodes (4): 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows, Consequences, Context, Decision

### Community 549 - "0510. Host edits converge on the page and rebase past a racing keystroke"
Cohesion: 0.40
Nodes (4): 0510. Host edits converge on the page and rebase past a racing keystroke, Consequences, Context, Decision

### Community 550 - "RequestBlocker"
Cohesion: 0.13
Nodes (12): CoreWebView2WebMessageReceivedEventArgs, Action, bool, CancellationTokenSource, CoreWebView2, CoreWebView2Environment, CoreWebView2WebResourceRequestedEventArgs, Func (+4 more)

### Community 551 - "SnapCommandStepTests"
Cohesion: 0.27
Nodes (5): Fact, InlineData, string, Theory, SnapCommandStepTests

### Community 552 - ".A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones"
Cohesion: 0.23
Nodes (7): AutomationElement, CancellationToken, Fact, Func, Task, TimeSpan, WorkspaceTreeTests

### Community 553 - "HtmlViewKeys"
Cohesion: 0.25
Nodes (7): FrozenDictionary, HashSet, int, Key, ModifierKeys, HtmlKeyDecision, HtmlViewKeys

### Community 555 - "Export an HTML document (folio-u6y.5)"
Cohesion: 0.33
Nodes (6): Built, Decisions, Deferred, Export an HTML document (folio-u6y.5), Known issues, Results (2026-12-11, run by the agent; the orchestrator has not re-run them)

### Community 556 - "FakeDispatcher"
Cohesion: 0.26
Nodes (5): Action, CountingDispatcher, Action, Queue, FakeDispatcher

### Community 557 - ".CaptureComposed"
Cohesion: 0.33
Nodes (5): Image, BitmapSource, List, Surface, Window

### Community 558 - "IDialogService"
Cohesion: 0.29
Nodes (4): Task, IReadOnlyList, Task, IDialogService

### Community 559 - ".File_Export_PDF_writes_a_pdf_of_an_html_document_and_reports_that_its_scripts_did_not_run"
Cohesion: 0.18
Nodes (8): B, Fact, G, List, R, string, TimeSpan, ExportPdfTests

### Community 560 - "PrintExportTests"
Cohesion: 0.07
Nodes (28): FakePage, FakePrinter, string, ExportedTheme, HtmlDocumentExportResult, IReadOnlyList, List, CancellationToken (+20 more)

### Community 561 - "mermaid.test.ts"
Cohesion: 0.28
Nodes (5): MermaidApi, block(), Fake, page(), ADR-0290

### Community 562 - ".ConnectAsync"
Cohesion: 0.40
Nodes (4): SocketsHttpConnectionContext, CancellationToken, Stream, ValueTask

### Community 563 - "ShellRecycleBinTests"
Cohesion: 0.46
Nodes (4): CancellationToken, Fact, Task, ShellRecycleBinTests

### Community 564 - "NullToCollapsed"
Cohesion: 0.60
Nodes (3): CultureInfo, Type, NullToCollapsed

### Community 565 - ".IsInMenu"
Cohesion: 0.32
Nodes (3): DependencyObject, IInputElement, KeyboardFocusChangedEventArgs

### Community 566 - "PathPolicy"
Cohesion: 0.28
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

### Community 572 - "TestApp"
Cohesion: 0.22
Nodes (9): AppViewModel, DocumentTabViewModel, From, List, Tab, WindowViewModel, FakeWindowManager, TestApp (+1 more)

### Community 573 - "IBridgeTransport"
Cohesion: 0.22
Nodes (7): CancellationToken, ValueTask, IBridgeTransport, CancellationToken, int, ValueTask, CountingTransport

### Community 574 - "0405. "Disable scripts" is per document and per session; only a difference from the global default is stored"
Cohesion: 0.33
Nodes (5): 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored, Consequences, Context, Decision, References

### Community 575 - "0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view"
Cohesion: 0.33
Nodes (5): 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view, Consequences, Context, Decision, References

### Community 576 - ".ReopenFromCoreAsync"
Cohesion: 0.11
Nodes (14): CorePush, Page, PageEdit, DocChangedPayload, Action, CancellationToken, Task, PageEdit (+6 more)

### Community 577 - "AnyType"
Cohesion: 0.25
Nodes (5): IEnumerator, IReadOnlyDictionary, IEnumerable, KeyValuePair, AnyType

### Community 578 - "0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does"
Cohesion: 0.29
Nodes (7): 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does, Alternatives considered, Consequences, Context, Decision, How the time-of-check/time-of-use gap is closed, References

### Community 580 - "0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle"
Cohesion: 0.29
Nodes (6): 0530. Outline panel: Markdown and HTML headings, parsed on the page, closed by default, floating toggle, Alternatives considered, Consequences, Context, Decision, References

### Community 581 - "0532. view.reveal selects a range: optional endLine and endColumn"
Cohesion: 0.29
Nodes (6): 0532. view.reveal selects a range: optional endLine and endColumn, Alternatives considered, Consequences, Context, Decision, References

### Community 582 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 583 - "0332. The map scope allowlist"
Cohesion: 0.40
Nodes (4): 0332. The map scope allowlist, Consequences, Context, Decision

### Community 584 - ".Log"
Cohesion: 0.24
Nodes (6): EventId, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 585 - "0531. Outline navigation: what a click moves, and why the HTML preview does not move yet"
Cohesion: 0.29
Nodes (6): 0531. Outline navigation: what a click moves, and why the HTML preview does not move yet, Alternatives considered, Consequences, Context, Decision, References

### Community 586 - "UserContentWebEnvironment"
Cohesion: 0.43
Nodes (5): CoreWebView2Environment, Lock, string, Task, UserContentWebEnvironment

### Community 587 - "WaitCompletion"
Cohesion: 0.50
Nodes (3): Task, TaskCompletionSource, WaitCompletion

### Community 589 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 590 - "0513. Reopening the page from Core reads and folds the page's text first"
Cohesion: 0.33
Nodes (5): 0513. Reopening the page from Core reads and folds the page's text first, Alternatives, Consequences, Context, Decision

### Community 591 - "enum"
Cohesion: 0.29
Nodes (7): acceptHunk, eolChange, reload, revert, enum, type, ApplyEditsReason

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

### Community 597 - "fragment.ts"
Cohesion: 0.36
Nodes (7): findFragmentHeading(), FragmentRevealDeps, FragmentTarget, matchFragment(), revealFragment(), ADR-0284, doc

### Community 598 - "0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script"
Cohesion: 0.29
Nodes (6): 0533. The outline scrolls the isolated HTML view: view.revealPreview and a fixed host script, Alternatives considered, Consequences, Context, Decision, References

### Community 599 - "0534. View > Toggle Outline: a host command and the view.toggleOutline event"
Cohesion: 0.29
Nodes (6): 0534. View > Toggle Outline: a host command and the view.toggleOutline event, Alternatives considered, Consequences, Context, Decision, References

### Community 600 - ".Run"
Cohesion: 0.21
Nodes (8): Fact, ModeToggleButtonStyleTests, DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests, Sta

### Community 602 - "FakeClock"
Cohesion: 0.24
Nodes (7): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, TimeProvider, TimeZoneInfo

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

### Community 608 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 609 - "0523. Live tree updates: one folder watch per workspace, routed by root"
Cohesion: 0.40
Nodes (4): 0523. Live tree updates: one folder watch per workspace, routed by root, Context, Decision, References

### Community 610 - "0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request"
Cohesion: 0.40
Nodes (5): 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request, Consequences, Context, Decision, Not verified

### Community 611 - "0601. HTML export images: page tokens, embedded by the host under the preview's own rules"
Cohesion: 0.33
Nodes (5): 0601. HTML export images: page tokens, embedded by the host under the preview's own rules, Consequences, Context, Decision, Not verified

### Community 612 - "0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP"
Cohesion: 0.33
Nodes (5): 0602. HTML export: inlined styles, embedded KaTeX fonts (OFL), the app's theme at export time, no script, a closed CSP, Consequences, Context, Decision, Owner decision (2026-12-10)

### Community 613 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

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

### Community 624 - ".Format"
Cohesion: 0.36
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 625 - "PrintSettingsTests"
Cohesion: 0.27
Nodes (4): Fact, InlineData, Theory, PrintSettingsTests

### Community 626 - "0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures"
Cohesion: 0.40
Nodes (5): 0610. Print and PDF: settings, defaults, print stylesheet, theme limit, gestures, Consequences, Context, Decision, Not verified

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

### Community 635 - "Export to PDF and Print (folio-u6y.1)"
Cohesion: 0.40
Nodes (5): Built, Deferred (Beads follow-ups, discovered from folio-u6y.1), Export to PDF and Print (folio-u6y.1), Known issues, Results (2026-12-10, run by the agent; the orchestrator has not re-run them)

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

### Community 651 - "0542. Quick Open without a folder: recent files and Open Folder"
Cohesion: 0.40
Nodes (4): 0542. Quick Open without a folder: recent files and Open Folder, Context, Decision, References

### Community 652 - "0543. Quick Open command, shortcut and window"
Cohesion: 0.40
Nodes (4): 0543. Quick Open command, shortcut and window, Context, Decision, References

### Community 653 - "M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.17
Nodes (12): Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Find in Files selects the whole match (folio-y2u.11), Gate M5 results, Keystrokes during a reopen from Core (folio-ea2), Known issues, M5 Workspace  (status: gate passed, tag m5, 2026-12-10; sections below the gate entry are per task), Outline panel (folio-y2u.2) (+4 more)

### Community 654 - "0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme"
Cohesion: 0.29
Nodes (7): 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme, Consequences, Context, Decision, Not verified, References, Tests

### Community 655 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

### Community 656 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 658 - "0072. Shell UI tests never send real input to the foreground window"
Cohesion: 0.40
Nodes (4): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision

### Community 660 - ".Parse"
Cohesion: 0.31
Nodes (5): Descriptors, IEnumerable, IReadOnlyList, Url, ExportSrcSet

### Community 662 - "0216. Interim preview link and image policy until sanitization and remote content land"
Cohesion: 0.40
Nodes (4): 0216. Interim preview link and image policy until sanitization and remote content land, Context, Decision, The seam for folio-7aq.5

### Community 664 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 665 - "Copy rendered selection as rich text (folio-u6y.3)"
Cohesion: 0.33
Nodes (6): Built, Copy rendered selection as rich text (folio-u6y.3), Decisions (ADR links, owner decisions), Deferred (Beads follow-ups, discovered from folio-u6y.3), Known issues, Results (folio-u6y.3 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them)

### Community 666 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 667 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 668 - "construct"
Cohesion: 0.47
Nodes (4): construct(), escape(), inside(), open()

### Community 669 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 671 - "0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text"
Cohesion: 0.29
Nodes (6): 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text, Alternatives rejected, Consequences, Context, Decision, Not verified

### Community 672 - "0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes"
Cohesion: 0.50
Nodes (3): 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes, Consequences, Decision

### Community 673 - "0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting"
Cohesion: 0.50
Nodes (3): 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting, Decision, Not decided here

### Community 674 - "0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places"
Cohesion: 0.40
Nodes (5): 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47), Consequences, Context, Decision

### Community 675 - "0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page"
Cohesion: 0.40
Nodes (5): 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page, Amendment 2026-12-10 (ADR 0407; folio-s47), Consequences, Context, Decision

### Community 676 - "DocumentPrintingTests"
Cohesion: 0.12
Nodes (20): Func, ReadOnlySpan, B, Fact, G, Height, InlineData, IReadOnlyList (+12 more)

### Community 677 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 678 - "0612. Print and PDF scope: Markdown only for 1.0 work so far"
Cohesion: 0.50
Nodes (4): 0612. Print and PDF scope: Markdown only for 1.0 work so far, Consequences, Context, Decision

### Community 679 - "0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame"
Cohesion: 0.29
Nodes (7): 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame, Alternatives considered, Consequences, Context, Decision, References, Tests

### Community 681 - "WpfUiDispatcher"
Cohesion: 0.40
Nodes (3): Action, Task, WpfUiDispatcher

### Community 683 - "0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation"
Cohesion: 0.40
Nodes (4): 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation, Alternatives considered, Consequences, Decision

### Community 684 - "0284. A relative link's `#fragment` reveals the heading, through `editor.action`"
Cohesion: 0.40
Nodes (4): 0284. A relative link's `#fragment` reveals the heading, through `editor.action`, Consequences, Context, Decision

### Community 685 - "0525. Opening a folder: the window's workspace, or a new window"
Cohesion: 0.50
Nodes (4): 0525. Opening a folder: the window's workspace, or a new window, Context, Decision, References

### Community 686 - "0603. In no-activate mode the Save dialog is the shell's own path prompt"
Cohesion: 0.40
Nodes (4): 0603. In no-activate mode the Save dialog is the shell's own path prompt, Consequences, Context, Decision

### Community 687 - "0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source"
Cohesion: 0.33
Nodes (5): 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source, Alternatives rejected, Consequences, Context, Decision

### Community 688 - "0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host"
Cohesion: 0.33
Nodes (5): 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host, Alternatives rejected, Consequences, Context, Decision

### Community 689 - "Self-contained HTML export (folio-u6y.2)"
Cohesion: 0.33
Nodes (6): Built, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Known issues, Results (folio-u6y.2 branch, 2026-12-10, run by the agent; the orchestrator has not re-run them), Self-contained HTML export (folio-u6y.2)

### Community 691 - "M6 Export and print  (status: gate passed, tag m6, 2026-12-10; sections below the gate entry are per task)"
Cohesion: 0.14
Nodes (14): Built, Built, Decisions, Decisions (ADR links, owner decisions), Deferred (each item: what, why, Beads id), Gate M6 results, Known issues, Known issues (+6 more)

### Community 694 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 695 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 696 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 697 - "Print and PDF of HTML documents (folio-hgo)"
Cohesion: 0.40
Nodes (5): Built, Decisions, Deferred, Known issues, Print and PDF of HTML documents (folio-hgo)

### Community 698 - "0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows"
Cohesion: 0.40
Nodes (4): 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows, Consequences, Context, Decision

### Community 699 - "0379. Folio.Snap rejects a capture that has no WPF chrome"
Cohesion: 0.40
Nodes (4): 0379. Folio.Snap rejects a capture that has no WPF chrome, Consequences, Context, Decision

### Community 700 - "IpcException"
Cohesion: 0.23
Nodes (11): Exception, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException (+3 more)

### Community 701 - "IExternalLauncher"
Cohesion: 0.17
Nodes (9): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher, Uri (+1 more)

### Community 702 - "FindPanel"
Cohesion: 0.50
Nodes (4): IsOpen, Window.FindInFiles, FindPanel, FindInFilesPanel

### Community 703 - "BridgeException"
Cohesion: 0.33
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 705 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 706 - "0133. One build id, stamped into Folio.exe and the editor bundle"
Cohesion: 0.50
Nodes (3): 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision

### Community 707 - "0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted"
Cohesion: 0.50
Nodes (3): 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted, Decision, Tests

### Community 708 - "0245. Minimal page-to-host request helper"
Cohesion: 0.50
Nodes (3): 0245. Minimal page-to-host request helper, Amended at merge (2026-12-10), Decision

### Community 717 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 718 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 719 - "0323. Snapshots neutralize charts with relative data (temporary)"
Cohesion: 0.50
Nodes (3): 0323. Snapshots neutralize charts with relative data (temporary), Context, Decision

### Community 720 - "0356. The "What changed" bar: placement, lifetime, keyboard, accessibility"
Cohesion: 0.50
Nodes (3): 0356. The "What changed" bar: placement, lifetime, keyboard, accessibility, Consequences, Decision

## Knowledge Gaps
- **2671 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+2666 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **48 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `BridgeSession` connect `BridgeSession` to `TestUiThread`, `IDisposable`, `IEditorPageLink`, `AutosaveService`, `BridgeEnums.g.cs`, `CopyRichTextTests`, `IDialogService`, `CommandRegistry`, `BridgeSessionContentTests`, `.RunAsync`, `EditorHostContext`, `BridgeSessionReloadTests`, `PasteImageTests`, `.ReopenFromCoreAsync`, `BridgeEndpoint`, `EditorWebView`, `IAsyncDisposable`, `BridgeEndpointTests`, `HtmlExportTests`, `TabEditor`, `Folio.Core.Bridge.Protocol`, `BridgeSessionHostEditRaceTests`, `TextDocument`, `Folio.Core.Workspace`, `BridgeSessionDiffTests`, `BridgeRecords.g.cs`?**
  _High betweenness centrality (0.045) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `IDisposable`, `JumpListService`, `AutosaveService`, `SettingsStore`, `IWorkspaceShell`, `.RenderPdfAsync`, `FolderWatchTests`, `IDialogService`, `PrintExportTests`, `ExternalChangeService`, `CommandRegistry`, `WorkspaceFileOperationsTests`, `LinkOpenOutcome`, `SessionCoordinator`, `ThemeService`, `FindInFilesViewModel`, `Folio.ViewModels.Shell`, `IClipboard`, `.CreateRestored`, `FakeFolderChangeSource`, `.NewDocument`, `SettingsViewModel`, `BannerScene`, `RecentStore`, `.Run`, `ShellRecycleBin`?**
  _High betweenness centrality (0.035) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `TabDragTests`, `SpareEditorTests`, `Host`, `IEditorPageLink`, `AutosaveService`, `RecordingLauncher`, `CopyRichTextTests`, `IDialogService`, `PrintExportTests`, `HtmlPreviewTests`, `HtmlPreviewSessionTests`, `CommandRegistry`, `AppViewModel`, `BridgeSessionContentTests`, `.RunAsync`, `PasteImageTests`, `MainWindow`, `SessionCoordinator`, `HtmlExportTests`, `FindInFilesViewModel`, `.ApplyEdits`, `TabEditor`, `Folio.ViewModels.Shell`, `WindowViewModelTests`, `SessionStore`, `DocumentTabControl`, `.CreateRestored`, `EncodingAndLineEndingTests`, `BridgeSessionHostEditRaceTests`, `Folio.Core.Bridge.Protocol`, `TextDocument`, `.NewDocument`, `BannerScene`, `Folio.Core.Workspace`, `TabEditorTests`, `.SaveAsync`, `ExternalChangeViewModel`, `.Run`, `Folio.Core.Documents`, `DocumentEncoding`?**
  _High betweenness centrality (0.028) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _2671 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `6. Bridge v1 protocol` be split into smaller, more focused modules?**
  _Cohesion score 0.04878048780487805 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 831 files · ~681,992 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 11388 nodes · 26236 edges · 540 communities (500 shown, 40 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 2540 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `717e0cf3`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Build Spec: Folio, a Windows document viewer/editor
- SnapIntegrationTests
- compilerOptions
- Folio.Core.csproj
- ContentHashTests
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
- AppViewModel
- .RunAsync
- EditorHostService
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
- .SaveNew
- client.test.ts
- EditorSession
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
- AppWebEnvironment
- .OpenDocumentAsync
- SessionStore
- SnapStepTests
- protocol.ts
- EncodingAndLineEndingCommandTests
- DocumentTabControl
- .Create
- EncodingAndLineEndingTests
- properties
- .Post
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
- preview.ts
- DocumentDataFilesTests
- .SaveAsync
- .NewDocument
- AutosaveTests
- main.ts
- BridgeMessages
- ExternalChangeViewModel
- .Run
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
- Folio.Core.Bridge.Protocol
- UiThreadMonitor
- TestEnvironment
- NativeMethods
- properties
- BridgeContractTests
- DocumentChangeStateMachine
- AppPaths
- RequestBlocker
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
- transport.ts
- .FetchTextAsync
- properties
- TabDragTracker
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- WaitLaunchTests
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
- DocumentObserver
- Window
- SpareWebViewMeasurementTests
- AutomationHost
- renderer.ts
- properties
- BridgeTestPage
- AutosaveStatusViewModel
- FakeFileSystem
- TransferRef
- DiffView
- ThreadCpuClock
- BridgeSessionContentTests
- map.test.ts
- EditorHostContext
- PasteImageTests
- GcPauseRecorder
- UiaDriver
- MainWindow
- .ComputeEdits
- BackgroundPrimaryProcess
- ForwardedShortcut
- ReplaceRenameCollisionTests
- RenderResponse
- IDisposable
- AutomationCaptureTests
- RecordingLoggerFactory
- asyncBlocks.ts
- TextRange
- DialogService
- WhatChanged
- CommandPaletteViewModel
- NativeStack
- .CreateRestored
- EditorHelpersTests
- BrowserFreezer
- ScrollSync
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- RecentStoreOptions
- Task
- .MakeNonActivating
- purify.ts
- ExternalChangeServiceTests
- DocFlushResult
- ExternalChangeService
- .IsAppOrigin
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
- asyncBlocksPage.test.ts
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
- TextDocument
- FolioApp
- properties
- SessionSnapshot
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- nodes.ts
- SessionTypes.cs
- .ReadTextAsync
- ResourceDictionary
- IBridgeTransport
- .Normalize
- CommandPaletteFilter
- SettingsWindowLoadTests
- SelfSaveSuppressor
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- RemoteDataFetcher
- reload.spec.ts
- .HostFor
- AutomationProtocol
- properties
- .RunUntilAsync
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
- properties
- .Resolve
- TabDragTests
- BridgeSessionReloadTests
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- parse.ts
- 0200. LaTeX is out of the initial release
- required
- ContentPolicy
- DocumentFolderFilesTests
- AutomationEndpoint
- Folio.Snap
- blockPolicy.ts
- ShellTests
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- SnapManifestTests
- preview.spec.ts
- Window
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- helpers.ts
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- .Format
- .With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- FolioCommand
- tokenizeAbbrDefinition
- .Map
- Folio.UiTests
- index.ts
- NavigationGuard
- IFileSystemAccess
- Folio.Core.Preview
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- ThemeService
- 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`
- FakeDispatcher
- BridgeSessionDiffTests
- csvReload.spec.ts
- BridgeRecords.g.cs
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- AgentSim
- CommandRegistry
- AppPagePolicyTests
- PendingRequest
- .CreateKeyBindings
- package.json
- Gesture
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- TestUiThread
- .Resolve
- WindowCapture
- AppPagePolicy
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- .ConsumeAsync
- 0217. Bidirectional scroll sync and preview scroll preservation
- .StopAsync
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0216. Interim preview link and image policy until sanitization and remote content land
- DiffCloseReason
- .ParseArgs
- BridgeSessionCustomCssTests
- .SeedAsync
- FileChangeMonitorTests
- LinkOpenOutcome
- Settings/SettingsTestSupport.cs
- .Log
- .AnswerAsync
- 0375. Folio's reads can make another program's atomic save fail; keep them short and rare
- syntaxMark.ts
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- .DisposeAsync
- IUiDispatcher
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0343. Per-document change state machine: pure, effects out, five notice kinds
- BridgeEnums.g.cs
- scripts
- TinyHttpServer
- EditorViewState
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- EolKind
- UiThreadMailbox
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- ThemeCustomCssPayload
- .ShellRenderedAsync
- ModeToggleButton
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- 0346. Deleted files: a 3 s grace window, renamed away is deleted
- 0347. A reload never discards input: applied in the page first, taken into Core from the echo
- FolderWatchTests
- syntaxMathText.ts
- .LoadAsync
- 0348. One change monitor per app; tabs watch through ExternalChangeService
- 0072. Shell UI tests never send real input to the foreground window
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet
- previewCsv.test.ts
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- 0349. Disk equal to the buffer is adopted silently; lossy, binary and line-ending-only content
- 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore
- definitions
- WpfUiThread
- .Apply
- 0182. Prune the recent list after first paint, on the thread pool
- .CaptureComposed
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- IExternalLauncher
- App
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- IpcException
- csv/README.md
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0292. What a document may configure in Mermaid
- .ReadAllBytes
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- .StartAsync
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- IpcProtocol
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0331. Maps: static, inline data only, properties as plain text, checked input with limits
- FolioLogOptions
- PathPolicy
- 0333. Map chunk: topojson-client, lazy loading and the license closure
- LineDocument
- IDialogService
- 0132. Every save first flushes the page and checks the LF hash
- TabInsertionAdorner
- 0282. When a task checkbox is clickable, and how it behaves
- mdast-util-definition-list
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- DocumentChangeStateMachineTests
- ViewMode
- shiki
- enum
- 0235. Content policy bridge messages and the page's typed `request()`
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- ValueTask
- WpfUiDispatcher
- mermaidElk.ts
- mermaidKatex.ts
- hast-util-raw
- hast-util-sanitize
- mdast-util-to-markdown
- micromark-util-character
- micromark-util-classify-character
- micromark-util-resolve-all
- remark-parse
- mermaid
- unified
- remark-gfm
- topojson-client
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change
- 0320. Render-complete waits for the images of the render
- 0321. Playwright snapshot tests over the fixtures
- 0322. Snapshot baselines are compared in CI with a tolerance
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- vega-interpreter
- topojson-client.d.ts
- 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits
- 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins
- JsonSerializerContext
- IEditorPageLink
- 0253. Table view: scroll sync by source line, off while sorted
- Folio.Core.Session
- tasks.node.test.ts
- hast-util-to-html
- mdast-util-to-string
- 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes
- micromark-util-symbol
- 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted
- remark-stringify
- vega
- yaml
- .ToDocumentEdits
- .A_mode_button_uses_the_ToggleButton_style_in_scope_and_follows_a_change_of_it
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- 0324. The host confirms the page's render state before a capture
- Kind
- 0342. Polling fallback and poll-only network and WSL paths
- CommandIds.cs
- 0360. The change banner and the tab marker
- 0370. CSV/TSV table: rows changed by a reload are highlighted by source line
- github-slugger
- 0133. One build id, stamped into Folio.exe and the editor bundle
- 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted
- 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet
- 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes
- Folio.Core.Logging
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0221. Line-ending conversion and the page's model EOL
- 0340. File change monitor: watcher, coalescer, probe, events
- 0341. Self-save suppression: registration before the write, no time window after it
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- 0283. Task toggle tests: what is covered where
- 0323. Snapshots neutralize charts with relative data (temporary)
- BridgeConstants.g.cs

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 112 edges
2. `TextDocument` - 100 edges
3. `BridgeSession` - 90 edges
4. `EditorWebView` - 81 edges
5. `LivePreview` - 73 edges
6. `AppViewModel` - 70 edges
7. `Folio.Core.Documents` - 69 edges
8. `WindowViewModel` - 67 edges
9. `BridgeEndpoint` - 65 edges
10. `ChangeMonitorEngine` - 53 edges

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

## Communities (540 total, 40 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.05
Nodes (36): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+28 more)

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

### Community 6 - "ContentHashTests"
Cohesion: 0.16
Nodes (9): Folio.Core.Tests, CancellationToken, Stream, Task, ContentHash, Fact, string, Task (+1 more)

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
Cohesion: 0.07
Nodes (26): Blockers, Built, Built, Built, Built, Decisions, Decisions (ADR links, owner decisions), Decisions (ADR links, owner decisions) (+18 more)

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
Nodes (19): ADR-0123, ForwardedShortcut, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike (+11 more)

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
Cohesion: 0.06
Nodes (32): FrozenSet, ItemCollection, bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet (+24 more)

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
Cohesion: 0.03
Nodes (51): Placement, Dispatcher, CommandPaletteWindowPresenter, IReadOnlyList, Point, Size, Vector, ITabDropShell (+43 more)

### Community 59 - ".RunAsync"
Cohesion: 0.20
Nodes (10): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+2 more)

### Community 60 - "EditorHostService"
Cohesion: 0.05
Nodes (43): Adopted, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken, Dictionary (+35 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.06
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (43): fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange (+35 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (41): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, string, InstanceIdentity, Func, int (+33 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (13): InlineValue, Name, char, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult (+5 more)

### Community 65 - "mapDraw.ts"
Cohesion: 0.07
Nodes (45): RFC-7946, checkPair(), checkTopoGeometry(), clip(), describeProperties(), drawMap(), fmt(), GRATICULE_STEPS (+37 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (31): PendingRequest, Action, bool, CancellationToken, CancellationTokenSource, Channel, ConcurrentDictionary, Dictionary (+23 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.11
Nodes (22): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+14 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.05
Nodes (38): CoreWebView2Controller, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, PageMessagesBefore, Policy, Uri, Action (+30 more)

### Community 70 - "client.ts"
Cohesion: 0.05
Nodes (64): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+56 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.24
Nodes (7): CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests, SessionAssert

### Community 72 - "SessionCoordinator"
Cohesion: 0.09
Nodes (20): Document, Problem, TabRestore, AppViewModel, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel (+12 more)

### Community 73 - ".SaveNew"
Cohesion: 0.05
Nodes (39): ByHandleFileInformation, ICollection, IOException, CancellationToken, Exception, FileStream, int, List (+31 more)

### Community 74 - "client.test.ts"
Cohesion: 0.07
Nodes (41): DiagnosticLevel, TransferChunk, TransferRef, isHigh(), isLow(), LfHash, lfSha256(), normalizeToLf() (+33 more)

### Community 75 - "EditorSession"
Cohesion: 0.06
Nodes (27): DiffClosePayload, DocSavedPayload, EditorActionPayload, EditorSettings, HelloResult, TestTransport, resolveLanguageId(), EditorSession (+19 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.14
Nodes (12): FileInfo, ILoggerProvider, bool, Channel, FileStream, int, long, string (+4 more)

### Community 77 - "editing.ts"
Cohesion: 0.05
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.17
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.16
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.15
Nodes (10): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+2 more)

### Community 81 - "BridgeSession"
Cohesion: 0.06
Nodes (24): EditorActionEventArgs, PendingReload, ErrorReportPayload, RenderCompletedPayload, ViewReadyPayload, Action, bool, CancellationToken (+16 more)

### Community 82 - "csv/table.ts"
Cohesion: 0.08
Nodes (34): changedRowIndexes(), headerChanged(), ADR-0370, DelimitedFormat, ParsedTable, createCollator(), isBlank(), isNumericColumn() (+26 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.08
Nodes (13): Folio.Snap.Tests, Folio.Core.Tests.Ipc, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Tests.Recent, Folio.Core.Paths, Folio.Core.CommandLine, Folio.Core.Ipc (+5 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.08
Nodes (16): Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Autosave, Folio.ViewModels.Shell, Folio.ViewModels.Documents, EventArgs, CloseGuard (+8 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (20): JsonDocumentOptions, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode, JsonObject (+12 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (22): abbreviationPattern(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp(), HastTransform (+14 more)

### Community 87 - "AppWebEnvironment"
Cohesion: 0.09
Nodes (20): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+12 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.13
Nodes (9): string, FolderNotice, CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel (+1 more)

### Community 89 - "SessionStore"
Cohesion: 0.10
Nodes (27): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken, ConditionalWeakTable, DateTime (+19 more)

### Community 90 - "SnapStepTests"
Cohesion: 0.14
Nodes (8): Fact, InlineData, string, Theory, SnapStepTests, IReadOnlyList, JsonElement, KeyValuePair

### Community 91 - "protocol.ts"
Cohesion: 0.03
Nodes (77): ADR-0024, ADR-0122, ADR-0244, ApplyEditsReason, ChangeOrigin, ClipboardPasteImagePayload, ClipboardPasteImageResult, CommandInvokePayload (+69 more)

### Community 92 - "EncodingAndLineEndingCommandTests"
Cohesion: 0.15
Nodes (8): EncodingFitReport, LineEnding, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests

### Community 93 - "DocumentTabControl"
Cohesion: 0.08
Nodes (21): Control, DependencyProperty, DpiScale, Host, MouseEventArgs, bool, DependencyObject, double (+13 more)

### Community 94 - ".Create"
Cohesion: 0.11
Nodes (12): int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact, InlineData, MemberData (+4 more)

### Community 95 - "EncodingAndLineEndingTests"
Cohesion: 0.13
Nodes (11): Id, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests (+3 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - ".Post"
Cohesion: 0.10
Nodes (16): Action, Exception, IReadOnlyList, TimeSpan, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs, SettingsStoreOptions, SettingsStoreStatistics (+8 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.15
Nodes (5): Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 99 - ".Find"
Cohesion: 0.18
Nodes (10): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, Fact, TimeSpan (+2 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.09
Nodes (28): NumericParse, double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings (+20 more)

### Community 101 - "Window"
Cohesion: 0.05
Nodes (38): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+30 more)

### Community 102 - "mermaidPolicy.ts"
Cohesion: 0.06
Nodes (36): Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID, filterValue(), FONT_PROPERTIES, HTML_CLASSES (+28 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (18): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+10 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.16
Nodes (15): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+7 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.12
Nodes (15): Message, ChoiceOption, ChoiceRequest, ConfirmRequest, OpenFileRequest, SaveFileRequest, UnsavedChangesChoice, UnsavedDocument (+7 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.07
Nodes (22): ReadOnlySpan, WordCounter, Task, bool, CancellationToken, Exception, Func, int (+14 more)

### Community 109 - "preview.ts"
Cohesion: 0.08
Nodes (28): PatchStats, EMPTY_TABLE, formatBytes(), InFlight, PreviewRenderInfo, ScrollAnchor, Shown, ADR-0212 (+20 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - ".SaveAsync"
Cohesion: 0.17
Nodes (10): CancellationToken, Task, DocumentFile, SaveResult, ISelfSaveRegistry, CancellationToken, Fact, SupportedOSPlatform (+2 more)

### Community 112 - ".NewDocument"
Cohesion: 0.13
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.06
Nodes (33): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, DocumentTabViewModel, Fact, Path (+25 more)

### Community 114 - "main.ts"
Cohesion: 0.04
Nodes (42): ADR-0356, PAGE_BUILD_ID, ADR-0133, asyncBlocks, boot(), changes, codeTools, container (+34 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.04
Nodes (51): ContentPolicyPayload, DiffClosePayload, DiffOpenResult, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult (+43 more)

### Community 116 - "ExternalChangeViewModel"
Cohesion: 0.10
Nodes (16): IRelayCommand, RelayCommand, ReloadRequested, AsyncRelayCommand, bool, DocumentChangedEventArgs, DocumentTabViewModel, IAsyncRelayCommand (+8 more)

### Community 117 - ".Run"
Cohesion: 0.06
Nodes (28): AutomationHost, DispatcherUnhandledExceptionEventArgs, LoggerFactory, bool, CancellationToken, DispatcherTimer, ILogger, int (+20 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.08
Nodes (15): Folio.Core.Tests.Changes, Folio.Core.Tests.IO, Folio.Core.Watching, Folio.ViewModels.ExternalChanges, Folio.Core.Tests.Documents, Folio.Core.Changes, Folio.Core.Tests.Watching, Folio.Core.IO (+7 more)

### Community 120 - "docId"
Cohesion: 0.06
Nodes (37): altVersionId, docId, state, description, $ref, DiffOpenPayload, DocFlushPayload, DocGetTextPayload (+29 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.06
Nodes (31): HandleRef, HwndHost, Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher (+23 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.18
Nodes (8): WindowRestore, IReadOnlyList, CancellationToken, Fact, Guid, IReadOnlyList, Task, SessionCoordinatorTests

### Community 123 - ".Split"
Cohesion: 0.13
Nodes (16): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+8 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.12
Nodes (17): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+9 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.10
Nodes (18): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+10 more)

### Community 128 - "CommandTests"
Cohesion: 0.16
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.15
Nodes (16): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, CancellationToken, Dictionary, Func (+8 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (33): dompurify, gemoji, hast-util-from-html, mdast-util-from-markdown, mdast-util-math, mdast-util-to-hast, micromark-extension-definition-list, micromark-extension-math (+25 more)

### Community 131 - "Task"
Cohesion: 0.08
Nodes (26): FakeAutomation, IAsyncLifetime, CancellationToken, Task, TimeSpan, AutomationCaptured, AutomationOpenWindow, AutomationRendered (+18 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.16
Nodes (13): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+5 more)

### Community 133 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.11
Nodes (15): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Settings, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor (+7 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "TestEnvironment"
Cohesion: 0.09
Nodes (13): Fact, string, Task, CustomCssTests, Fact, Task, EditorWebViewTests, TestEnvironment (+5 more)

### Community 136 - "NativeMethods"
Cohesion: 0.09
Nodes (15): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+7 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.12
Nodes (10): int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - "DocumentChangeStateMachine"
Cohesion: 0.13
Nodes (19): DiskContent, bool, DateTimeOffset, int, IReadOnlyList, List, string, TimeProvider (+11 more)

### Community 140 - "AppPaths"
Cohesion: 0.09
Nodes (18): CancellationToken, ILogger, Program, Func, string, AutomationLaunchPolicy, IReadOnlyList, LaunchOptions (+10 more)

### Community 141 - "RequestBlocker"
Cohesion: 0.15
Nodes (11): CoreWebView2Settings, CoreWebView2WebResourceRequestedEventArgs, Action, bool, CoreWebView2, CoreWebView2Environment, Func, string (+3 more)

### Community 142 - "harness.ts"
Cohesion: 0.02
Nodes (94): ADR-0017, ADR-0090, ADR-0321, ADR-0323, DocChangedPayload, DocOpenPayload, LinkOpenPayload, FIXTURES (+86 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "Pipeline"
Cohesion: 0.17
Nodes (9): DateTime, DateTimeOffset, Fact, int, IReadOnlyList, List, TimeSpan, ChangePipelineTests (+1 more)

### Community 145 - "SessionJson"
Cohesion: 0.16
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+1 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.02
Nodes (63): 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision, 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Consequences, Context, Decision, 0240. Markdown emphasis toggle (Ctrl+B / Ctrl+I) (+55 more)

### Community 148 - "SettingsStore"
Cohesion: 0.12
Nodes (17): FileRead, ParseResult, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList (+9 more)

### Community 149 - "properties"
Cohesion: 0.05
Nodes (42): baseVersion, changes, edits, highlight, keepScroll, origin, reason, $ref (+34 more)

### Community 150 - "ChangeMonitorEngine"
Cohesion: 0.08
Nodes (27): Directory, FileEntry, FolderEntry, IEqualityComparer, New, Old, Recursive, Action (+19 more)

### Community 151 - ".Update"
Cohesion: 0.13
Nodes (11): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Fact, InlineData (+3 more)

### Community 152 - "transport.ts"
Cohesion: 0.15
Nodes (9): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, WebView2Transport (+1 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.20
Nodes (8): IPAddress, Task, Uri, Fact, InlineData, Task, Theory, RemoteDataFetcherTests

### Community 154 - "properties"
Cohesion: 0.11
Nodes (22): properties, properties, description, $ref, type, $ref, type, type (+14 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.11
Nodes (15): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragDecision (+7 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.28
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (20): Competitors, ReadyThreads, Stall, bool, byte, Dictionary, DllImport, double (+12 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.16
Nodes (12): IReadOnlyList, Process, ProcessResult, AutomationElement, CancellationToken, Fact, Process, Task (+4 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.11
Nodes (14): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+6 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "highlight.ts"
Cohesion: 0.03
Nodes (13): ADR-0265, ALIASES, codeElement(), fontClasses(), HIGHLIGHT_MAX_LINE, LANGUAGES, lineElement(), Loader (+5 more)

### Community 163 - "TestWorkspace"
Cohesion: 0.20
Nodes (9): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, Seed (+1 more)

### Community 164 - "EngineHarness"
Cohesion: 0.08
Nodes (20): FakeWatcher, Exception, IDisposable, FileSystemWatcherFactory, IDirectoryWatcherFactory, IDirectoryWatcherSink, RawEvent, RawEventKind (+12 more)

### Community 165 - "Monaco"
Cohesion: 0.06
Nodes (31): ADR-0124, ADR-0281, ThemeMode, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage (+23 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - ".RunMs"
Cohesion: 0.13
Nodes (7): Fact, ChangeMonitorEngineTests, Fact, FewerReadsTests, Fact, SelfSaveSuppressionTests, TimeSpan

### Community 168 - "IAutomationSurface"
Cohesion: 0.15
Nodes (12): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+4 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.17
Nodes (13): ActivationWindow, Fixture, Fact, IInputElement, List, Menu, MenuItem, Task (+5 more)

### Community 170 - "LivePreview"
Cohesion: 0.11
Nodes (4): ContentPolicy, connectHost(), LivePreview, ScrollMap

### Community 171 - "Folio.App.Wpf.WebHost"
Cohesion: 0.11
Nodes (8): Folio.App.Wpf.Tests, Folio.App.Wpf.Services, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.App.Wpf.Input, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure

### Community 172 - ".CaptureFrame"
Cohesion: 0.21
Nodes (9): int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint, NativeRect (+1 more)

### Community 173 - "vega.test.ts"
Cohesion: 0.03
Nodes (98): ADR-0301, vegaBlocks, createDataReader(), DATA_EXTENSIONS, dataError(), DataReader, DataRequest, DataUrlDecision (+90 more)

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 176 - "Window"
Cohesion: 0.05
Nodes (43): App.Theme, CloseTab, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, EncodingDisplay, ExternalChange, ExternalChange.IsMarked (+35 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.17
Nodes (13): Private, Sample, Action, Count, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.23
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "renderer.ts"
Cohesion: 0.10
Nodes (18): DEFAULT_IMAGE_TIMEOUT_MS, unsettledImages(), whenImagesSettled(), Built, countLines(), MarkdownRenderer, ADR-0213, ADR-0230 (+10 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "BridgeTestPage"
Cohesion: 0.16
Nodes (11): IAsyncDisposable, ConcurrentDictionary, ConcurrentQueue, Dictionary, int, IReadOnlyList, List, long (+3 more)

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.13
Nodes (11): Detail, ObservableObject, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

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
Nodes (13): RecordingLauncher, RecordingOpener, RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, List (+5 more)

### Community 188 - "map.test.ts"
Cohesion: 0.05
Nodes (33): AsyncBlockHost, AsyncBlockHostOptions, BLOCK_STATE_ATTRIBUTE, BlockRun, BlockRunResult, DEFAULT_BLOCK_TIMEOUT_MS, message(), PAGE_ERROR_ATTRIBUTE (+25 more)

### Community 189 - "EditorHostContext"
Cohesion: 0.13
Nodes (11): EditorSettings, ThemeInfo, bool, double, int, object, string, EditorHostContext (+3 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): FakeClipboard, byte, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.14
Nodes (11): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+3 more)

### Community 192 - "UiaDriver"
Cohesion: 0.18
Nodes (13): SnapElement, AutomationElement, CancellationToken, Func, IEnumerable, int, List, string (+5 more)

### Community 193 - "MainWindow"
Cohesion: 0.10
Nodes (11): CancelEventArgs, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, RoutedEventArgs, Task (+3 more)

### Community 194 - ".ComputeEdits"
Cohesion: 0.11
Nodes (14): A, B, Hunk, Dictionary, int, IReadOnlyList, List, Hunk (+6 more)

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.07
Nodes (25): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+17 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - "ReplaceRenameCollisionTests"
Cohesion: 0.17
Nodes (14): Blocked, Elapsed, Ops, Renames, Result, Action, CancellationToken, InlineData (+6 more)

### Community 198 - "RenderResponse"
Cohesion: 0.05
Nodes (35): RenderCompletedPayload, TaskToggleOutcome, TaskToggleRequest, DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, exceedsUtf8Bytes(), PreviewDocument, PreviewOptions (+27 more)

### Community 199 - "IDisposable"
Cohesion: 0.05
Nodes (42): FakeWatch, IDisposable, Input, ChangeEvent, CancellationTokenSource, Channel, ChannelReader, Exception (+34 more)

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.16
Nodes (11): Color, Int32Rect, NativeRect, BitmapSource, CancellationToken, Fact, FrameworkElement, NativeRect (+3 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "asyncBlocks.ts"
Cohesion: 0.06
Nodes (41): AsyncBlockCounts, AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild() (+33 more)

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "DialogService"
Cohesion: 0.18
Nodes (9): Folio.App.Wpf.Dialogs, IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService (+1 more)

### Community 205 - "WhatChanged"
Cohesion: 0.11
Nodes (8): HostChangeListener, ReloadInfo, ADR-0352, WHAT_CHANGED_VISIBLE_MS, WhatChanged, WhatChangedOptions, Setup, ADR-0352

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.17
Nodes (8): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory, FakePalettePresenter

### Community 207 - "NativeStack"
Cohesion: 0.20
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 208 - ".CreateRestored"
Cohesion: 0.21
Nodes (8): FrozenDictionary, IReadOnlyList, FormatInfo, Guid, FileTypeFilter, Fact, Task, RestoredTabTests

### Community 209 - "EditorHelpersTests"
Cohesion: 0.19
Nodes (8): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, InlineData, Theory, EditorHelpersTests

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "ScrollSync"
Cohesion: 0.10
Nodes (8): EditorScrollSurface, Expectation, ScrollSurface, ScrollSync, ScrollSyncOptions, Side, ADR-0217, FakeSurface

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

### Community 217 - "RecentStoreOptions"
Cohesion: 0.18
Nodes (9): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentChangedEventArgs, RecentDiagnosticCode (+1 more)

### Community 218 - "Task"
Cohesion: 0.15
Nodes (9): byte, string, Task, WpfClipboard, Task, ClipboardImage, IClipboard, Task (+1 more)

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 220 - "purify.ts"
Cohesion: 0.04
Nodes (94): ADR-0231, ADR-0302, addSourcePositions(), ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS (+86 more)

### Community 221 - "ExternalChangeServiceTests"
Cohesion: 0.29
Nodes (5): CancellationToken, DocumentTabViewModel, Fact, Task, ExternalChangeServiceTests

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "ExternalChangeService"
Cohesion: 0.14
Nodes (11): ILogger, bool, CancellationTokenSource, Dictionary, DocumentTabViewModel, Func, HashSet, ILogger (+3 more)

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - "SnapManifest.cs"
Cohesion: 0.09
Nodes (25): Dictionary, GeneratedRegex, int, IReadOnlyDictionary, IReadOnlyList, JsonElement, KeyValuePair, Regex (+17 more)

### Community 227 - "Folio.UiTests"
Cohesion: 0.08
Nodes (11): Folio.UiTests, EditorTests, CancellationToken, Window, EncodingStatusTests, LaunchSmokeTests, string, MarkdownHelpersTests (+3 more)

### Community 228 - "ViewMode"
Cohesion: 0.19
Nodes (10): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+2 more)

### Community 229 - "BannerScene"
Cohesion: 0.10
Nodes (16): AutomationPeer, DependencyPropertyChangedEventArgs, EventArgs, string, ExternalChangeBanner, Channel, DependencyObject, Fact (+8 more)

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
Nodes (14): CloseCommand, Offers, ShowChangesLabel, DismissCommand, KeepMineCommand, KeepOpenAsUnsavedCommand, Kind, Message (+6 more)

### Community 235 - "asyncBlocksPage.test.ts"
Cohesion: 0.11
Nodes (12): ADR-0266, ClipboardWriter, CodeTools, CodeToolsOptions, copyText(), LINE_NUMBERS_CLASS, LINE_NUMBERS_STORAGE_KEY, mathFontsRenderer() (+4 more)

### Community 236 - "processor.ts"
Cohesion: 0.16
Nodes (20): AbbrDefinition, parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast(), ADR-0030, ADR-0261 (+12 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.04
Nodes (60): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+52 more)

### Community 239 - ".Args"
Cohesion: 0.16
Nodes (16): Fact, Fact, Task, Fact, Fact, Task, Fact, PreviewTests (+8 more)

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
Cohesion: 0.25
Nodes (7): IValueConverter, CultureInfo, Type, EnumEqualsConverter, OffersActionConverter, ShowChangesLabelConverter, VisibleWhenConverter

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - "TextDocument"
Cohesion: 0.07
Nodes (22): Encoder, Exception, IncrementalHash, DiskComparison, ReadOnlyMemory, DiskState, DocumentEncodingException, EncodedDocument (+14 more)

### Community 247 - "FolioApp"
Cohesion: 0.10
Nodes (17): CheckBox, ControlType, AutomationElement, int, MenuItem, string, StringBuilder, UIA3Automation (+9 more)

### Community 248 - "properties"
Cohesion: 0.09
Nodes (24): blockErrors, durationMs, seq, surface, description, $ref, RenderCompletedPayload, ViewReadyPayload (+16 more)

### Community 249 - "SessionSnapshot"
Cohesion: 0.07
Nodes (20): ILogger, Task, ShellSession, Task, SessionFlushResult, SessionRestoreResult, SessionSnapshot, CancellationToken (+12 more)

### Community 250 - "0130. Tab editors: one panel per window, created on first show, capped at 8 live"
Cohesion: 0.22
Nodes (8): 0130. Tab editors: one panel per window, created on first show, capped at 8 live, Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread, Amendment 2026-12-10 (folio-72m.10, folio-72m.28), Amendment 2026-12-10 (folio-72m.27): the spare is built, Consequences and unverified points, Context, Decision, Measurements

### Community 251 - "0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client"
Cohesion: 0.22
Nodes (8): 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client, Alternatives considered, Amendment (2026-12-10, folio-72m.33): the started primary's token, Consequences, Context, Decision, Not verified, References

### Community 252 - "nodes.ts"
Cohesion: 0.10
Nodes (21): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+13 more)

### Community 253 - "SessionTypes.cs"
Cohesion: 0.10
Nodes (19): Session, Action, Exception, int, long, TimeProvider, TimeSpan, BufferUnavailable (+11 more)

### Community 254 - ".ReadTextAsync"
Cohesion: 0.19
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 255 - "ResourceDictionary"
Cohesion: 0.22
Nodes (8): Chrome, Label, ResourceDictionary, SelectedBar, Fact, TabStyleTests, Border, TextBlock

### Community 256 - "IBridgeTransport"
Cohesion: 0.22
Nodes (7): CancellationToken, ValueTask, IBridgeTransport, CancellationToken, int, ValueTask, CountingTransport

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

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

### Community 268 - "RemoteDataFetcher"
Cohesion: 0.14
Nodes (10): HttpClient, HttpResponseMessage, SocketsHttpConnectionContext, CancellationToken, Encoding, Func, Stream, TimeSpan (+2 more)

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

### Community 273 - ".RunUntilAsync"
Cohesion: 0.26
Nodes (10): Live, CancellationToken, Fact, Func, IDisposable, IReadOnlyList, Task, TimeSpan (+2 more)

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

### Community 313 - "patch.ts"
Cohesion: 0.04
Nodes (63): ADR-0216, isAllowedTag(), isSvgTag(), attributeOf(), Block, blockKey(), convert(), cyrb53() (+55 more)

### Community 314 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 315 - "properties"
Cohesion: 0.05
Nodes (42): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+34 more)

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
Cohesion: 0.33
Nodes (5): 0181. A folder on the command line says folders open in a later version, Alternatives considered, Context, Decision, References

### Community 323 - "parse.ts"
Cohesion: 0.28
Nodes (11): RFC-4180, countBreaks(), parseDelimited(), ParseOptions, parseWith(), resolveDelimiter(), SNIFF_CANDIDATES, sniffCsvDelimiter() (+3 more)

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 326 - "ContentPolicy"
Cohesion: 0.14
Nodes (14): remoteAllowed, description, properties, $ref, required, type, ContentPolicy, contentPolicy (+6 more)

### Community 327 - "DocumentFolderFilesTests"
Cohesion: 0.25
Nodes (6): byte, Fact, InlineData, string, Theory, DocumentFolderFilesTests

### Community 328 - "AutomationEndpoint"
Cohesion: 0.04
Nodes (61): ClientPid, Request, AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan (+53 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.29
Nodes (6): Folio.Snap, Manifest (version 1), Run, Safety, Settings and afterLoad steps (external-change shots, ADR 0376), What "rendered" means today

### Community 330 - "blockPolicy.ts"
Cohesion: 0.04
Nodes (56): BLOCK_ATTRIBUTE, BLOCK_KINDS, classAllowed(), CODE_PROPERTIES, codeDeclaration(), KATEX_CLASSES, MATH_COLOR_PROPERTIES, MATH_KEYWORD_PROPERTIES (+48 more)

### Community 331 - "ShellTests"
Cohesion: 0.27
Nodes (5): TimeSpan, Bitmap, Fact, Window, ShellTests

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "SnapManifestTests"
Cohesion: 0.18
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 334 - "preview.spec.ts"
Cohesion: 0.13
Nodes (7): addEventListener(), FIXTURES, installProbe(), open(), payload(), ADR-0214, ADR-0310

### Community 335 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+7 more)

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

### Community 341 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 342 - ".Format"
Cohesion: 0.36
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 343 - ".With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content"
Cohesion: 0.18
Nodes (15): Fact, string, Task, TimeSpan, Window, AgentSimulatorTests, AutomationElement, CancellationToken (+7 more)

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - "FolioCommand"
Cohesion: 0.17
Nodes (8): ICommand, DelegateCommand, CancellationToken, Exception, Func, Task, CommandFailedEventArgs, FolioCommand

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 348 - "Folio.UiTests"
Cohesion: 0.40
Nodes (4): Folio.UiTests, M1 feature to test map (folio-72m.13), M3 external change banner (folio-e33.5, ADR 0360), Not covered here

### Community 349 - "index.ts"
Cohesion: 0.14
Nodes (20): ADR-0280, ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), markdownExtensions (+12 more)

### Community 350 - "NavigationGuard"
Cohesion: 0.16
Nodes (6): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard

### Community 351 - "IFileSystemAccess"
Cohesion: 0.12
Nodes (15): CancellationToken, Func, int, IReadOnlyList, SafeFileHandle, FileReadResult, IFileSystemAccess, PhysicalFileSystemAccess (+7 more)

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "ThemeService"
Cohesion: 0.17
Nodes (9): bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme, FakeTheme (+1 more)

### Community 357 - "0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`"
Cohesion: 0.33
Nodes (5): 0352. Reload edit contract: `doc.applyEdits` already says why and whether to highlight; "What changed" is page-local; `diff.state.kind`, Consequences, Context, Decision, What exists (checked in `protocol.ts` and the generated C#)

### Community 358 - "FakeDispatcher"
Cohesion: 0.38
Nodes (3): Action, Queue, FakeDispatcher

### Community 359 - "BridgeSessionDiffTests"
Cohesion: 0.29
Nodes (8): DocumentTabViewModel, Fact, FakeDialogs, Func, List, Task, TempDir, BridgeSessionDiffTests

### Community 360 - "csvReload.spec.ts"
Cohesion: 0.16
Nodes (7): ANIMATED, open(), REDUCED, reload(), request(), ADR-0352, ADR-0370

### Community 361 - "BridgeRecords.g.cs"
Cohesion: 0.06
Nodes (32): IReadOnlyDictionary, IReadOnlyList, ClipboardPasteImagePayload, ClipboardPasteImageResult, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentReadDataPayload (+24 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "AgentSim"
Cohesion: 0.18
Nodes (8): IReadOnlyList, JsonElement, List, Lock, Process, string, TimeSpan, AgentSim

### Community 364 - "CommandRegistry"
Cohesion: 0.14
Nodes (13): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+5 more)

### Community 365 - "AppPagePolicyTests"
Cohesion: 0.29
Nodes (4): Fact, InlineData, Theory, AppPagePolicyTests

### Community 366 - "PendingRequest"
Cohesion: 0.20
Nodes (8): CancellationTokenRegistration, ITimer, TaskCompletionSource, TimeSpan, IncomingItem, PendingRequest, TransferTimeoutItem, WorkItem

### Community 367 - ".CreateKeyBindings"
Cohesion: 0.11
Nodes (14): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+6 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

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

### Community 376 - ".Resolve"
Cohesion: 0.22
Nodes (9): DirectoryInfo, FileSystemInfo, Dictionary, HashSet, IReadOnlyDictionary, long, DocumentFileProblem, DocumentFileResult (+1 more)

### Community 377 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 378 - "AppPagePolicy"
Cohesion: 0.24
Nodes (4): CoreWebView2WebMessageReceivedEventArgs, string, AppPagePolicy, WebMessageVerdict

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - ".ConsumeAsync"
Cohesion: 0.27
Nodes (3): DateOnly, DateTimeOffset, Exception

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - ".StopAsync"
Cohesion: 0.18
Nodes (5): Task, Task, long, Task, UiResponsiveness

### Community 384 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 385 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 386 - "0216. Interim preview link and image policy until sanitization and remote content land"
Cohesion: 0.40
Nodes (4): 0216. Interim preview link and image policy until sanitization and remote content land, Context, Decision, The seam for folio-7aq.5

### Community 387 - "DiffCloseReason"
Cohesion: 0.31
Nodes (4): DiffCloseReason, DiffCloseReasonJsonConverter, DiffCloseReasonWire, DiffStatePayload

### Community 388 - ".ParseArgs"
Cohesion: 0.33
Nodes (6): IReadOnlyList, string, Task, TimeSpan, Program, SnapOptions

### Community 389 - "BridgeSessionCustomCssTests"
Cohesion: 0.40
Nodes (4): Fact, FakeDialogs, Task, BridgeSessionCustomCssTests

### Community 390 - ".SeedAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

### Community 391 - "FileChangeMonitorTests"
Cohesion: 0.16
Nodes (11): ValueTask, ValueTask, CancellationToken, Fact, FakeTimeProvider, List, Task, TimeSpan (+3 more)

### Community 392 - "LinkOpenOutcome"
Cohesion: 0.21
Nodes (7): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, DocumentTabViewModel, Task, IContentPolicyTarget, IDocumentLinkOpener

### Community 393 - "Settings/SettingsTestSupport.cs"
Cohesion: 0.25
Nodes (4): Folio.Core.Tests.Settings, JsonNode, JsonObject, SettingsSchemaTestAccess

### Community 394 - ".Log"
Cohesion: 0.24
Nodes (6): EventId, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 396 - "0375. Folio's reads can make another program's atomic save fail; keep them short and rare"
Cohesion: 0.25
Nodes (7): 0375. Folio's reads can make another program's atomic save fail; keep them short and rare, Alternatives considered, Consequences, Context, Decision, Measurements, References

### Community 397 - "syntaxMark.ts"
Cohesion: 0.19
Nodes (11): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+3 more)

### Community 398 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 399 - ".DisposeAsync"
Cohesion: 0.22
Nodes (6): ValueTask, ValueTask, ValueTask, ValueTask, ValueTask, ValueTask

### Community 400 - "IUiDispatcher"
Cohesion: 0.11
Nodes (11): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+3 more)

### Community 401 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

### Community 402 - "0343. Per-document change state machine: pure, effects out, five notice kinds"
Cohesion: 0.40
Nodes (4): 0343. Per-document change state machine: pure, effects out, five notice kinds, Consequences, Context, Decision

### Community 403 - "BridgeEnums.g.cs"
Cohesion: 0.06
Nodes (37): JsonConverter, JsonSerializerOptions, Type, ChangeOrigin, ChangeOriginJsonConverter, ChangeOriginWire, DiffKind, DiffKindJsonConverter (+29 more)

### Community 404 - "scripts"
Cohesion: 0.22
Nodes (9): scripts, build, ci, gen:bridge, lint, test, test:e2e, test:e2e:update (+1 more)

### Community 405 - "TinyHttpServer"
Cohesion: 0.29
Nodes (5): TcpListener, CancellationTokenSource, Func, int, TinyHttpServer

### Community 406 - "EditorViewState"
Cohesion: 0.22
Nodes (7): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates, Fact

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 409 - "UiThreadMailbox"
Cohesion: 0.08
Nodes (15): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, ConcurrentQueue, Dispatcher (+7 more)

### Community 410 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 411 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 412 - ".ShellRenderedAsync"
Cohesion: 0.46
Nodes (4): CancellationToken, Task, Window, RenderWait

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
Cohesion: 0.34
Nodes (5): Fact, Func, List, string, FolderWatchTests

### Community 419 - "syntaxMathText.ts"
Cohesion: 0.29
Nodes (10): eventAt(), mathTextConstruct, resolveMathText(), tokenizeMathText(), between(), data(), sequenceClose(), sequenceOpen() (+2 more)

### Community 420 - ".LoadAsync"
Cohesion: 0.11
Nodes (18): ReadOnlySpan, Task, Dictionary, Fact, JsonElement, Lazy, MemberData, Task (+10 more)

### Community 421 - "0348. One change monitor per app; tabs watch through ExternalChangeService"
Cohesion: 0.40
Nodes (4): 0348. One change monitor per app; tabs watch through ExternalChangeService, Consequences, Context, Decision

### Community 422 - "0072. Shell UI tests never send real input to the foreground window"
Cohesion: 0.40
Nodes (4): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet"
Cohesion: 0.33
Nodes (5): 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet, Consequences, Context, Decision, Revisit

### Community 425 - "previewCsv.test.ts"
Cohesion: 0.10
Nodes (11): columnLabel(), TableBackend, TableResponse, createTableWorkerBackend(), ADR-0252, Waiter, formatCount(), TableView (+3 more)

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

### Community 434 - "WpfUiThread"
Cohesion: 0.25
Nodes (5): Dispatcher, Func, Task, Thread, WpfUiThread

### Community 435 - ".Apply"
Cohesion: 0.43
Nodes (3): UTF8Encoding, SnapFiles, SnapStep

### Community 436 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 437 - ".CaptureComposed"
Cohesion: 0.33
Nodes (5): Image, BitmapSource, List, Surface, Window

### Community 438 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.40
Nodes (4): MouseButton, Fact, UIElement, DocumentTabControlTests

### Community 439 - "IExternalLauncher"
Cohesion: 0.19
Nodes (7): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher

### Community 440 - "App"
Cohesion: 0.29
Nodes (4): Application, ILogger, string, App

### Community 441 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 442 - "IpcException"
Cohesion: 0.39
Nodes (7): AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException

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
Cohesion: 0.06
Nodes (45): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, ContentPolicyTests, Func (+37 more)

### Community 449 - "0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge"
Cohesion: 0.40
Nodes (4): 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge, Consequences, Context, Decision

### Community 450 - "0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network"
Cohesion: 0.40
Nodes (4): 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network, Consequences, Context, Decision

### Community 451 - "0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does"
Cohesion: 0.40
Nodes (4): 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does, Consequences, Context, Decision

### Community 452 - "0274. The `--folio-md-*` variables are the contract between preview stylesheets"
Cohesion: 0.40
Nodes (4): 0274. The `--folio-md-*` variables are the contract between preview stylesheets, Consequences, Context, Decision

### Community 453 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 454 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 455 - "0331. Maps: static, inline data only, properties as plain text, checked input with limits"
Cohesion: 0.40
Nodes (4): 0331. Maps: static, inline data only, properties as plain text, checked input with limits, Consequences, Context, Decision

### Community 456 - "FolioLogOptions"
Cohesion: 0.33
Nodes (5): Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions

### Community 457 - "PathPolicy"
Cohesion: 0.24
Nodes (4): PathPolicy, StringComparer, InlineData, Theory

### Community 458 - "0333. Map chunk: topojson-client, lazy loading and the license closure"
Cohesion: 0.40
Nodes (4): 0333. Map chunk: topojson-client, lazy loading and the license closure, Consequences, Context, Decision

### Community 460 - "IDialogService"
Cohesion: 0.26
Nodes (6): CancellationToken, IReadOnlyList, Task, IReadOnlyList, Task, IDialogService

### Community 461 - "0132. Every save first flushes the page and checks the LF hash"
Cohesion: 0.50
Nodes (3): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision

### Community 462 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 463 - "0282. When a task checkbox is clickable, and how it behaves"
Cohesion: 0.50
Nodes (3): 0282. When a task checkbox is clickable, and how it behaves, Consequence, Decision

### Community 465 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 466 - "DocumentChangeStateMachineTests"
Cohesion: 0.14
Nodes (9): Fact, FakeTimeProvider, IEnumerable, IReadOnlyList, List, string, TimeSpan, DocumentChangeStateMachineTests (+1 more)

### Community 467 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 469 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 470 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 471 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 474 - "WpfUiDispatcher"
Cohesion: 0.33
Nodes (3): Action, Task, WpfUiDispatcher

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

### Community 488 - "0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`"
Cohesion: 0.40
Nodes (4): 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`, Consequences, Context, Decision

### Community 493 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

### Community 494 - "0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change"
Cohesion: 0.40
Nodes (4): 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change, Consequences, Context, Decision

### Community 495 - "0320. Render-complete waits for the images of the render"
Cohesion: 0.40
Nodes (4): 0320. Render-complete waits for the images of the render, Consequences, Context, Decision

### Community 496 - "0321. Playwright snapshot tests over the fixtures"
Cohesion: 0.40
Nodes (4): 0321. Playwright snapshot tests over the fixtures, Consequences, Context, Decision

### Community 497 - "0322. Snapshot baselines are compared in CI with a tolerance"
Cohesion: 0.40
Nodes (4): 0322. Snapshot baselines are compared in CI with a tolerance, Consequences, Context, Decision

### Community 498 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 501 - "0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits"
Cohesion: 0.40
Nodes (4): 0344. A reload is a line diff from the buffer to the disk text, sent as one doc.applyEdits, Consequences, Context, Decision

### Community 502 - "0345. Automatic reloads: at most one per 250 ms per document, the newest content wins"
Cohesion: 0.40
Nodes (4): 0345. Automatic reloads: at most one per 250 ms per document, the newest content wins, Consequences, Context, Decision

### Community 503 - "JsonSerializerContext"
Cohesion: 0.40
Nodes (4): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, SnapJsonContext

### Community 504 - "IEditorPageLink"
Cohesion: 0.60
Nodes (3): CancellationToken, Task, IEditorPageLink

### Community 505 - "0253. Table view: scroll sync by source line, off while sorted"
Cohesion: 0.50
Nodes (3): 0253. Table view: scroll sync by source line, off while sorted, Decision, Verification

### Community 506 - "Folio.Core.Session"
Cohesion: 0.13
Nodes (5): Folio.Core.Tests.Session, Folio.ViewModels.Session, Folio.Core.Session, Folio.App.Wpf.Interop, OpenStatus

### Community 507 - "tasks.node.test.ts"
Cohesion: 0.50
Nodes (4): Box, boxes(), markers(), ADR-0280

### Community 510 - "0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes"
Cohesion: 0.50
Nodes (3): 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes, Consequences, Decision

### Community 512 - "0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted"
Cohesion: 0.50
Nodes (3): 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted, Decision, Tests

### Community 516 - ".ToDocumentEdits"
Cohesion: 0.13
Nodes (8): IReadOnlyList, BridgeTextEdits, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, Column, Line, LfText

### Community 518 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 519 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 521 - "0324. The host confirms the page's render state before a capture"
Cohesion: 0.40
Nodes (4): 0324. The host confirms the page's render state before a capture, Consequences, Context, Decision

### Community 523 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 524 - "0342. Polling fallback and poll-only network and WSL paths"
Cohesion: 0.33
Nodes (5): 0342. Polling fallback and poll-only network and WSL paths, Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep, Consequences, Context, Decision

### Community 526 - "0360. The change banner and the tab marker"
Cohesion: 0.40
Nodes (4): 0360. The change banner and the tab marker, Consequences, Context, Decision

### Community 527 - "0370. CSV/TSV table: rows changed by a reload are highlighted by source line"
Cohesion: 0.40
Nodes (4): 0370. CSV/TSV table: rows changed by a reload are highlighted by source line, Consequences, Context, Decision

### Community 529 - "0133. One build id, stamped into Folio.exe and the editor bundle"
Cohesion: 0.50
Nodes (3): 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision

### Community 530 - "0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted"
Cohesion: 0.25
Nodes (6): 0304. Charts: license closure and the d3-delaunay stub, Decision, 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted, Consequences, Context, Decision

### Community 532 - "0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet"
Cohesion: 0.33
Nodes (5): 0350. Diff view bridge: `diff.open`, `diff.close`, `diff.state`; the host API is not wired yet, Alternatives considered, Consequences, Context, Decision

### Community 533 - "0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes"
Cohesion: 0.33
Nodes (5): 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes, Alternatives considered, Consequences, Context, Decision

### Community 536 - "Folio.Core.Logging"
Cohesion: 0.22
Nodes (3): Folio.Core.Tests.Logging, Folio.Core.Logging, LogPrivacy

### Community 538 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 539 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 542 - "0340. File change monitor: watcher, coalescer, probe, events"
Cohesion: 0.33
Nodes (5): 0340. File change monitor: watcher, coalescer, probe, events, Amendment 2026-12-10 (folio-53e): a read can make another program's atomic save fail, Consequences, Context, Decision

### Community 543 - "0341. Self-save suppression: registration before the write, no time window after it"
Cohesion: 0.40
Nodes (4): 0341. Self-save suppression: registration before the write, no time window after it, Consequences, Context, Decision

### Community 546 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 547 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 548 - "0323. Snapshots neutralize charts with relative data (temporary)"
Cohesion: 0.50
Nodes (3): 0323. Snapshots neutralize charts with relative data (temporary), Context, Decision

## Knowledge Gaps
- **2148 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+2143 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **40 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `IUiDispatcher`, `AutosaveStatusViewModel`, `AppViewModel`, `EditorHostService`, `TabDragTests`, `PasteImageTests`, `MainWindow`, `SessionCoordinator`, `IDialogService`, `.CreateRestored`, `BridgeSession`, `.ApplyEdits`, `Folio.ViewModels.Shell`, `.OpenDocumentAsync`, `SessionStore`, `DocumentTabControl`, `EncodingAndLineEndingTests`, `BannerScene`, `TabEditorTests`, `.SaveAsync`, `.NewDocument`, `ExternalChangeViewModel`, `.Run`, `TextDocument`, `Folio.Core.Documents`, `IEditorPageLink`, `DocumentEncoding`?**
  _High betweenness centrality (0.026) - this node is a cross-community bridge._
- **Why does `TextDocument` connect `TextDocument` to `.SeedAsync`, `Pipeline`, `.RunUntilAsync`, `TestWorkspace`, `BridgeSessionReloadTests`, `.ComputeEdits`, `.RestoreAsync`, `SessionCoordinator`, `.CreateRestored`, `BridgeSession`, `DocumentChangeStateMachineTests`, `.ApplyEdits`, `Folio.ViewModels.Shell`, `SessionStore`, `EncodingAndLineEndingCommandTests`, `.Create`, `DocumentCodecTests`, `TabEditorTests`, `.ApplyEdits`, `DocumentTabViewModel`, `.SaveAsync`, `IEditorPageLink`, `SessionCoordinatorTests`, `SessionTypes.cs`, `DocumentEncoding`?**
  _High betweenness centrality (0.024) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `DiffCloseReason`, `.ToDocumentEdits`, `Folio.Core.Bridge.Protocol`, `BridgeSessionCustomCssTests`, `LinkOpenOutcome`, `IUiDispatcher`, `EditorViewState`, `BridgeSessionContentTests`, `EditorHostService`, `EditorHostContext`, `BridgeSessionReloadTests`, `.RunAsync`, `PasteImageTests`, `BridgeEndpoint`, `EditorWebView`, `IDisposable`, `IDialogService`, `BridgeSessionDiffTests`, `BridgeRecords.g.cs`, `CommandRegistry`, `TextDocument`, `IEditorPageLink`?**
  _High betweenness centrality (0.021) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _2148 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07419712070874862 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
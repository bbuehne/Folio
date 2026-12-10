# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 716 files · ~510,047 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 9749 nodes · 22010 edges · 489 communities (445 shown, 44 thin omitted)
- Extraction: 91% EXTRACTED · 9% INFERRED · 0% AMBIGUOUS · INFERRED: 2055 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `f43714d6`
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
- WindowManager
- BridgeSessionTests
- EditorHostService
- CurrentUserPipeTests
- monacoAdapter.ts
- .NewIdentity
- CommandLineParserTests
- WindowViewModel
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- EditorWebView
- client.ts
- .RestoreAsync
- SessionCoordinator
- .SaveNew
- protocol.ts
- client.test.ts
- RollingFileLoggerProvider
- editing.ts
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeSession
- csv/table.ts
- Folio.Core.Paths
- Folio.Core.Documents
- SettingsSchema
- index.ts
- .StartAsync
- .OpenDocumentAsync
- SessionStore
- AutomationEndpoint
- AppPaths
- TextDocument
- DocumentTabControl
- Folio.Core.Bridge.Protocol
- .Write
- properties
- StoreRecorder
- DocumentCodecTests
- .Find
- SettingsViewModel
- Window
- FakeShell
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- vega.test.ts
- DocumentDataFilesTests
- DocumentFileTests
- .NewDocument
- AutosaveTests
- main.ts
- BridgeMessages
- docId
- .Run
- CommandPaletteWindow
- Folio.Core.Preview
- definitions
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
- Folio.App.Wpf.WebHost
- UiThreadMonitor
- IDisposable
- NativeMethods
- properties
- BridgeContractTests
- AutosaveStatusTests
- .Resolve
- RequestBlocker
- harness.ts
- JumpListService
- BackgroundPrimaryLaunchTests
- SessionJson
- AutosaveService
- decisions/README.md
- SettingsStore
- properties
- .LoadAsync
- .Update
- pageHost.test.ts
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
- SessionRestoreTests
- AppWebEnvironment
- grammars.ts
- UserStyleStoreTests
- SnapManifest.cs
- IAutomationSurface
- EditorKeyboardTests
- LivePreview
- previewCsv.test.ts
- .CaptureFrame
- TabDragTests
- .ReadFrameAsync
- .StartWatching
- Window
- SpareWebViewMeasurementTests
- AutomationHost
- WebViewHostWindow
- properties
- BridgeTestPage
- AutosaveStatusViewModel
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- TransferRef
- SuspensionTests
- ThreadCpuClock
- BridgeSessionContentTests
- AppPagePolicyTests
- EditorHostContext
- PasteImageTests
- GcPauseRecorder
- FolioApp
- MainWindow
- Folio.App.Wpf.Interop
- BackgroundPrimaryProcess
- ForwardedShortcut
- .Post
- preview.ts
- mermaidPolicy.ts
- AutomationCaptureTests
- RecordingLoggerFactory
- asyncBlocks.ts
- TextRange
- DialogService
- .Parse
- CommandPaletteViewModel
- InstanceServer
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
- IClipboard
- .MakeNonActivating
- patch.ts
- IpcException
- DocFlushResult
- version
- .IsAppOrigin
- required
- SnapManifestTests
- Folio.UiTests
- FolioCommand
- urlPolicy.ts
- RegionAutomationPeer
- FakeWindowManager
- Selection
- TextEdit
- ShellActivation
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
- .RequestAsync
- Window
- FakeClock
- TabInsertionAdorner
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- .CaptureComposed
- .TearOffPlacement
- .ReadTextAsync
- .Only_the_selected_tab_shows_the_accent_bar
- BridgeEndpointOptions
- .Normalize
- CommandPaletteFilter
- .Run
- .Clicking_the_line_ending_status_item_converts_to_LF_marks_the_tab_unsaved_and_Save_writes_the_exact_bytes
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- RemoteDataFetcher
- LargeDocumentTests
- .HostFor
- AutomationProtocol
- properties
- viewLayout.ts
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
- .ParseArgs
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
- FolioSettings
- LaunchOptions
- .SeedAsync
- WpfUiThread
- TempDirectory
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- NavigationGuard
- 0200. LaTeX is out of the initial release
- required
- ContentPolicy
- DocumentFolderFilesTests
- InstanceClient
- Folio.Snap
- blockPolicy.ts
- TabHost
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- Settings/SettingsTestSupport.cs
- .Log
- EditorHostOptions
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- ErrorSource
- .Format
- .Build
- NativeStack
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- LinkOpenOutcome
- tokenizeAbbrDefinition
- mermaid.ts
- Folio.UiTests
- RenderResponse
- InstanceIdentityTests
- ValueTask
- EolKind
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- ThemeService
- EditorHarness
- UserCssLayer
- FolioLogOptions
- ModeToggleButton
- BridgeRecords.g.cs
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- TableView
- CommandRegistry
- TabDragDecision
- PlacementRect
- sort.ts
- package.json
- FolioLogging
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- TestUiThread
- .Resolve
- .WaitForElement
- IAutomationHandler
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- ShellTests
- 0217. Bidirectional scroll sync and preview scroll preservation
- record-mermaid.ts
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0216. Interim preview link and image policy until sanitization and remote content land
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0221. Line-ending conversion and the page's model EOL
- BridgeSessionCustomCssTests
- .CreateKeyBindings
- .StartAsync
- PreviewContentPolicy
- DocumentTabViewModel.EditorActions.cs
- Gesture
- .Fails
- BridgeEnums.g.cs
- .ShellRenderedAsync
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- .DisposeAsync
- mermaid.test.ts
- .Map
- .render
- mdast-util-from-markdown
- scripts
- TinyHttpServer
- Fixture
- 0290. Mermaid runs on the page, loaded lazily, one diagram at a time
- Parsers
- UiThreadMailbox
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- ThemeCustomCssPayload
- Kind
- Folio.App.Wpf.Services
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- IpcProtocol
- LfText
- TabEditor
- Surface
- .CheckWebMessage
- StatusEncodingButton
- 0072. Shell UI tests never send real input to the foreground window
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- enum
- Lru
- DocumentObserver
- github-slugger
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- 0182. Prune the recent list after first paint, on the thread pool
- 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)
- AppPagePolicy
- micromark-util-resolve-all
- 0235. Content policy bridge messages and the page's typed `request()`
- 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1
- 0283. Task toggle tests: what is covered where
- csv/README.md
- 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`
- 0292. What a document may configure in Mermaid
- .HashPath_is_stable_case_and_separator_insensitive_and_hides_the_path
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`
- FolderNotice
- 0245. Minimal page-to-host request helper
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out
- MainMenu
- Shell
- 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only
- hast-util-from-html
- hast-util-sanitize
- OpenRecentMenu
- mdast-util-definition-list
- micromark-extension-definition-list
- shiki
- 0133. One build id, stamped into Folio.exe and the editor bundle
- unist-util-visit
- 0281. A task toggle is one Monaco edit, verified against the buffer
- mermaidElk.ts
- mermaidKatex.ts
- hast-util-raw
- mdast-util-math
- micromark-extension-math
- micromark-util-classify-character
- monaco-editor
- property-information
- remark-parse
- mermaid
- unified
- vega-interpreter
- vega-lite
- vfile

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 102 edges
2. `TextDocument` - 82 edges
3. `EditorWebView` - 81 edges
4. `BridgeSession` - 72 edges
5. `WindowViewModel` - 67 edges
6. `LivePreview` - 67 edges
7. `AppViewModel` - 66 edges
8. `BridgeEndpoint` - 65 edges
9. `BridgeEndpointTests` - 51 edges
10. `RecentStore` - 50 edges

## Surprising Connections (you probably didn't know these)
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `FakeSurface` --implements--> `IAutomationSurface`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/AutomationCaptureTests.cs → src/Folio.App.Wpf/Automation/AutomationSurfaces.cs
- `TabDragTests` --references--> `TabStripTarget`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs
- `TestEnvironment` --references--> `AppWebEnvironment`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/Infrastructure/WebHostHarness.cs → src/Folio.App.Wpf/WebHost/AppWebEnvironment.cs
- `Fixture` --references--> `EditorKeyboard`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/EditorKeyboardTests.cs → src/Folio.App.Wpf/WebHost/EditorKeyboard.cs

## Import Cycles
- None detected.

## Communities (489 total, 44 thin omitted)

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
Cohesion: 0.17
Nodes (9): ExitCode, ImageStats, StdErr, StdOut, Fact, string, TimeSpan, ImageStats (+1 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 5 - "Folio.Core.csproj"
Cohesion: 0.06
Nodes (34): CommunityToolkit.Mvvm, FlaUI.Core, FlaUI.UIA3, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions, net10.0-windows, Microsoft.Web.WebView2, Microsoft.NET.Sdk (+26 more)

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
Cohesion: 0.13
Nodes (14): Blockers, Built, Built, Decisions, Decisions (ADR links, owner decisions), Deferred, Deferred (each item: what, why, Beads id), Gate M0 results (2026-12-09) (+6 more)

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
Cohesion: 0.13
Nodes (20): ADR-0123, ForwardedShortcut, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike (+12 more)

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
Cohesion: 0.11
Nodes (9): ADR-0304, OutputChunk, ADR-0121, ADR-0133, ADR-0213, ADR-0263, ADR-0264, ADR-0295 (+1 more)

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
Cohesion: 0.29
Nodes (6): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Consequences, Context, Decision, References

### Community 58 - "WindowManager"
Cohesion: 0.10
Nodes (11): Dispatcher, Dictionary, EditorHostService, MainWindow, Point, Size, Task, Window (+3 more)

### Community 59 - "BridgeSessionTests"
Cohesion: 0.21
Nodes (9): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+1 more)

### Community 60 - "EditorHostService"
Cohesion: 0.06
Nodes (29): Adopted, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken, Dictionary (+21 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.07
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.04
Nodes (35): ADR-0124, MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange (+27 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.07
Nodes (37): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, string, InstanceIdentity, Func, int (+29 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.14
Nodes (3): Fact, string, CommandLineParserTests

### Community 65 - "WindowViewModel"
Cohesion: 0.04
Nodes (40): Placement, CancellationToken, IReadOnlyCollection, IReadOnlyList, Task, Size, ITabDropShell, WindowPlacement (+32 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.06
Nodes (37): PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel, ConcurrentDictionary (+29 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.13
Nodes (17): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+9 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.07
Nodes (27): CoreWebView2Controller, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, Action, bool, CancellationToken, CancellationTokenSource (+19 more)

### Community 70 - "client.ts"
Cohesion: 0.05
Nodes (57): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+49 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.18
Nodes (13): Buffer, Session, SessionWriteStep, CancellationToken, Fact, InlineData, Task, Theory (+5 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.07
Nodes (23): Document, Problem, RecoveredBuffer, CancellationToken, Task, ISessionPersistence, AppViewModel, bool (+15 more)

### Community 73 - ".SaveNew"
Cohesion: 0.05
Nodes (39): ByHandleFileInformation, ICollection, IOException, CancellationToken, Exception, FileStream, int, List (+31 more)

### Community 74 - "protocol.ts"
Cohesion: 0.03
Nodes (88): ADR-0024, ADR-0122, ADR-0244, fromMonacoChanges(), ApplyEditsReason, ChangeOrigin, ClipboardPasteImagePayload, ClipboardPasteImageResult (+80 more)

### Community 75 - "client.test.ts"
Cohesion: 0.05
Nodes (50): DiagnosticLevel, TransferChunk, TransferRef, isHigh(), isLow(), LfHash, lfSha256(), normalizeToLf() (+42 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.12
Nodes (14): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, FileStream, int (+6 more)

### Community 77 - "editing.ts"
Cohesion: 0.06
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.17
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.16
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): byte, DocumentTabViewModel, Fact, Task, TaskCompletionSource, DocumentTabViewModelTests, HeldSave

### Community 81 - "BridgeSession"
Cohesion: 0.07
Nodes (19): EditorActionEventArgs, TabRenderState, Action, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel, EventArgs (+11 more)

### Community 82 - "csv/table.ts"
Cohesion: 0.08
Nodes (30): RFC-4180, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited(), ParsedTable, ParseOptions, parseWith() (+22 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.08
Nodes (13): Folio.Core.Tests.Ipc, Folio.Core.Tests.Snap, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Paths, Folio.Core.Tests.Logging, Folio.Core.Logging, Folio.Core.CommandLine (+5 more)

### Community 84 - "Folio.Core.Documents"
Cohesion: 0.08
Nodes (18): Folio.Core.Tests.Session, Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Session, Folio.ViewModels.Autosave, Folio.Core.Tests.Documents, Folio.ViewModels.Shell (+10 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.10
Nodes (17): JsonDocumentOptions, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode, JsonObject, List (+9 more)

### Community 86 - "index.ts"
Cohesion: 0.05
Nodes (67): ADR-0210, hastToHtml(), parse(), ParseResult, renderToHtml(), serialize(), ADR-0030, AbbrDefinition (+59 more)

### Community 87 - ".StartAsync"
Cohesion: 0.12
Nodes (21): Fact, string, Task, ContentPolicyTests, Func, Task, TimeSpan, Action (+13 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.16
Nodes (7): CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.04
Nodes (58): FileShare, SharedFile, IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken (+50 more)

### Community 90 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (27): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, JsonElement (+19 more)

### Community 91 - "AppPaths"
Cohesion: 0.09
Nodes (16): FakeAutomation, IAsyncLifetime, Func, string, AutomationLaunchPolicy, string, AppPaths, ConcurrentQueue (+8 more)

### Community 92 - "TextDocument"
Cohesion: 0.06
Nodes (26): Encoder, IncrementalHash, DiskState, ReadOnlyReason, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle (+18 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.13
Nodes (10): DependencyProperty, MouseEventArgs, bool, DependencyObject, double, ICommand, KeyEventArgs, MouseButtonEventArgs (+2 more)

### Community 94 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.12
Nodes (16): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Settings, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long (+8 more)

### Community 95 - ".Write"
Cohesion: 0.15
Nodes (9): Id, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests (+1 more)

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "StoreRecorder"
Cohesion: 0.10
Nodes (15): Action, Exception, IReadOnlyList, TimeSpan, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs, SettingsStoreOptions, SettingsStoreStatistics (+7 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (7): ReadOnlyMemory, EncodedDocument, Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 99 - ".Find"
Cohesion: 0.32
Nodes (4): Fact, TimeSpan, Window, SettingsWindowTests

### Community 100 - "SettingsViewModel"
Cohesion: 0.12
Nodes (17): AsyncRelayCommand, IAsyncRelayCommand, NumericParse, bool, CultureInfo, Dictionary, double, Func (+9 more)

### Community 101 - "Window"
Cohesion: 0.05
Nodes (37): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+29 more)

### Community 102 - "FakeShell"
Cohesion: 0.15
Nodes (11): OpenTarget, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion, CancellationToken (+3 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (18): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+10 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.18
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+5 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.07
Nodes (24): Message, CancellationToken, IReadOnlyList, Task, Task, IReadOnlyList, Task, ChoiceOption (+16 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.09
Nodes (20): ReadOnlySpan, WordCounter, bool, CancellationToken, Exception, Func, int, IReadOnlyList (+12 more)

### Community 109 - "vega.test.ts"
Cohesion: 0.03
Nodes (89): ADR-0301, vegaBlocks, createDataReader(), DataReader, ChartBackend, elementsNamed(), prefixIds(), readCssTheme() (+81 more)

### Community 110 - "DocumentDataFilesTests"
Cohesion: 0.23
Nodes (7): Fact, FileShare, InlineData, string, Task, Theory, DocumentDataFilesTests

### Community 111 - "DocumentFileTests"
Cohesion: 0.15
Nodes (12): CancellationToken, int, SafeFileHandle, Task, DocumentFile, SaveResult, CancellationToken, Fact (+4 more)

### Community 112 - ".NewDocument"
Cohesion: 0.13
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.07
Nodes (29): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+21 more)

### Community 114 - "main.ts"
Cohesion: 0.05
Nodes (38): ADR-0281, PAGE_BUILD_ID, ADR-0133, initMonaco(), Monaco, ADR-0025, ADR-0121, TaskToggler (+30 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.05
Nodes (42): ContentPolicyPayload, DocApplyEditsPayload, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult, DocSavedPayload (+34 more)

### Community 116 - "docId"
Cohesion: 0.04
Nodes (52): blockErrors, docId, durationMs, seq, state, surface, description, $ref (+44 more)

### Community 117 - ".Run"
Cohesion: 0.07
Nodes (20): AutomationHost, DispatcherUnhandledExceptionEventArgs, Application, ILogger, string, App, bool, DispatcherTimer (+12 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Preview"
Cohesion: 0.16
Nodes (5): Folio.Core.Tests.IO, Folio.Core.Tests.Preview, Folio.Core.Preview, Folio.Core.IO, UserStyleStatus

### Community 120 - "definitions"
Cohesion: 0.05
Nodes (39): acceptHunk, crlf, dark, editor, eolChange, highContrast, host, lf (+31 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.11
Nodes (19): Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func (+11 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.19
Nodes (7): IReadOnlyList, CancellationToken, Fact, Guid, IReadOnlyList, Task, SessionCoordinatorTests

### Community 123 - ".Split"
Cohesion: 0.15
Nodes (15): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+7 more)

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
Cohesion: 0.13
Nodes (15): MonitorInfo, PointStruct, FrameworkElement, Rect, int, IReadOnlyList, LibraryImport, MarshalAs (+7 more)

### Community 128 - "CommandTests"
Cohesion: 0.16
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.21
Nodes (11): SnapShot, CancellationToken, Dictionary, Func, IEnumerable, IReadOnlyList, Process, Task (+3 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (31): dompurify, gemoji, hast-util-to-html, mdast-util-to-hast, mdast-util-to-markdown, mdast-util-to-string, micromark-util-character, micromark-util-chunked (+23 more)

### Community 131 - "Task"
Cohesion: 0.19
Nodes (13): AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, Exception, int (+5 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.15
Nodes (13): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+5 more)

### Community 133 - "Folio.App.Wpf.WebHost"
Cohesion: 0.11
Nodes (7): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure, CloseGuard

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.10
Nodes (12): IDisposable, Fact, Task, EditorWebViewTests, TestEnvironment, Fact, int, Task (+4 more)

### Community 136 - "NativeMethods"
Cohesion: 0.13
Nodes (11): NativePoint, CancellationTokenSource, ConsoleCancel, int, LibraryImport, long, MarshalAs, nint (+3 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.11
Nodes (10): int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - "AutosaveStatusTests"
Cohesion: 0.20
Nodes (10): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests (+2 more)

### Community 140 - ".Resolve"
Cohesion: 0.15
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 141 - "RequestBlocker"
Cohesion: 0.15
Nodes (11): CoreWebView2Settings, CoreWebView2WebResourceRequestedEventArgs, Action, bool, CoreWebView2, CoreWebView2Environment, Func, string (+3 more)

### Community 142 - "harness.ts"
Cohesion: 0.02
Nodes (66): ADR-0017, ADR-0090, HelloResult, LinkOpenPayload, FIXTURES, open(), ADR-0260, ADR-0264 (+58 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.20
Nodes (7): KeyValuePair, IEnumerable, IReadOnlyCollection, IReadOnlyList, BackgroundPrimaryLaunch, Fact, BackgroundPrimaryLaunchTests

### Community 145 - "SessionJson"
Cohesion: 0.16
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+1 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.03
Nodes (57): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision, 0222. Status bar: word count, render status and clickable items, Amendment (folio-7aq.14 merge, 2026-12-10), Decision, 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences (+49 more)

### Community 148 - "SettingsStore"
Cohesion: 0.11
Nodes (17): FileRead, ParseResult, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList (+9 more)

### Community 149 - "properties"
Cohesion: 0.05
Nodes (42): baseVersion, changes, edits, highlight, keepScroll, origin, reason, $ref (+34 more)

### Community 150 - ".LoadAsync"
Cohesion: 0.09
Nodes (19): DocumentEncodingException, EncodingFitReport, UnrepresentableCharacter, Task, CancellationToken, Fact, InlineData, Task (+11 more)

### Community 151 - ".Update"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "pageHost.test.ts"
Cohesion: 0.09
Nodes (17): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+9 more)

### Community 153 - ".FetchTextAsync"
Cohesion: 0.20
Nodes (8): IPAddress, Task, Uri, Fact, InlineData, Task, Theory, RemoteDataFetcherTests

### Community 154 - "properties"
Cohesion: 0.07
Nodes (34): type, properties, properties, properties, description, $ref, type, $ref (+26 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.13
Nodes (14): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragTracker (+6 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (21): Competitors, ReadyThreads, Stall, State, bool, byte, Dictionary, DllImport (+13 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.19
Nodes (8): Process, CancellationToken, Fact, Process, Task, TimeSpan, WaitingLaunch, WaitLaunchTests

### Community 160 - "UiLatencyProbe"
Cohesion: 0.10
Nodes (15): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+7 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "highlight.ts"
Cohesion: 0.03
Nodes (7): ADR-0265, ALIASES, HIGHLIGHT_MAX_LINE, LANGUAGES, Loader, THEMES, ADR-0264

### Community 163 - "SessionRestoreTests"
Cohesion: 0.20
Nodes (9): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, Seed (+1 more)

### Community 164 - "AppWebEnvironment"
Cohesion: 0.10
Nodes (18): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+10 more)

### Community 165 - "grammars.ts"
Cohesion: 0.11
Nodes (18): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+10 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.09
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - "SnapManifest.cs"
Cohesion: 0.15
Nodes (15): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, GeneratedRegex, int, IReadOnlyList, Regex, SnapDefaultsSpec (+7 more)

### Community 168 - "IAutomationSurface"
Cohesion: 0.15
Nodes (12): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+4 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.27
Nodes (6): Fixture, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - "LivePreview"
Cohesion: 0.10
Nodes (11): ContentPolicy, connectHost(), PatchStats, exceedsUtf8Bytes(), formatBytes(), LivePreview, PreviewRenderInfo, interpolate() (+3 more)

### Community 171 - "previewCsv.test.ts"
Cohesion: 0.16
Nodes (8): TableBackend, TableRequest, TableResponse, createTableWorkerBackend(), ADR-0252, Waiter, ManualTableBackend, ADR-0230

### Community 172 - ".CaptureFrame"
Cohesion: 0.23
Nodes (9): int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint, NativeRect (+1 more)

### Community 173 - "TabDragTests"
Cohesion: 0.25
Nodes (3): Fact, Vector, TabDragTests

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - ".StartWatching"
Cohesion: 0.30
Nodes (6): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests

### Community 176 - "Window"
Cohesion: 0.09
Nodes (21): App.Theme, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Detail, Format.DisplayName, IsDirty, IsExternallyChanged (+13 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.11
Nodes (17): Count, Private, Sample, Task, ValueTask, Action, Dictionary, Fact (+9 more)

### Community 178 - "AutomationHost"
Cohesion: 0.23
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "BridgeTestPage"
Cohesion: 0.14
Nodes (13): IAsyncDisposable, CancellationToken, ConcurrentDictionary, ConcurrentQueue, IReadOnlyList, JsonTypeInfo, List, long (+5 more)

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.16
Nodes (11): Detail, ObservableObject, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

### Community 183 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "SuspensionTests"
Cohesion: 0.22
Nodes (8): IReadOnlyList, List, object, EventLog, Fact, Task, TimeSpan, SuspensionTests

### Community 186 - "ThreadCpuClock"
Cohesion: 0.29
Nodes (5): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.16
Nodes (13): RecordingLauncher, RecordingOpener, RecordingTarget, DocumentTabViewModel, Fact, FakeDialogs, From, List (+5 more)

### Community 188 - "AppPagePolicyTests"
Cohesion: 0.23
Nodes (5): Uri, Fact, InlineData, Theory, AppPagePolicyTests

### Community 189 - "EditorHostContext"
Cohesion: 0.14
Nodes (11): EditorSettings, HelloResult, ThemeInfo, bool, double, int, object, string (+3 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): FakeClipboard, byte, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.10
Nodes (14): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+6 more)

### Community 192 - "FolioApp"
Cohesion: 0.10
Nodes (14): ControlType, Fact, AutomationElement, int, MenuItem, string, StringBuilder, TimeSpan (+6 more)

### Community 193 - "MainWindow"
Cohesion: 0.10
Nodes (11): CancelEventArgs, bool, Button, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task (+3 more)

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+4 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - ".Post"
Cohesion: 0.09
Nodes (16): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+8 more)

### Community 198 - "preview.ts"
Cohesion: 0.08
Nodes (29): RenderCompletedPayload, TaskToggleOutcome, TaskToggleRequest, DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, EMPTY_TABLE, InFlight, PreviewDocument (+21 more)

### Community 199 - "mermaidPolicy.ts"
Cohesion: 0.05
Nodes (54): scopedStyleText(), Check, COLOR_PROPERTIES, css(), cssBlocks(), DIAGRAM_ID, filterValue(), FONT_PROPERTIES (+46 more)

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.16
Nodes (11): Color, Int32Rect, NativeRect, BitmapSource, CancellationToken, Fact, FrameworkElement, NativeRect (+3 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "asyncBlocks.ts"
Cohesion: 0.06
Nodes (35): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+27 more)

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "DialogService"
Cohesion: 0.20
Nodes (8): IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService, Window

### Community 205 - ".Parse"
Cohesion: 0.16
Nodes (8): InlineValue, Name, char, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.17
Nodes (8): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory, FakePalettePresenter

### Community 207 - "InstanceServer"
Cohesion: 0.17
Nodes (12): Action, CancellationTokenSource, ConcurrentDictionary, Exception, int, NamedPipeServerStream, OpenRequestHandler, string (+4 more)

### Community 208 - ".CreateRestored"
Cohesion: 0.16
Nodes (11): FrozenDictionary, IReadOnlyList, FormatInfo, ViewMode, Guid, FileTypeFilter, InlineData, Theory (+3 more)

### Community 209 - "EditorHelpersTests"
Cohesion: 0.10
Nodes (11): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, string, EditorViewStates, Fact (+3 more)

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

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

### Community 217 - "RecentStoreOptions"
Cohesion: 0.18
Nodes (9): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentChangedEventArgs, RecentDiagnosticCode (+1 more)

### Community 218 - "IClipboard"
Cohesion: 0.19
Nodes (7): byte, string, Task, WpfClipboard, Task, ClipboardImage, IClipboard

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 220 - "patch.ts"
Cohesion: 0.05
Nodes (68): ADR-0231, ADR-0302, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue() (+60 more)

### Community 221 - "IpcException"
Cohesion: 0.23
Nodes (11): Exception, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException (+3 more)

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "version"
Cohesion: 0.06
Nodes (39): altVersionId, content, displayName, languageId, newLineEol, readOnly, version, description (+31 more)

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - "SnapManifestTests"
Cohesion: 0.20
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 227 - "Folio.UiTests"
Cohesion: 0.09
Nodes (9): Folio.UiTests, EditorTests, LaunchSmokeTests, string, TaskListTests, Fact, GeneratedRegex, Regex (+1 more)

### Community 228 - "FolioCommand"
Cohesion: 0.16
Nodes (9): EventArgs, ICommand, DelegateCommand, CancellationToken, Exception, Func, Task, CommandFailedEventArgs (+1 more)

### Community 229 - "urlPolicy.ts"
Cohesion: 0.08
Nodes (36): DATA_EXTENSIONS, dataError(), DataRequest, DataUrlDecision, decideDataUrl(), isFolioHost(), shown(), ADR-0234 (+28 more)

### Community 230 - "RegionAutomationPeer"
Cohesion: 0.18
Nodes (6): AutomationControlType, AutomationPeer, Border, FrameworkElementAutomationPeer, Region, RegionAutomationPeer

### Community 231 - "FakeWindowManager"
Cohesion: 0.27
Nodes (7): DocumentTabViewModel, From, List, Tab, WindowViewModel, FakeWindowManager, To

### Community 232 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 233 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 234 - "ShellActivation"
Cohesion: 0.25
Nodes (4): CommandPaletteWindowPresenter, Window, ShellActivation, SettingsWindowPresenter

### Community 235 - "asyncBlocksPage.test.ts"
Cohesion: 0.06
Nodes (27): ADR-0266, AsyncBlockHost, AsyncBlockHostOptions, BLOCK_STATE_ATTRIBUTE, BlockRun, BlockRunResult, DEFAULT_BLOCK_TIMEOUT_MS, message() (+19 more)

### Community 236 - "processor.ts"
Cohesion: 0.05
Nodes (52): markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast(), SerializeOptions (+44 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "mermaidConfig.ts"
Cohesion: 0.10
Nodes (33): channels(), COLOR_KEYS, ColorKey, deepMerge(), DEFAULT_PALETTES, DOCUMENT_LAYOUTS, DOCUMENT_SECTIONS, filterDocumentConfig() (+25 more)

### Community 239 - ".Args"
Cohesion: 0.16
Nodes (16): Window, Fact, PreviewTests, AutomationElement, CancellationToken, Fact, string, Task (+8 more)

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
Cohesion: 0.36
Nodes (5): IValueConverter, CultureInfo, Type, EnumEqualsConverter, VisibleWhenConverter

### Community 245 - "SystemMemory"
Cohesion: 0.27
Nodes (7): MemoryStatusEx, LibraryImport, MarshalAs, uint, ulong, MemoryStatusEx, SystemMemory

### Community 246 - ".RequestAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient

### Community 247 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+7 more)

### Community 248 - "FakeClock"
Cohesion: 0.24
Nodes (7): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, TimeProvider, TimeZoneInfo

### Community 249 - "TabInsertionAdorner"
Cohesion: 0.22
Nodes (5): Adorner, DrawingContext, double, Rect, TabInsertionAdorner

### Community 250 - "0130. Tab editors: one panel per window, created on first show, capped at 8 live"
Cohesion: 0.22
Nodes (8): 0130. Tab editors: one panel per window, created on first show, capped at 8 live, Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread, Amendment 2026-12-10 (folio-72m.10, folio-72m.28), Amendment 2026-12-10 (folio-72m.27): the spare is built, Consequences and unverified points, Context, Decision, Measurements

### Community 251 - "0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client"
Cohesion: 0.22
Nodes (8): 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client, Alternatives considered, Amendment (2026-12-10, folio-72m.33): the started primary's token, Consequences, Context, Decision, Not verified, References

### Community 252 - ".CaptureComposed"
Cohesion: 0.18
Nodes (9): Image, BitmapSource, List, Surface, Window, BitmapSource, IReadOnlyList, CaptureOverlay (+1 more)

### Community 253 - ".TearOffPlacement"
Cohesion: 0.29
Nodes (5): Vector, TabDragCompletedEventArgs, Point, Vector, TabDropHandler

### Community 254 - ".ReadTextAsync"
Cohesion: 0.20
Nodes (9): CancellationToken, Dictionary, Encoding, IReadOnlyCollection, long, Stream, Task, DataReadResult (+1 more)

### Community 255 - ".Only_the_selected_tab_shows_the_accent_bar"
Cohesion: 0.22
Nodes (8): Chrome, Label, ResourceDictionary, SelectedBar, Fact, TabStyleTests, Border, TextBlock

### Community 256 - "BridgeEndpointOptions"
Cohesion: 0.12
Nodes (13): Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan, ValueTask, BridgeDiagnosticLevel, BridgeEndpointOptions (+5 more)

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - ".Run"
Cohesion: 0.13
Nodes (12): MouseButton, Fact, UIElement, DocumentTabControlTests, DependencyObject, Dictionary, Fact, string (+4 more)

### Community 260 - ".Clicking_the_line_ending_status_item_converts_to_LF_marks_the_tab_unsaved_and_Save_writes_the_exact_bytes"
Cohesion: 0.14
Nodes (9): CancellationToken, Fact, Task, Window, EncodingStatusTests, Fact, string, Task (+1 more)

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

### Community 269 - "LargeDocumentTests"
Cohesion: 0.18
Nodes (7): double, Fact, InlineData, int, Task, Theory, LargeDocumentTests

### Community 270 - ".HostFor"
Cohesion: 0.23
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 271 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - "viewLayout.ts"
Cohesion: 0.24
Nodes (8): clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170, ViewLayout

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

### Community 287 - ".ParseArgs"
Cohesion: 0.33
Nodes (6): IReadOnlyList, string, Task, TimeSpan, Program, SnapOptions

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
Cohesion: 0.04
Nodes (60): ADR-0216, attributeOf(), Block, blockKey(), convert(), cyrb53(), LightElement, LightNode (+52 more)

### Community 314 - "FolioSettings"
Cohesion: 0.33
Nodes (10): double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings, HtmlSettings (+2 more)

### Community 315 - "LaunchOptions"
Cohesion: 0.16
Nodes (10): bool, ConsoleOutput, CancellationToken, ILogger, Program, IReadOnlyList, LaunchOptions, ValueTask (+2 more)

### Community 316 - ".SeedAsync"
Cohesion: 0.29
Nodes (6): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder, SnapInput

### Community 317 - "WpfUiThread"
Cohesion: 0.25
Nodes (5): Dispatcher, Func, Task, Thread, WpfUiThread

### Community 318 - "TempDirectory"
Cohesion: 0.22
Nodes (3): Lazy, TempDirectory, TestFiles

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

### Community 323 - "NavigationGuard"
Cohesion: 0.16
Nodes (6): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard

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

### Community 328 - "InstanceClient"
Cohesion: 0.11
Nodes (23): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+15 more)

### Community 329 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 330 - "blockPolicy.ts"
Cohesion: 0.04
Nodes (53): BLOCK_KINDS, classAllowed(), CODE_PROPERTIES, codeDeclaration(), KATEX_CLASSES, MATH_COLOR_PROPERTIES, MATH_KEYWORD_PROPERTIES, MATH_LENGTH_PROPERTIES (+45 more)

### Community 331 - "TabHost"
Cohesion: 0.22
Nodes (10): CloseTab, Window.ActiveTab, Window.Tabs, Window.Tabs.Count, StatusBarHost, TabHost, ViewToolbar, VisibleWhen (+2 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "Settings/SettingsTestSupport.cs"
Cohesion: 0.25
Nodes (4): Folio.Core.Tests.Settings, JsonNode, JsonObject, SettingsSchemaTestAccess

### Community 334 - ".Log"
Cohesion: 0.22
Nodes (7): EventId, Exception, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 335 - "EditorHostOptions"
Cohesion: 0.32
Nodes (6): Func, int, string, TimeSpan, EditorHostOptions, ViewLabel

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

### Community 340 - "ErrorSource"
Cohesion: 0.39
Nodes (4): ErrorSource, ErrorSourceJsonConverter, ErrorSourceWire, ErrorReportPayload

### Community 341 - ".Format"
Cohesion: 0.31
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 342 - ".Build"
Cohesion: 0.22
Nodes (6): IEnumerable, StringBuilder, WindowsCommandLine, InlineData, List, Theory

### Community 343 - "NativeStack"
Cohesion: 0.21
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - "LinkOpenOutcome"
Cohesion: 0.39
Nodes (4): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, LinkOpenResult

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - "mermaid.ts"
Cohesion: 0.15
Nodes (12): Cached, MermaidBlocks, MermaidBlocksOptions, messageOf(), paletteAt(), ADR-0290, ADR-0293, widthOf() (+4 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.50
Nodes (3): Folio.UiTests, M1 feature to test map (folio-72m.13), Not covered here

### Community 349 - "RenderResponse"
Cohesion: 0.09
Nodes (15): AsyncBlockCounts, RenderBackend, RenderRequest, RenderResponse, queue, renderer, ADR-0213, ADR-0260 (+7 more)

### Community 350 - "InstanceIdentityTests"
Cohesion: 0.31
Nodes (3): Fact, string, InstanceIdentityTests

### Community 352 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "ThemeService"
Cohesion: 0.15
Nodes (10): bool, ILogger, string, ThemeService, ThemeMode, IThemeService, ThemeVariant, FixedTheme (+2 more)

### Community 357 - "EditorHarness"
Cohesion: 0.18
Nodes (12): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+4 more)

### Community 358 - "UserCssLayer"
Cohesion: 0.14
Nodes (5): ADR-0271, ADR-0272, UserCssLayer, FakeSheet, ThrowingSheet

### Community 359 - "FolioLogOptions"
Cohesion: 0.33
Nodes (5): Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions

### Community 360 - "ModeToggleButton"
Cohesion: 0.29
Nodes (4): EventArgs, ICommand, ModeToggleButton, ToggleButton

### Community 361 - "BridgeRecords.g.cs"
Cohesion: 0.08
Nodes (30): IReadOnlyList, BridgeTextEdits, IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentRequestRemotePayload (+22 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 364 - "CommandRegistry"
Cohesion: 0.16
Nodes (11): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+3 more)

### Community 365 - "TabDragDecision"
Cohesion: 0.21
Nodes (6): Control, DpiScale, Host, Point, TabDragDecision, Rect

### Community 366 - "PlacementRect"
Cohesion: 0.18
Nodes (7): IReadOnlyList, IReadOnlyList, IReadOnlyList, PlacementRect, IReadOnlyList, Fact, WindowPlacementTests

### Community 367 - "sort.ts"
Cohesion: 0.35
Nodes (10): createCollator(), isBlank(), isNumericColumn(), nextSort(), parseNumber(), SortDirection, sortedOrder(), ADR-0251 (+2 more)

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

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

### Community 377 - ".WaitForElement"
Cohesion: 0.37
Nodes (6): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func

### Community 378 - "IAutomationHandler"
Cohesion: 0.39
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - "ShellTests"
Cohesion: 0.24
Nodes (6): IReadOnlyList, ProcessResult, Bitmap, Fact, Window, ShellTests

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - "record-mermaid.ts"
Cohesion: 0.17
Nodes (9): config, DIST, outDir, RECORDED_ID, SAMPLES, ADR-0290, ADR-0291, TYPES (+1 more)

### Community 384 - "0215. `render.completed`, the page render state with a preview, and the preview size threshold"
Cohesion: 0.40
Nodes (4): 0215. `render.completed`, the page render state with a preview, and the preview size threshold, Consequences, Context, Decision

### Community 385 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 386 - "0216. Interim preview link and image policy until sanitization and remote content land"
Cohesion: 0.40
Nodes (4): 0216. Interim preview link and image policy until sanitization and remote content land, Context, Decision, The seam for folio-7aq.5

### Community 387 - "0220. Encoding commands: Reopen with Encoding and Save with Encoding"
Cohesion: 0.40
Nodes (4): 0220. Encoding commands: Reopen with Encoding and Save with Encoding, Consequences, Context, Decision

### Community 388 - "0221. Line-ending conversion and the page's model EOL"
Cohesion: 0.40
Nodes (4): 0221. Line-ending conversion and the page's model EOL, Consequences, Context, Decision

### Community 389 - "BridgeSessionCustomCssTests"
Cohesion: 0.40
Nodes (4): Fact, FakeDialogs, Task, BridgeSessionCustomCssTests

### Community 390 - ".CreateKeyBindings"
Cohesion: 0.10
Nodes (15): Folio.App.Wpf.Input, KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList (+7 more)

### Community 391 - ".StartAsync"
Cohesion: 0.45
Nodes (4): CancellationToken, Fact, Task, SingleInstanceTests

### Community 392 - "PreviewContentPolicy"
Cohesion: 0.12
Nodes (14): PageMessagesBefore, Policy, DocumentTabViewModel, Task, IContentPolicyTarget, IDocumentLinkOpener, PreviewContentPolicy, Uri (+6 more)

### Community 393 - "DocumentTabViewModel.EditorActions.cs"
Cohesion: 0.50
Nodes (3): string, EditorActionEventArgs, EditorActions

### Community 394 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 396 - "BridgeEnums.g.cs"
Cohesion: 0.06
Nodes (35): JsonConverter, JsonSerializerOptions, Type, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, ChangeOrigin, ChangeOriginJsonConverter (+27 more)

### Community 397 - ".ShellRenderedAsync"
Cohesion: 0.57
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 398 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 399 - ".DisposeAsync"
Cohesion: 0.27
Nodes (4): ValueTask, ValueTask, ValueTask, ValueTask

### Community 400 - "mermaid.test.ts"
Cohesion: 0.28
Nodes (5): MermaidApi, block(), Fake, page(), ADR-0290

### Community 401 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 402 - ".render"
Cohesion: 0.38
Nodes (6): codeElement(), fontClasses(), lineElement(), plainCode(), splitLines(), tokenElement()

### Community 404 - "scripts"
Cohesion: 0.25
Nodes (8): scripts, build, ci, gen:bridge, lint, test, test:e2e, typecheck

### Community 405 - "TinyHttpServer"
Cohesion: 0.29
Nodes (5): TcpListener, CancellationTokenSource, Func, int, TinyHttpServer

### Community 406 - "Fixture"
Cohesion: 0.22
Nodes (8): ActivationWindow, Button, IInputElement, List, Menu, MenuItem, ValueTask, Fixture

### Community 407 - "0290. Mermaid runs on the page, loaded lazily, one diagram at a time"
Cohesion: 0.29
Nodes (6): 0290. Mermaid runs on the page, loaded lazily, one diagram at a time, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, built page), Residual risk

### Community 408 - "Parsers"
Cohesion: 0.36
Nodes (3): JsonElement, Parsers, TryParse

### Community 409 - "UiThreadMailbox"
Cohesion: 0.08
Nodes (15): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, ConcurrentQueue, Dispatcher (+7 more)

### Community 410 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 411 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 412 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 413 - "Folio.App.Wpf.Services"
Cohesion: 0.09
Nodes (10): Folio.App.Wpf.Services, Folio.App.Wpf.CommandPalette, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs, Folio.Core.Recent, Uri, ShellExternalLauncher, Action (+2 more)

### Community 414 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 415 - "0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser"
Cohesion: 0.33
Nodes (5): 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser, Alternatives considered, Consequences, Context, Decision

### Community 416 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 417 - "LfText"
Cohesion: 0.33
Nodes (3): Column, Line, LfText

### Community 418 - "TabEditor"
Cohesion: 0.12
Nodes (11): BitmapSource, bool, CancellationToken, DispatcherTimer, FrameworkElement, IDisposable, ILogger, Task (+3 more)

### Community 419 - "Surface"
Cohesion: 0.39
Nodes (4): Surface, SurfaceJsonConverter, SurfaceWire, ViewReadyPayload

### Community 421 - "StatusEncodingButton"
Cohesion: 0.40
Nodes (5): EncodingDisplay, LineEndingDisplay, StatusEncodingButton, StatusLineEndingButton, Button

### Community 422 - "0072. Shell UI tests never send real input to the foreground window"
Cohesion: 0.40
Nodes (4): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 425 - "0232. Preview links go to the host as `link.open`; relative links open in Folio"
Cohesion: 0.40
Nodes (4): 0232. Preview links go to the host as `link.open`; relative links open in Folio, Consequences, Context, Decision

### Community 426 - "0233. Document-folder images are served by the request filter, not a virtual host mapping"
Cohesion: 0.40
Nodes (4): 0233. Document-folder images are served by the request filter, not a virtual host mapping, Consequences, Context, Decision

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

### Community 431 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 435 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

### Community 436 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 437 - "0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)"
Cohesion: 0.40
Nodes (4): 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify), Consequences, Context, Decision

### Community 440 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 441 - "0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1"
Cohesion: 0.40
Nodes (4): 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1, Consequences, Context, Decision

### Community 442 - "0283. Task toggle tests: what is covered where"
Cohesion: 0.50
Nodes (3): 0283. Task toggle tests: what is covered where, Decision, Not covered

### Community 444 - "0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`"
Cohesion: 0.40
Nodes (4): 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`, Consequences, Context, Decision

### Community 445 - "0292. What a document may configure in Mermaid"
Cohesion: 0.40
Nodes (4): 0292. What a document may configure in Mermaid, Consequences, Context, Decision

### Community 447 - "0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle"
Cohesion: 0.40
Nodes (4): 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle, Consequences, Context, Decision

### Community 448 - "0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast"
Cohesion: 0.40
Nodes (4): 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast, Consequences, Context, Decision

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

### Community 453 - "0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`"
Cohesion: 0.40
Nodes (4): 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`, Consequences, Context, Decision

### Community 455 - "0245. Minimal page-to-host request helper"
Cohesion: 0.50
Nodes (3): 0245. Minimal page-to-host request helper, Amended at merge (2026-12-10), Decision

### Community 456 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

### Community 457 - "0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out"
Cohesion: 0.40
Nodes (4): 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out, Consequences, Context, Decision

### Community 460 - "0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only"
Cohesion: 0.40
Nodes (4): 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only, Consequences, Context, Decision

### Community 469 - "0133. One build id, stamped into Folio.exe and the editor bundle"
Cohesion: 0.50
Nodes (3): 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision

### Community 472 - "0281. A task toggle is one Monaco edit, verified against the buffer"
Cohesion: 0.50
Nodes (3): 0281. A task toggle is one Monaco edit, verified against the buffer, Alternatives rejected, Decision

### Community 476 - "mermaidKatex.ts"
Cohesion: 0.50
Nodes (3): katex, ADR-0291, ADR-0295

## Knowledge Gaps
- **1898 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+1893 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **44 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `BridgeSession` connect `BridgeSession` to `TabEditor`, `BridgeEndpoint`, `.Post`, `BridgeSessionCustomCssTests`, `IDisposable`, `PreviewContentPolicy`, `BridgeRecords.g.cs`, `FakeDialogs`, `BridgeSessionTests`, `CommandRegistry`, `PasteImageTests`, `EditorHelpersTests`, `BridgeSessionContentTests`, `TextDocument`, `EditorHostContext`, `Folio.Core.Bridge.Protocol`?**
  _High betweenness centrality (0.032) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `DocumentTabViewModel.EditorActions.cs`, `TabEditor`, `TabDragTests`, `AutosaveStatusViewModel`, `WindowManager`, `EditorHostService`, `PasteImageTests`, `WindowViewModel`, `MainWindow`, `.Post`, `SessionCoordinator`, `.CreateRestored`, `BridgeSession`, `.ApplyEdits`, `Folio.Core.Documents`, `.OpenDocumentAsync`, `SessionStore`, `TextDocument`, `DocumentTabControl`, `.Write`, `TabEditorTests`, `FakeDialogs`, `TabDragDecision`, `DocumentFileTests`, `.NewDocument`, `.TearOffPlacement`, `DocumentEncoding`?**
  _High betweenness centrality (0.027) - this node is a cross-community bridge._
- **Why does `TextDocument` connect `TextDocument` to `DocumentCodecTests`, `SessionRestoreTests`, `.RestoreAsync`, `TabEditorTests`, `SessionCoordinator`, `.ApplyEdits`, `DocumentTabViewModel`, `DocumentFileTests`, `.CreateRestored`, `BridgeSession`, `.ApplyEdits`, `Folio.Core.Documents`, `.LoadAsync`, `SessionStore`, `SessionCoordinatorTests`, `.SeedAsync`, `DocumentEncoding`?**
  _High betweenness centrality (0.019) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _1898 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
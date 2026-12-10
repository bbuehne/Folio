# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 670 files · ~447,307 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 9200 nodes · 20941 edges · 474 communities (437 shown, 37 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 2027 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `962e8d8c`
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
- ChangeOrigin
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
- Folio.ViewModels.Shell
- SettingsSchema
- toHast.ts
- .StartAsync
- .OpenDocumentAsync
- SessionStore
- AutomationEndpoint
- AutomationProtocolTests
- HotExitBufferFormat
- DocumentTabControl
- Folio.Core.Bridge.Protocol
- .Write
- properties
- StoreRecorder
- DocumentCodecTests
- .Find
- SettingsViewModel
- Window
- .Run
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- envelope.ts
- TextDocument
- DocumentFileTests
- .NewDocument
- AutosaveTests
- main.ts
- BridgeMessages
- definitions
- .FlushAsync
- CommandPaletteWindow
- Folio.Core.Documents
- enum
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
- .Fixture_SavedUnchanged_IsByteIdentical
- AppPaths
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
- transport.ts
- SessionTypes.cs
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
- taskToggle.ts
- UserStyleStoreTests
- SnapManifest.cs
- IAutomationSurface
- EditorKeyboardTests
- LivePreview
- properties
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
- .WaitForAsync
- ThreadCpuClock
- BridgeSessionContentTests
- AppPagePolicy
- EditorHostContext
- PasteImageTests
- GcPauseRecorder
- FolioApp
- MainWindow
- Folio.App.Wpf.Services
- BackgroundPrimaryProcess
- ForwardedShortcut
- IUiDispatcher
- preview.ts
- AutosaveStatusTests
- AutomationCaptureTests
- RecordingLoggerFactory
- asyncBlocks.ts
- TextRange
- DialogService
- .Parse
- CommandPaletteViewModel
- InstanceClient
- .Create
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
- properties
- .IsAppOrigin
- required
- SnapManifestTests
- Folio.UiTests
- helpers.ts
- sanitize.ts
- RegionAutomationPeer
- FakeWindowManager
- Selection
- TextEdit
- SettingsWindow
- asyncBlocksPage.test.ts
- processor.ts
- gen-bridge.ts
- FolioCommand
- .Args
- Position
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- index.ts
- EditorSession
- FakeClock
- TabInsertionAdorner
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- .ReadAllBytes
- FakeDropShell
- WindowCapture
- .Only_the_selected_tab_shows_the_accent_bar
- IBridgeTransport
- .Normalize
- CommandPaletteFilter
- .Run
- LinkOpenOutcome
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- docId
- .ShellRenderedAsync
- .HostFor
- AutomationProtocol
- properties
- ViewMode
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
- blocks.ts
- enum
- ShellFeatureTests
- nodes.ts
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
- IpcProtocol
- Folio.Snap
- blockPolicy.ts
- EditorKeyRouterTests
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- syntaxMark.ts
- .Log
- .SeedAsync
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- .SendAsync
- .Format
- .Build
- NativeStack
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- UiThreadMailbox
- tokenizeAbbrDefinition
- TabHost
- Folio.UiTests
- CSharpEmitter
- FolioLogging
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
- Window
- CommandRegistry
- .Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing
- ViewMode
- ShellKeyMap
- package.json
- EditorViewState
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- TestUiThread
- .Resolve
- .Map
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- ShellTests
- 0217. Bidirectional scroll sync and preview scroll preservation
- StatusEncodingButton
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0216. Interim preview link and image policy until sanitization and remote content land
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0221. Line-ending conversion and the page's model EOL
- BridgeSessionCustomCssTests
- .CreateKeyBindings
- micromark-util-symbol
- IExternalLauncher
- FolioSettings
- Gesture
- .Fails
- BridgeEnums.g.cs
- .Snapshot
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- .DisposeAsync
- LargeDocumentTests
- syntaxMathText.ts
- .QueryScheduling
- mdast-util-from-markdown
- ApplyEditsReason
- languageIds.ts
- Fixture
- PreviewContentPolicy
- Parsers
- .OnAcceleratorKeyPressed
- BridgeGenTests
- ThemeCustomCssPayload
- Kind
- .Configure
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser
- .CaptureComposed
- EolKind
- TabEditor
- .render
- .CheckWebMessage
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0072. Shell UI tests never send real input to the foreground window
- 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits
- 0231. The `style` attribute in the preview: property and function allowlists, and paint containment
- 0232. Preview links go to the host as `link.open`; relative links open in Folio
- 0233. Document-folder images are served by the request filter, not a virtual host mapping
- 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation
- 0252. Table view: parse in a worker, cap rows, reuse the preview's render state
- SchemaReader.cs
- enum
- enum
- .HashPath_is_stable_case_and_separator_insensitive_and_hides_the_path
- DocumentObserver
- github-slugger
- FakeSurface
- mdast-util-to-markdown
- Point
- 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places
- micromark-util-resolve-all
- 0235. Content policy bridge messages and the page's typed `request()`
- remark-frontmatter
- 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page
- csv/README.md
- 0261. Inline math: Pandoc's dollar rules, so prices are not math
- 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes
- 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded
- 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle
- 0270. Rendered themes: one variable set per theme, GitHub-like styles, alert icons, high contrast
- 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge
- 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network
- 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does
- 0274. The `--folio-md-*` variables are the contract between preview stylesheets
- JsonSerializerContext
- InlineDispatcher
- 0245. Minimal page-to-host request helper
- 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)
- FolderNotice
- .Reorder_index_accounts_for_the_tab_leaving_its_old_slot
- Shell
- gemoji
- hast-util-from-html
- hast-util-sanitize
- hast-util-to-html
- mdast-util-definition-list
- micromark-extension-definition-list
- micromark-util-character
- remark-stringify
- shiki
- MainMenu
- OpenRecentMenu
- unist-util-visit
- yaml

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 102 edges
2. `TextDocument` - 82 edges
3. `EditorWebView` - 81 edges
4. `BridgeSession` - 71 edges
5. `WindowViewModel` - 67 edges
6. `AppViewModel` - 66 edges
7. `LivePreview` - 66 edges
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
- `FakeLocator` --implements--> `ITabStripLocator`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs
- `LiveLocator` --implements--> `ITabStripLocator`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs

## Import Cycles
- None detected.

## Communities (474 total, 37 thin omitted)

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
Cohesion: 0.18
Nodes (5): ADR-0121, ADR-0133, ADR-0213, ADR-0263, ADR-0264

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
Cohesion: 0.09
Nodes (13): ItemCollection, bool, DependencyObject, DependencyPropertyChangedEventArgs, EventArgs, Func, HashSet, IInputElement (+5 more)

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
Cohesion: 0.29
Nodes (6): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Consequences, Context, Decision, References

### Community 58 - "ChangeOrigin"
Cohesion: 0.48
Nodes (3): ChangeOrigin, ChangeOriginJsonConverter, ChangeOriginWire

### Community 59 - "BridgeSessionTests"
Cohesion: 0.21
Nodes (9): Action, DocumentTabViewModel, Fact, FakeDialogs, List, Task, TempDir, BridgeSessionTests (+1 more)

### Community 60 - "EditorHostService"
Cohesion: 0.06
Nodes (29): Adopted, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken, Dictionary (+21 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.06
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.03
Nodes (37): ADR-0124, fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit (+29 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.06
Nodes (41): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, string, InstanceIdentity, Func, int (+33 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.13
Nodes (3): Fact, string, CommandLineParserTests

### Community 65 - "WindowViewModel"
Cohesion: 0.04
Nodes (40): Dictionary, EditorHostService, IReadOnlyList, MainWindow, Point, Size, Task, Window (+32 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.06
Nodes (36): PendingRequest, Action, bool, CancellationToken, CancellationTokenRegistration, CancellationTokenSource, Channel, ConcurrentDictionary (+28 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.09
Nodes (28): Payload, ValueTask, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion (+20 more)

### Community 68 - "SchemaReader"
Cohesion: 0.22
Nodes (10): JsonProperty, Dictionary, GeneratedRegex, HashSet, IEnumerable, JsonElement, Regex, string (+2 more)

### Community 69 - "EditorWebView"
Cohesion: 0.06
Nodes (28): CoreWebView2Controller, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, Uri, Action, bool, CancellationToken (+20 more)

### Community 70 - "client.ts"
Cohesion: 0.06
Nodes (39): ADR-0048, DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MAX_TYPE_LENGTH, MessageMeta (+31 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.22
Nodes (9): Buffer, Session, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+1 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.05
Nodes (31): Document, Problem, ILogger, Task, ShellSession, RecoveredBuffer, CancellationToken, IReadOnlyList (+23 more)

### Community 73 - ".SaveNew"
Cohesion: 0.05
Nodes (41): ByHandleFileInformation, ICollection, IOException, CancellationToken, Exception, FileStream, int, List (+33 more)

### Community 74 - "protocol.ts"
Cohesion: 0.04
Nodes (65): ADR-0024, ADR-0122, ADR-0244, ApplyEditsReason, ChangeOrigin, ClipboardPasteImagePayload, ClipboardPasteImageResult, CommandInvokePayload (+57 more)

### Community 75 - "client.test.ts"
Cohesion: 0.10
Nodes (23): DiagnosticLevel, ErrorCode, TransferChunk, TransferRef, sha256Hex(), error(), failed(), Incoming (+15 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.12
Nodes (15): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, Exception, FileStream (+7 more)

### Community 77 - "editing.ts"
Cohesion: 0.06
Nodes (66): ADR-0241, hasImage(), linesOf(), MarkdownHelperHost, MarkdownHelpers, ADR-0240, Anchor, assemble() (+58 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.17
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.16
Nodes (8): byte, CancellationToken, DocumentTabViewModel, Fact, Task, TaskCompletionSource, DocumentTabViewModelTests, HeldSave

### Community 81 - "BridgeSession"
Cohesion: 0.08
Nodes (19): EditorActionEventArgs, Action, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel, EventArgs, Func (+11 more)

### Community 82 - "csv/table.ts"
Cohesion: 0.05
Nodes (49): RFC-4180, columnLabel(), countBreaks(), DelimitedFormat, parseDelimited(), ParsedTable, ParseOptions, parseWith() (+41 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.07
Nodes (16): Folio.Core.Tests.Ipc, Folio.Core.Tests.Snap, Folio.App.Wpf.Automation, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Paths, Folio.Core.Tests.Logging, Folio.Core.Logging (+8 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.09
Nodes (15): Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Session, Folio.ViewModels.Autosave, Folio.ViewModels.Shell, Folio.Core.Settings, Folio.ViewModels.Documents (+7 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.10
Nodes (18): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode, JsonObject (+10 more)

### Community 86 - "toHast.ts"
Cohesion: 0.13
Nodes (23): abbreviationPattern(), addSourcePositions(), alertTitles, AlertType, alertTypes, blockquoteHandler(), collectAbbreviations(), escapeRegExp() (+15 more)

### Community 87 - ".StartAsync"
Cohesion: 0.13
Nodes (19): Fact, string, Task, ContentPolicyTests, Action, CancellationToken, Func, JsonElement (+11 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.15
Nodes (7): CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.11
Nodes (23): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, ConditionalWeakTable, DateTimeOffset, Dictionary (+15 more)

### Community 90 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (27): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, JsonElement (+19 more)

### Community 91 - "AutomationProtocolTests"
Cohesion: 0.10
Nodes (11): FakeAutomation, IAsyncLifetime, ConcurrentQueue, Fact, InlineData, string, Theory, ValueTask (+3 more)

### Community 92 - "HotExitBufferFormat"
Cohesion: 0.12
Nodes (11): int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact, MemberData, Task (+3 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.10
Nodes (14): DependencyProperty, MouseEventArgs, bool, DependencyObject, double, FrameworkElement, ICommand, KeyEventArgs (+6 more)

### Community 94 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.07
Nodes (18): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.Core.Tests.Preview, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, Folio.Core.Preview, Folio.ViewModels.Editor (+10 more)

### Community 95 - ".Write"
Cohesion: 0.19
Nodes (5): DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests, TempDir

### Community 96 - "properties"
Cohesion: 0.11
Nodes (18): code, message, description, properties, required, type, $ref, BridgeError (+10 more)

### Community 97 - "StoreRecorder"
Cohesion: 0.09
Nodes (17): EventArgs, RecentChangedEventArgs, Action, Exception, IReadOnlyList, TimeSpan, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs (+9 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (6): Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - ".Find"
Cohesion: 0.18
Nodes (10): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func, Fact, TimeSpan (+2 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.10
Nodes (18): AsyncRelayCommand, IAsyncRelayCommand, NumericParse, bool, CultureInfo, Dictionary, double, Func (+10 more)

### Community 101 - "Window"
Cohesion: 0.06
Nodes (34): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+26 more)

### Community 102 - ".Run"
Cohesion: 0.05
Nodes (30): AutomationHost, DispatcherUnhandledExceptionEventArgs, Application, ILogger, string, App, bool, CancellationToken (+22 more)

### Community 103 - "RecentStore"
Cohesion: 0.13
Nodes (16): JsonArray, bool, CancellationToken, int, IReadOnlyList, JsonObject, List, long (+8 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.18
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+5 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.07
Nodes (25): Message, IReadOnlyList, Task, ChoiceOption, ChoiceRequest, ConfirmRequest, IDialogService, OpenFileRequest (+17 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.08
Nodes (25): Id, SaveResult, ReadOnlySpan, WordCounter, bool, CancellationToken, Exception, Func (+17 more)

### Community 109 - "envelope.ts"
Cohesion: 0.07
Nodes (45): MESSAGES, decodeEnvelope(), DecodeResult, ERROR_CODES, fail(), isInt(), isObject(), isValidId() (+37 more)

### Community 110 - "TextDocument"
Cohesion: 0.09
Nodes (16): Encoder, IncrementalHash, DiskState, DocumentEncodingException, ReadOnlyReason, UnrepresentableCharacter, LineEnding, LineEndingCounts (+8 more)

### Community 111 - "DocumentFileTests"
Cohesion: 0.17
Nodes (10): CancellationToken, int, SafeFileHandle, Task, DocumentFile, CancellationToken, Fact, SupportedOSPlatform (+2 more)

### Community 112 - ".NewDocument"
Cohesion: 0.13
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.07
Nodes (26): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+18 more)

### Community 114 - "main.ts"
Cohesion: 0.05
Nodes (41): EditorActionPayload, HelloResult, PAGE_BUILD_ID, ADR-0133, EmitFn, bridgeEmitter(), PageHostOptions, startPageHost() (+33 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.05
Nodes (45): ContentPolicyPayload, DocApplyEditsPayload, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult, DocSavedPayload (+37 more)

### Community 116 - "definitions"
Cohesion: 0.06
Nodes (34): editor, preview, properties, type, definitions, ClipboardPasteImagePayload, DocFlushPayload, DocGetTextPayload (+26 more)

### Community 117 - ".FlushAsync"
Cohesion: 0.11
Nodes (13): CancellationToken, Task, SessionFlushResult, SessionSnapshot, bool, CancellationToken, Func, object (+5 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.11
Nodes (9): Folio.Core.Tests.IO, Folio.Core.Tests.Session, Folio.Core.Tests.Documents, Folio.Core.Session, Folio.Core.IO, Folio.Core.Text, Folio.Core.Documents, UserStyleStatus (+1 more)

### Community 120 - "enum"
Cohesion: 0.29
Nodes (7): acceptHunk, eolChange, reload, revert, enum, type, ApplyEditsReason

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.14
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.18
Nodes (8): SessionRestoreResult, IReadOnlyList, CancellationToken, Fact, Guid, IReadOnlyList, Task, SessionCoordinatorTests

### Community 123 - ".Split"
Cohesion: 0.15
Nodes (14): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+6 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - ".Resolve"
Cohesion: 0.15
Nodes (12): char, GeneratedRegex, int, Regex, LinkResolver, LinkTarget, LinkTargetKind, Fact (+4 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.13
Nodes (17): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+9 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.10
Nodes (17): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+9 more)

### Community 128 - "CommandTests"
Cohesion: 0.16
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.16
Nodes (15): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+7 more)

### Community 130 - "dependencies"
Cohesion: 0.06
Nodes (31): dompurify, hast-util-raw, mdast-util-math, mdast-util-to-hast, mdast-util-to-string, micromark-extension-math, micromark-util-chunked, micromark-util-classify-character (+23 more)

### Community 131 - "Task"
Cohesion: 0.14
Nodes (17): CancellationToken, Task, TimeSpan, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened (+9 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.15
Nodes (13): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+5 more)

### Community 133 - "Folio.App.Wpf.WebHost"
Cohesion: 0.13
Nodes (7): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Controls, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure, string, EditorActions

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.09
Nodes (13): IDisposable, PauseScope, Fact, Task, EditorWebViewTests, TestEnvironment, Fact, int (+5 more)

### Community 136 - "NativeMethods"
Cohesion: 0.10
Nodes (13): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+5 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.11
Nodes (11): int, DecodeResult, EnvelopeCodec, RequestIdentity, Fact, JsonNode, JsonTypeInfo, MemberData (+3 more)

### Community 139 - ".Fixture_SavedUnchanged_IsByteIdentical"
Cohesion: 0.19
Nodes (9): Dictionary, Fact, JsonElement, Lazy, MemberData, Task, Theory, TheoryData (+1 more)

### Community 140 - "AppPaths"
Cohesion: 0.06
Nodes (27): Folio.Core.Tests.Paths, CancellationToken, ILogger, Program, Func, string, AutomationLaunchPolicy, IReadOnlyList (+19 more)

### Community 141 - "RequestBlocker"
Cohesion: 0.15
Nodes (11): CoreWebView2Settings, CoreWebView2WebResourceRequestedEventArgs, Action, bool, CoreWebView2, CoreWebView2Environment, Func, string (+3 more)

### Community 142 - "harness.ts"
Cohesion: 0.03
Nodes (63): ADR-0017, ADR-0090, ADR-0270, DocChangedPayload, DocOpenPayload, LinkOpenPayload, FIXTURES, open() (+55 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.22
Nodes (6): KeyValuePair, IEnumerable, IReadOnlyCollection, BackgroundPrimaryLaunch, Fact, BackgroundPrimaryLaunchTests

### Community 145 - "SessionJson"
Cohesion: 0.14
Nodes (10): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+2 more)

### Community 146 - "AutosaveService"
Cohesion: 0.14
Nodes (13): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+5 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.03
Nodes (46): 0132. Every save first flushes the page and checks the LF hash, Consequences, Decision, 0133. One build id, stamped into Folio.exe and the editor bundle, Consequences, Decision, 0182. Prune the recent list after first paint, on the thread pool, Context (+38 more)

### Community 148 - "SettingsStore"
Cohesion: 0.12
Nodes (16): FileRead, Action, bool, FileSystemWatcher, Func, int, IReadOnlyList, JsonSerializerOptions (+8 more)

### Community 149 - "properties"
Cohesion: 0.06
Nodes (33): $ref, description, items, type, DocApplyEditsPayload, DocChangedPayload, description, properties (+25 more)

### Community 150 - ".LoadAsync"
Cohesion: 0.16
Nodes (7): EncodingFitReport, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests

### Community 151 - ".Update"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "transport.ts"
Cohesion: 0.12
Nodes (10): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+2 more)

### Community 153 - "SessionTypes.cs"
Cohesion: 0.08
Nodes (21): Action, Exception, int, long, TimeProvider, TimeSpan, BufferUnavailable, Clean (+13 more)

### Community 154 - "properties"
Cohesion: 0.11
Nodes (22): properties, properties, description, $ref, type, $ref, type, type (+14 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.19
Nodes (10): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragDecision (+2 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.14
Nodes (12): Stall, bool, byte, DllImport, double, Func, IntPtr, MarshalAs (+4 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.16
Nodes (10): Process, AutomationElement, CancellationToken, Fact, Process, Task, TimeSpan, Window (+2 more)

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
Cohesion: 0.09
Nodes (18): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+10 more)

### Community 165 - "taskToggle.ts"
Cohesion: 0.10
Nodes (19): ADR-0281, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage (+11 more)

### Community 166 - "UserStyleStoreTests"
Cohesion: 0.08
Nodes (25): Action, bool, Exception, FileSystemWatcher, int, object, string, Timer (+17 more)

### Community 167 - "SnapManifest.cs"
Cohesion: 0.21
Nodes (12): GeneratedRegex, int, IReadOnlyList, Regex, SnapDefaultsSpec, SnapFileSpec, SnapInput, SnapManifest (+4 more)

### Community 168 - "IAutomationSurface"
Cohesion: 0.15
Nodes (12): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+4 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.27
Nodes (6): Fixture, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - "LivePreview"
Cohesion: 0.12
Nodes (3): connectHost(), LivePreview, ScrollMap

### Community 171 - "properties"
Cohesion: 0.05
Nodes (42): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+34 more)

### Community 172 - ".CaptureFrame"
Cohesion: 0.21
Nodes (9): int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint, NativeRect (+1 more)

### Community 173 - "TabDragTests"
Cohesion: 0.24
Nodes (3): Fact, Vector, TabDragTests

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - ".StartWatching"
Cohesion: 0.24
Nodes (8): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, Task

### Community 176 - "Window"
Cohesion: 0.09
Nodes (21): App.Theme, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Detail, Format.DisplayName, IsDirty, IsExternallyChanged (+13 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.16
Nodes (13): Count, Private, Sample, Action, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.22
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "BridgeTestPage"
Cohesion: 0.15
Nodes (14): IAsyncDisposable, Envelope, CancellationToken, ConcurrentDictionary, ConcurrentQueue, IReadOnlyList, JsonTypeInfo, List (+6 more)

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.15
Nodes (11): Detail, ObservableObject, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

### Community 183 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - ".WaitForAsync"
Cohesion: 0.17
Nodes (11): Func, IReadOnlyList, List, object, Task, TimeSpan, EventLog, Fact (+3 more)

### Community 186 - "ThreadCpuClock"
Cohesion: 0.12
Nodes (11): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock, long, Task, UiResponsiveness (+3 more)

### Community 187 - "BridgeSessionContentTests"
Cohesion: 0.23
Nodes (8): RecordingLauncher, RecordingOpener, RecordingTarget, Fact, FakeDialogs, Task, TempDir, BridgeSessionContentTests

### Community 188 - "AppPagePolicy"
Cohesion: 0.21
Nodes (6): string, AppPagePolicy, Fact, InlineData, Theory, AppPagePolicyTests

### Community 189 - "EditorHostContext"
Cohesion: 0.13
Nodes (11): EditorSettings, HelloResult, ThemeInfo, bool, double, int, object, string (+3 more)

### Community 190 - "PasteImageTests"
Cohesion: 0.26
Nodes (8): FakeClipboard, byte, DocumentTabViewModel, Fact, FakeDialogs, Task, TempDir, PasteImageTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.12
Nodes (12): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+4 more)

### Community 192 - "FolioApp"
Cohesion: 0.18
Nodes (8): ControlType, AutomationElement, int, string, StringBuilder, Window, FolioApp, UIA3Automation

### Community 193 - "MainWindow"
Cohesion: 0.11
Nodes (11): CancelEventArgs, bool, Button, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task (+3 more)

### Community 194 - "Folio.App.Wpf.Services"
Cohesion: 0.09
Nodes (7): Folio.App.Wpf.Services, Folio.App.Wpf.Input, Folio.App.Wpf.CommandPalette, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs, Folio.App.Wpf.Interop, Folio.Core.Recent

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+4 more)

### Community 196 - "ForwardedShortcut"
Cohesion: 0.18
Nodes (11): chord, commandId, type, type, ForwardedShortcut, description, properties, required (+3 more)

### Community 197 - "IUiDispatcher"
Cohesion: 0.11
Nodes (13): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+5 more)

### Community 198 - "preview.ts"
Cohesion: 0.04
Nodes (53): RenderCompletedPayload, TaskToggleOutcome, TaskToggleRequest, AsyncBlockCounts, PatchStats, DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, EMPTY_TABLE (+45 more)

### Community 199 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.23
Nodes (7): Color, Int32Rect, NativeRect, BitmapSource, Fact, NativeRect, AutomationCaptureTests

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "asyncBlocks.ts"
Cohesion: 0.07
Nodes (28): AsyncBlockStage, classesOf(), classify(), findAll(), Found, Lru, onlyElementChild(), POSITION_PROPERTIES (+20 more)

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "DialogService"
Cohesion: 0.20
Nodes (8): IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService, Window

### Community 205 - ".Parse"
Cohesion: 0.17
Nodes (8): InlineValue, Name, char, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.15
Nodes (9): CommandPaletteWindowPresenter, Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory (+1 more)

### Community 207 - "InstanceClient"
Cohesion: 0.08
Nodes (34): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+26 more)

### Community 208 - ".Create"
Cohesion: 0.15
Nodes (11): FrozenDictionary, IReadOnlyList, FormatInfo, ViewMode, Guid, FileTypeFilter, InlineData, Theory (+3 more)

### Community 209 - "EditorHelpersTests"
Cohesion: 0.13
Nodes (12): ForwardedShortcut, Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Column, Line, LfText (+4 more)

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "ScrollSync"
Cohesion: 0.07
Nodes (16): EditorScrollSurface, Anchor, buildScrollMap(), interpolate(), lineForY(), MapPoint, ADR-0212, ADR-0217 (+8 more)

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
Cohesion: 0.17
Nodes (10): IEnumerable, Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentDiagnostic (+2 more)

### Community 218 - "IClipboard"
Cohesion: 0.21
Nodes (7): byte, string, Task, WpfClipboard, Task, ClipboardImage, IClipboard

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 220 - "patch.ts"
Cohesion: 0.05
Nodes (74): ADR-0231, ContentPolicy, ALLOWED_ATTRIBUTES, ALLOWED_CLASS, ALLOWED_TAGS, ATTRIBUTE_SET, BLOCKED_IMAGE_CLASS, checkedAttributeValue() (+66 more)

### Community 221 - "IpcException"
Cohesion: 0.39
Nodes (7): AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "properties"
Cohesion: 0.11
Nodes (18): description, $ref, RenderCompletedPayload, ViewReadyPayload, description, type, blockErrors, durationMs (+10 more)

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "required"
Cohesion: 0.05
Nodes (44): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+36 more)

### Community 226 - "SnapManifestTests"
Cohesion: 0.18
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 227 - "Folio.UiTests"
Cohesion: 0.06
Nodes (17): Folio.UiTests, EditorTests, CancellationToken, Window, EncodingStatusTests, ProcessResult, LaunchSmokeTests, string (+9 more)

### Community 228 - "helpers.ts"
Cohesion: 0.23
Nodes (15): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+7 more)

### Community 229 - "sanitize.ts"
Cohesion: 0.11
Nodes (27): CLOBBER_PROPERTIES, filterAttributes(), FOLIO_SCHEMA, GLOBAL_ATTRIBUTES, prefixed(), SanitizeCounts, sanitizePreviewTree(), STRIPPED_TAGS (+19 more)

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

### Community 234 - "SettingsWindow"
Cohesion: 0.19
Nodes (6): Window, ShellActivation, EventArgs, RoutedEventArgs, SettingsWindow, SettingsWindowPresenter

### Community 235 - "asyncBlocksPage.test.ts"
Cohesion: 0.07
Nodes (24): ADR-0266, AsyncBlockHost, AsyncBlockHostOptions, BLOCK_STATE_ATTRIBUTE, BlockRunResult, DEFAULT_BLOCK_TIMEOUT_MS, message(), PageBlockRenderer (+16 more)

### Community 236 - "processor.ts"
Cohesion: 0.14
Nodes (21): AbbrDefinition, markdownExtensions, parseMdast(), parser, remarkFolioMath(), remarkFolioSyntax(), serializeDefaults, serializeMdast() (+13 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "FolioCommand"
Cohesion: 0.16
Nodes (8): ICommand, DelegateCommand, CancellationToken, Exception, Func, Task, CommandFailedEventArgs, FolioCommand

### Community 239 - ".Args"
Cohesion: 0.18
Nodes (13): Fact, Fact, Task, Fact, Fact, Task, Fact, PreviewTests (+5 more)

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

### Community 246 - "index.ts"
Cohesion: 0.19
Nodes (15): ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), addTaskMarkers(), checkboxOf() (+7 more)

### Community 247 - "EditorSession"
Cohesion: 0.13
Nodes (6): DocSavedPayload, EditorSettings, resolveLanguageId(), EditorSession, observed(), registerDocumentHandlers()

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

### Community 252 - ".ReadAllBytes"
Cohesion: 0.33
Nodes (4): FileShare, SharedFile, Fact, SharedFileTests

### Community 253 - "FakeDropShell"
Cohesion: 0.10
Nodes (12): Placement, IReadOnlyList, Point, Size, Vector, ITabDropShell, TabDropHandler, IReadOnlyList (+4 more)

### Community 254 - "WindowCapture"
Cohesion: 0.39
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 255 - ".Only_the_selected_tab_shows_the_accent_bar"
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

### Community 259 - ".Run"
Cohesion: 0.17
Nodes (10): MouseButton, Fact, UIElement, DocumentTabControlTests, DependencyObject, Dictionary, Fact, string (+2 more)

### Community 260 - "LinkOpenOutcome"
Cohesion: 0.18
Nodes (10): LinkOpenOutcome, LinkOpenOutcomeJsonConverter, LinkOpenOutcomeWire, DocumentTabViewModel, IDocumentLinkOpener, DocumentTabViewModel, From, List (+2 more)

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

### Community 268 - "docId"
Cohesion: 0.07
Nodes (31): altVersionId, baseVersion, blockErrors, changes, docId, durationMs, edits, highlight (+23 more)

### Community 269 - ".ShellRenderedAsync"
Cohesion: 0.46
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 270 - ".HostFor"
Cohesion: 0.21
Nodes (7): int, string, DocumentFolderHost, Fact, InlineData, Theory, DocumentFolderHostTests

### Community 271 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - "ViewMode"
Cohesion: 0.23
Nodes (9): ViewMode, clampSplit(), createViewLayout(), SPLIT_DEFAULT, SPLIT_KEY_STEP, SPLIT_MAX, SPLIT_MIN, ADR-0170 (+1 more)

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
Cohesion: 0.39
Nodes (5): IReadOnlyList, string, Task, TimeSpan, Program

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

### Community 313 - "blocks.ts"
Cohesion: 0.06
Nodes (38): ADR-0216, attributeOf(), Block, blockKey(), convert(), cyrb53(), LightElement, LightNode (+30 more)

### Community 314 - "enum"
Cohesion: 0.29
Nodes (7): host, redo, undo, user, enum, type, ChangeOrigin

### Community 315 - "ShellFeatureTests"
Cohesion: 0.20
Nodes (8): MenuItem, AutomationElement, CancellationToken, Fact, string, Task, Window, ShellFeatureTests

### Community 316 - "nodes.ts"
Cohesion: 0.10
Nodes (22): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+14 more)

### Community 317 - "WpfUiThread"
Cohesion: 0.29
Nodes (5): Dispatcher, Func, Task, Thread, WpfUiThread

### Community 318 - "TempDirectory"
Cohesion: 0.25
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

### Community 328 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 329 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 330 - "blockPolicy.ts"
Cohesion: 0.08
Nodes (25): BLOCK_KINDS, classAllowed(), CODE_PROPERTIES, codeDeclaration(), KATEX_CLASSES, MATH_COLOR_PROPERTIES, MATH_KEYWORD_PROPERTIES, MATH_LENGTH_PROPERTIES (+17 more)

### Community 331 - "EditorKeyRouterTests"
Cohesion: 0.28
Nodes (5): Fact, InlineData, int, Theory, EditorKeyRouterTests

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "syntaxMark.ts"
Cohesion: 0.18
Nodes (12): Mark, eventAt(), handleMark, markConstruct, markToMarkdown(), resolveAllMark(), size(), tokenizeMark() (+4 more)

### Community 334 - ".Log"
Cohesion: 0.24
Nodes (6): EventId, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 335 - ".SeedAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder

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

### Community 340 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

### Community 341 - ".Format"
Cohesion: 0.36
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

### Community 345 - "UiThreadMailbox"
Cohesion: 0.11
Nodes (11): CoreWebView2MoveFocusRequestedEventArgs, Action, ConcurrentQueue, Dispatcher, HwndSource, int, nint, UiThreadMailbox (+3 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - "TabHost"
Cohesion: 0.22
Nodes (10): CloseTab, Window.ActiveTab, Window.Tabs, Window.Tabs.Count, StatusBarHost, TabHost, ViewToolbar, VisibleWhen (+2 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.50
Nodes (3): Folio.UiTests, M1 feature to test map (folio-72m.13), Not covered here

### Community 349 - "CSharpEmitter"
Cohesion: 0.23
Nodes (9): HashSet, IReadOnlyDictionary, IReadOnlyList, string, StringBuilder, CSharpEmitter, RecordDef, SchemaModel (+1 more)

### Community 350 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

### Community 352 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "ThemeService"
Cohesion: 0.15
Nodes (10): Dispatcher, bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme (+2 more)

### Community 357 - "EditorHarness"
Cohesion: 0.20
Nodes (11): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Fact, string, Task, CustomCssTests, Exception (+3 more)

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
Nodes (27): IReadOnlyList, BridgeTextEdits, IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, ContentPolicy, ContentPolicyPayload, ContentRequestRemotePayload (+19 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+7 more)

### Community 364 - "CommandRegistry"
Cohesion: 0.15
Nodes (13): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+5 more)

### Community 365 - ".Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing"
Cohesion: 0.26
Nodes (5): Control, DpiScale, Host, Point, Rect

### Community 366 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 367 - "ShellKeyMap"
Cohesion: 0.21
Nodes (11): FrozenSet, bool, HashSet, int, IReadOnlySet, long, AcceleratorKey, EditorKeyRouter (+3 more)

### Community 368 - "package.json"
Cohesion: 0.12
Nodes (15): engines, node, name, packageManager, private, scripts, build, ci (+7 more)

### Community 369 - "EditorViewState"
Cohesion: 0.23
Nodes (6): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates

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
Cohesion: 0.23
Nodes (7): DirectoryInfo, FileSystemInfo, Dictionary, HashSet, long, DocumentFileResult, DocumentFolderFiles

### Community 377 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 378 - "0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink"
Cohesion: 0.33
Nodes (5): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs)

### Community 379 - "0214. Live preview: render worker, coalesced renders and keyed block patching"
Cohesion: 0.33
Nodes (5): 0214. Live preview: render worker, coalesced renders and keyed block patching, Consequences, Context, Decision, Measurements

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - "ShellTests"
Cohesion: 0.24
Nodes (6): IReadOnlyList, TimeSpan, Bitmap, Fact, Window, ShellTests

### Community 382 - "0217. Bidirectional scroll sync and preview scroll preservation"
Cohesion: 0.33
Nodes (5): 0217. Bidirectional scroll sync and preview scroll preservation, Consequences, Context, Decision, Measurements

### Community 383 - "StatusEncodingButton"
Cohesion: 0.40
Nodes (5): EncodingDisplay, LineEndingDisplay, StatusEncodingButton, StatusLineEndingButton, Button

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
Cohesion: 0.12
Nodes (14): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+6 more)

### Community 392 - "IExternalLauncher"
Cohesion: 0.19
Nodes (7): Uri, ShellExternalLauncher, Uri, IExternalLauncher, ConcurrentQueue, Uri, RecordingLauncher

### Community 393 - "FolioSettings"
Cohesion: 0.30
Nodes (11): double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings, HtmlSettings (+3 more)

### Community 394 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 396 - "BridgeEnums.g.cs"
Cohesion: 0.07
Nodes (33): JsonConverter, JsonSerializerOptions, Type, Direction, DirectionJsonConverter, DirectionWire, ErrorCode, ErrorCodeJsonConverter (+25 more)

### Community 397 - ".Snapshot"
Cohesion: 0.24
Nodes (5): Dictionary, int, List, long, Stall

### Community 398 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.40
Nodes (5): DllImport, Fact, int, Task, EditorFocusTests

### Community 399 - ".DisposeAsync"
Cohesion: 0.27
Nodes (4): ValueTask, ValueTask, ValueTask, ValueTask

### Community 400 - "LargeDocumentTests"
Cohesion: 0.18
Nodes (7): double, Fact, InlineData, int, Task, Theory, LargeDocumentTests

### Community 401 - "syntaxMathText.ts"
Cohesion: 0.29
Nodes (10): eventAt(), mathTextConstruct, resolveMathText(), tokenizeMathText(), between(), data(), sequenceClose(), sequenceOpen() (+2 more)

### Community 402 - ".QueryScheduling"
Cohesion: 0.27
Nodes (4): Competitors, ReadyThreads, State, ReadOnlySpan

### Community 404 - "ApplyEditsReason"
Cohesion: 0.48
Nodes (3): ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire

### Community 405 - "languageIds.ts"
Cohesion: 0.27
Nodes (8): FOLIO_LANGUAGE_IDS, isSupportedLanguageId(), MONACO_LANGUAGE_IDS, PLAIN_TEXT, SUPPORTED, SupportedLanguageId, ADR-0121, formatInfo

### Community 406 - "Fixture"
Cohesion: 0.22
Nodes (8): ActivationWindow, Button, IInputElement, List, Menu, MenuItem, ValueTask, Fixture

### Community 407 - "PreviewContentPolicy"
Cohesion: 0.28
Nodes (7): PageMessagesBefore, Policy, Task, IContentPolicyTarget, PreviewContentPolicy, IReadOnlyList, RecordingTarget

### Community 408 - "Parsers"
Cohesion: 0.36
Nodes (3): JsonElement, Parsers, TryParse

### Community 409 - ".OnAcceleratorKeyPressed"
Cohesion: 0.31
Nodes (4): CoreWebView2AcceleratorKeyPressedEventArgs, int, LibraryImport, KeyState

### Community 410 - "BridgeGenTests"
Cohesion: 0.31
Nodes (4): Fact, InlineData, Theory, BridgeGenTests

### Community 411 - "ThemeCustomCssPayload"
Cohesion: 0.25
Nodes (8): css, type, ThemeCustomCssPayload, css, description, properties, required, type

### Community 412 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 413 - ".Configure"
Cohesion: 0.38
Nodes (3): IEnumerable, Menu, IEnumerable

### Community 414 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 415 - "0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser"
Cohesion: 0.33
Nodes (5): 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser, Alternatives considered, Consequences, Context, Decision

### Community 416 - ".CaptureComposed"
Cohesion: 0.33
Nodes (5): Image, BitmapSource, List, Surface, Window

### Community 417 - "EolKind"
Cohesion: 0.33
Nodes (6): crlf, lf, EolKind, description, enum, type

### Community 418 - "TabEditor"
Cohesion: 0.13
Nodes (11): BitmapSource, bool, CancellationToken, DispatcherTimer, FrameworkElement, IDisposable, ILogger, Task (+3 more)

### Community 419 - ".render"
Cohesion: 0.38
Nodes (6): codeElement(), fontClasses(), lineElement(), plainCode(), splitLines(), tokenElement()

### Community 421 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 422 - "0072. Shell UI tests never send real input to the foreground window"
Cohesion: 0.40
Nodes (4): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision

### Community 423 - "0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits"
Cohesion: 0.33
Nodes (5): 0264. Shiki: JavaScript regex engine in the worker, three themes as CSS variables, size limits, Consequences, Context, Decision, Measurements (2026-12-10, this machine, Edge via Playwright, `tests/e2e/blocks.spec.ts`)

### Community 424 - "0231. The `style` attribute in the preview: property and function allowlists, and paint containment"
Cohesion: 0.40
Nodes (4): 0231. The `style` attribute in the preview: property and function allowlists, and paint containment, Consequences, Context, Decision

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

### Community 429 - "SchemaReader.cs"
Cohesion: 0.15
Nodes (9): Folio.BridgeGen, Exception, SimulatedCrashException, BridgeGenException, EnumDef, MessageDef, PropertyDef, TypeKind (+1 more)

### Community 430 - "enum"
Cohesion: 0.33
Nodes (6): dark, highContrast, light, ThemeMode, enum, type

### Community 431 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 435 - "FakeSurface"
Cohesion: 0.47
Nodes (4): CancellationToken, FrameworkElement, Task, FakeSurface

### Community 437 - "Point"
Cohesion: 0.40
Nodes (3): Point, FakeLocator, LiveLocator

### Community 438 - "0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places"
Cohesion: 0.40
Nodes (4): 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places, Consequences, Context, Decision

### Community 440 - "0235. Content policy bridge messages and the page's typed `request()`"
Cohesion: 0.40
Nodes (4): 0235. Content policy bridge messages and the page's typed `request()`, Consequences, Context, Decision

### Community 442 - "0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page"
Cohesion: 0.40
Nodes (4): 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page, Consequences, Context, Decision

### Community 444 - "0261. Inline math: Pandoc's dollar rules, so prices are not math"
Cohesion: 0.40
Nodes (4): 0261. Inline math: Pandoc's dollar rules, so prices are not math, Consequences, Context, Decision

### Community 445 - "0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes"
Cohesion: 0.40
Nodes (4): 0262. KaTeX options, HTML-only output, the math scope allowlist and error boxes, Consequences, Context, Decision

### Community 446 - "0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded"
Cohesion: 0.40
Nodes (4): 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded, Consequences, Context, Decision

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

### Community 453 - "JsonSerializerContext"
Cohesion: 0.40
Nodes (4): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, SnapJsonContext

### Community 455 - "0245. Minimal page-to-host request helper"
Cohesion: 0.50
Nodes (3): 0245. Minimal page-to-host request helper, Amended at merge (2026-12-10), Decision

### Community 456 - "0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)"
Cohesion: 0.50
Nodes (3): 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`), Decision, Not covered

## Knowledge Gaps
- **1708 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+1703 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **37 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `BridgeSession` connect `BridgeSession` to `TabEditor`, `BridgeEndpoint`, `IUiDispatcher`, `BridgeSessionCustomCssTests`, `IDisposable`, `BridgeRecords.g.cs`, `FakeDialogs`, `BridgeSessionTests`, `CommandRegistry`, `TextDocument`, `EditorViewState`, `PreviewContentPolicy`, `BridgeSessionContentTests`, `PasteImageTests`, `EditorHostContext`, `Folio.Core.Bridge.Protocol`?**
  _High betweenness centrality (0.040) - this node is a cross-community bridge._
- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `Folio.App.Wpf.WebHost`, `TabEditor`, `TabDragTests`, `AutosaveStatusViewModel`, `EditorHostService`, `PasteImageTests`, `WindowViewModel`, `MainWindow`, `IUiDispatcher`, `SessionCoordinator`, `.Create`, `.ApplyEdits`, `.OpenDocumentAsync`, `SessionStore`, `DocumentTabControl`, `.Write`, `.Run`, `TabEditorTests`, `FakeDialogs`, `.Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing`, `TextDocument`, `.NewDocument`, `Folio.Core.Documents`, `DocumentEncoding`?**
  _High betweenness centrality (0.027) - this node is a cross-community bridge._
- **Why does `TextDocument` connect `TextDocument` to `.LoadAsync`, `SessionTypes.cs`, `SessionRestoreTests`, `.RestoreAsync`, `SessionCoordinator`, `.SeedAsync`, `.Create`, `BridgeSession`, `.ApplyEdits`, `SessionStore`, `HotExitBufferFormat`, `StoreRecorder`, `DocumentCodecTests`, `TabEditorTests`, `.ApplyEdits`, `DocumentTabViewModel`, `DocumentFileTests`, `SessionCoordinatorTests`, `DocumentEncoding`?**
  _High betweenness centrality (0.023) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _1708 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
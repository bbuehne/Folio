# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 552 files · ~361,910 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 7943 nodes · 18184 edges · 410 communities (382 shown, 28 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 1862 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `2b5d1f4f`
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
- BridgeEnums.g.cs
- BridgeSessionTests
- EditorHostService
- CurrentUserPipeTests
- FakeModel
- .NewIdentity
- CommandLineParserTests
- WindowViewModel
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- EditorWebView
- envelope.ts
- .RestoreAsync
- SessionCoordinator
- AtomicWriter
- protocol.ts
- client.ts
- RollingFileLoggerProvider
- AppViewModel
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeSession
- BridgeClient
- Folio.Core.Paths
- Folio.Core.Documents
- SettingsSchema
- toHast.ts
- .StartAsync
- .OpenDocumentAsync
- SessionStore
- AutomationEndpoint
- AutomationProtocolTests
- version
- DocumentTabControl
- Folio.Core.Bridge.Protocol
- .Write
- properties
- .Post
- DocumentCodecTests
- .Args
- SettingsViewModel
- Window
- PrimaryShell
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- editorRoundTrip.test.ts
- TextDocument
- DocumentFileTests
- .NewDocument
- AutosaveTests
- main.ts
- BridgeMessages
- docId
- Folio.Core.Session
- CommandPaletteWindow
- Folio.Core.Text
- definitions
- WebViewBridgeTransport
- SessionCoordinatorTests
- .Split
- JumpListTests
- EditorViewState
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
- .Run
- NavigationGuard
- preview.spec.ts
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
- EditorSession
- properties
- TabDragTracker
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- WaitLaunchTests
- UiLatencyProbe
- ForegroundWatcher
- renderer.ts
- SessionRestoreTests
- AppWebEnvironment
- monacoAdapter.ts
- AppPaths
- SnapManifestTests
- IAutomationSurface
- EditorKeyboardTests
- LivePreview
- docId
- .CaptureFrame
- TabDragTests
- .ReadFrameAsync
- .StartWatching
- Window
- SpareWebViewMeasurementTests
- AutomationHost
- WebViewHostWindow
- properties
- InstanceIdentity
- AutosaveStatusViewModel
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- TransferRef
- .WaitForAsync
- ThreadCpuClock
- .Find
- AppPagePolicy
- EditorHostContext
- .WriteAllBytes
- GcPauseRecorder
- FolioApp
- MainWindow
- Folio.App.Wpf.Services
- BackgroundPrimaryProcess
- CommandInvokePayload
- ThemeService
- preview.ts
- AutosaveStatusTests
- .Run
- RecordingLoggerFactory
- PendingRequest
- TextRange
- DialogService
- InstanceServer
- CommandPaletteViewModel
- InstanceClient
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
- Folio.App.Wpf.Tests/TestSupport.cs
- .MakeNonActivating
- patch.ts
- IpcException
- DocFlushResult
- properties
- .IsAppOrigin
- properties
- .StartAsync
- Folio.UiTests
- helpers.ts
- renderer.node.test.ts
- RegionAutomationPeer
- FakeWindowManager
- Selection
- TextEdit
- ShellActivation
- PlacementRect
- processor.ts
- gen-bridge.ts
- scrollMap.ts
- .The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes
- Position
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- index.ts
- construct
- FakeClock
- TabInsertionAdorner
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- .ReadAllBytes
- TabDragDecision
- WindowCapture
- .Only_the_selected_tab_shows_the_accent_bar
- IBridgeTransport
- .Normalize
- CommandPaletteFilter
- SettingsWindowLoadTests
- EditorWebViewOptions
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- .SaveAsAsync
- .ShellRenderedAsync
- EditorHostOptions
- AutomationProtocol
- properties
- InlineDispatcher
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
- .BinaryFixture_LoadAsync_IsRefusedWithDiskHash
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- .GetFileInformationByHandle
- 0200. LaTeX is out of the initial release
- required
- protocolVersion
- required
- IpcProtocol
- Folio.Snap
- enum
- FakeShell
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- syntaxMark.ts
- .Log
- .SeedAsync
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- FolderNotice
- .Format
- Fixture
- required
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- UiThreadMailbox
- tokenizeAbbrDefinition
- TabHost
- Folio.UiTests
- LogLevel
- FolioLogging
- ValueTask
- EolKind
- 0050. Settings schema: sections, defaults, versioning, additive growth
- vite-env.d.ts
- ErrorSource
- FakeSurface
- enum
- Folio.Core.Logging
- ModeToggleButton
- BridgeRecords.g.cs
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- BridgeException
- FolioCommand
- ErrorCode
- ViewMode
- UiResponsiveness
- package.json
- scripts
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
- 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not
- 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off
- 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam
- 0213. Markdown parsing runs in a dedicated Web Worker for the live preview
- enum
- App
- .Map
- 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink
- 0214. Live preview: render worker, coalesced renders and keyed block patching
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- 0217. Bidirectional scroll sync and preview scroll preservation
- StatusEncodingButton
- 0215. `render.completed`, the page render state with a preview, and the preview size threshold
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- 0216. Interim preview link and image policy until sanitization and remote content land
- 0220. Encoding commands: Reopen with Encoding and Save with Encoding
- 0221. Line-ending conversion and the page's model EOL
- ShellDialog
- DocumentObserver
- micromark-util-symbol
- defaultTimeoutMs
- remark-math
- remark-parse
- MainMenu
- OpenRecentMenu
- maxConcurrentTransfers
- maxIdLength
- maxMessageBytes
- maxTransferChars
- transferIdleTimeoutMs
- .Reorder_index_accounts_for_the_tab_leaving_its_old_slot
- mdast-util-from-markdown
- micromark-extension-definition-list
- micromark-util-character
- monaco-editor
- remark-gfm
- unified
- unist-util-visit

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 99 edges
2. `TextDocument` - 82 edges
3. `EditorWebView` - 77 edges
4. `WindowViewModel` - 67 edges
5. `BridgeEndpoint` - 65 edges
6. `AppViewModel` - 64 edges
7. `BridgeSession` - 55 edges
8. `BridgeEndpointTests` - 51 edges
9. `RecentStore` - 50 edges
10. `EditorHostService` - 48 edges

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

## Communities (410 total, 28 thin omitted)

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
Nodes (33): ajv, eslint, @eslint/js, globals, happy-dom, micromark-util-types, @playwright/test, devDependencies (+25 more)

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
Cohesion: 0.29
Nodes (3): ADR-0121, ADR-0133, ADR-0213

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

### Community 58 - "BridgeEnums.g.cs"
Cohesion: 0.08
Nodes (29): JsonConverter, JsonSerializerOptions, Type, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, ChangeOrigin, ChangeOriginJsonConverter (+21 more)

### Community 59 - "BridgeSessionTests"
Cohesion: 0.07
Nodes (33): BlockingCollection, IAsyncDisposable, SendOrPostCallback, SynchronizationContext, ValueTask, Shell, ValueTask, Shell (+25 more)

### Community 60 - "EditorHostService"
Cohesion: 0.05
Nodes (37): Adopted, Created, SpareEditor, bool, Dictionary, DispatcherTimer, EventArgs, ILogger (+29 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.07
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "FakeModel"
Cohesion: 0.04
Nodes (25): fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, EolKind, Selection, TextEdit, TextRange (+17 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.07
Nodes (35): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, Func, int, TaskCompletionSource, Thread (+27 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (13): char, InlineValue, Name, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult (+5 more)

### Community 65 - "WindowViewModel"
Cohesion: 0.05
Nodes (27): Placement, Dispatcher, Size, ITabDropShell, Dictionary, EditorHostService, IReadOnlyList, MainWindow (+19 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.09
Nodes (27): PendingRequest, Action, bool, CancellationToken, CancellationTokenSource, Channel, ConcurrentDictionary, Dictionary (+19 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.13
Nodes (18): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+10 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.07
Nodes (21): CoreWebView2Controller, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, bool, CancellationTokenSource, CoreWebView2, CoreWebView2Environment (+13 more)

### Community 70 - "envelope.ts"
Cohesion: 0.07
Nodes (41): DirectionOf, HostEventType, HostRequestType, KindOf, MAX_TYPE_LENGTH, MessageMeta, MESSAGES, PageEventType (+33 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.19
Nodes (12): Buffer, Session, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+4 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.06
Nodes (28): Document, Problem, ILogger, Task, ShellSession, RecoveredBuffer, CancellationToken, Task (+20 more)

### Community 73 - "AtomicWriter"
Cohesion: 0.20
Nodes (12): IOException, CancellationToken, Exception, FileStream, int, List, ReadOnlySpan, AtomicWriter (+4 more)

### Community 74 - "protocol.ts"
Cohesion: 0.05
Nodes (54): ADR-0024, ADR-0122, ApplyEditsReason, ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload (+46 more)

### Community 75 - "client.ts"
Cohesion: 0.06
Nodes (45): MessageType, BridgeClientOptions, BridgeRequestError, ClientState, DiagnosticLevel, Handler, Held, Pending (+37 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.13
Nodes (14): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, FileStream, int (+6 more)

### Community 77 - "AppViewModel"
Cohesion: 0.07
Nodes (18): bool, CancellationToken, Dictionary, EventArgs, int, IReadOnlyList, List, NotifyCollectionChangedEventArgs (+10 more)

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
Cohesion: 0.08
Nodes (20): ErrorReportPayload, RenderCompletedPayload, TabRenderState, Action, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel (+12 more)

### Community 82 - "BridgeClient"
Cohesion: 0.13
Nodes (12): isMessageType(), pageReceives(), PayloadOf, ResultOf, BridgeClient, isObject(), toRequestError(), serializeEnvelope() (+4 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.09
Nodes (11): Folio.Core.Tests.Ipc, Folio.Core.Tests.Snap, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Paths, Folio.Core.CommandLine, Folio.Core.Ipc, Folio.App.Wpf (+3 more)

### Community 84 - "Folio.Core.Documents"
Cohesion: 0.10
Nodes (16): Folio.ViewModels.Commands, Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.App.Wpf.CommandPalette, Folio.ViewModels.Session, Folio.ViewModels.Autosave, Folio.ViewModels.Shell (+8 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (21): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+13 more)

### Community 86 - "toHast.ts"
Cohesion: 0.18
Nodes (18): collectHeadings(), abbreviationPattern(), addSourcePositions(), alertTitles, blockquoteHandler(), collectAbbreviations(), escapeRegExp(), headingHandler() (+10 more)

### Community 87 - ".StartAsync"
Cohesion: 0.07
Nodes (37): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, DocGetTextResult, ViewReadyPayload, DllImport, Fact, int (+29 more)

### Community 88 - ".OpenDocumentAsync"
Cohesion: 0.13
Nodes (9): Func, CancellationToken, Task, OpenDocumentResult, DocumentTabViewModel, Fact, Task, WindowViewModel (+1 more)

### Community 89 - "SessionStore"
Cohesion: 0.04
Nodes (55): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken, ConditionalWeakTable, DateTime (+47 more)

### Community 90 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (27): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, JsonElement (+19 more)

### Community 91 - "AutomationProtocolTests"
Cohesion: 0.10
Nodes (11): FakeAutomation, IAsyncLifetime, ConcurrentQueue, Fact, InlineData, string, Theory, ValueTask (+3 more)

### Community 92 - "version"
Cohesion: 0.10
Nodes (21): description, $ref, type, DocApplyEditsResult, DocGetTextResult, description, properties, required (+13 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.12
Nodes (12): DependencyProperty, MouseEventArgs, bool, DependencyObject, double, FrameworkElement, ICommand, KeyEventArgs (+4 more)

### Community 94 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.11
Nodes (10): Folio.ViewModels.Tests.Editor, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long, BridgeVersion, HandshakeOutcome (+2 more)

### Community 95 - ".Write"
Cohesion: 0.15
Nodes (9): Id, Encoding, IReadOnlyList, Task, DocumentTabViewModel, Fact, Task, EncodingAndLineEndingTests (+1 more)

### Community 96 - "properties"
Cohesion: 0.07
Nodes (31): code, level, message, type, additionalProperties, description, properties, required (+23 more)

### Community 97 - ".Post"
Cohesion: 0.09
Nodes (16): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+8 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.15
Nodes (5): Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 99 - ".Args"
Cohesion: 0.17
Nodes (11): Fact, Fact, Task, MenuItem, Window, Fact, Fact, Fact (+3 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.09
Nodes (28): AsyncRelayCommand, IAsyncRelayCommand, NumericParse, double, int, long, AutosaveSettings, EditorSettings (+20 more)

### Community 101 - "Window"
Cohesion: 0.05
Nodes (37): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+29 more)

### Community 102 - "PrimaryShell"
Cohesion: 0.12
Nodes (14): DispatcherUnhandledExceptionEventArgs, bool, CancellationToken, DispatcherTimer, ILogger, int, IReadOnlyCollection, IReadOnlyList (+6 more)

### Community 103 - "RecentStore"
Cohesion: 0.11
Nodes (19): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+11 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.17
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+5 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.08
Nodes (27): Message, CancellationToken, IReadOnlyList, Task, IReadOnlyList, Task, ChoiceOption, ChoiceRequest (+19 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.09
Nodes (17): ReadOnlySpan, bool, CancellationToken, Exception, Func, int, IReadOnlyList, SemaphoreSlim (+9 more)

### Community 109 - "editorRoundTrip.test.ts"
Cohesion: 0.17
Nodes (7): { cases }, Eol, LineDocument, NEW_LINE, RoundTripCase, ADR-0034, ADR-0120

### Community 110 - "TextDocument"
Cohesion: 0.06
Nodes (29): Encoder, IncrementalHash, ReadOnlyMemory, DiskState, EncodedDocument, ReadOnlyReason, UnrepresentableCharacter, LineEnding (+21 more)

### Community 111 - "DocumentFileTests"
Cohesion: 0.22
Nodes (5): CancellationToken, Fact, SupportedOSPlatform, Task, DocumentFileTests

### Community 112 - ".NewDocument"
Cohesion: 0.13
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.07
Nodes (26): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+18 more)

### Community 114 - "main.ts"
Cohesion: 0.07
Nodes (26): ViewMode, PAGE_BUILD_ID, ADR-0133, EmitFn, boot(), container, editorPort, layout (+18 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.06
Nodes (36): DocApplyEditsPayload, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult, DocSavedPayload, DocSetOptionsPayload (+28 more)

### Community 116 - "docId"
Cohesion: 0.11
Nodes (18): DocFlushPayload, DocGetTextPayload, ViewStatePayload, description, properties, required, type, description (+10 more)

### Community 117 - "Folio.Core.Session"
Cohesion: 0.14
Nodes (6): Folio.Core.Tests.Session, Folio.Core.Session, Folio.App.Wpf.Interop, AutosaveBlock, DocumentChangeCause, DocumentChangedEventArgs

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.08
Nodes (24): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+16 more)

### Community 119 - "Folio.Core.Text"
Cohesion: 0.16
Nodes (5): Folio.Core.Tests.IO, Folio.Core.Tests.Documents, Folio.Core.IO, Folio.Core.Text, WordCounter

### Community 120 - "definitions"
Cohesion: 0.06
Nodes (33): crlf, dark, editor, event, highContrast, lf, light, preview (+25 more)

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
Cohesion: 0.13
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - "EditorViewState"
Cohesion: 0.25
Nodes (6): EditorViewState, Position, Selection, ViewStatePayload, string, EditorViewStates

### Community 126 - "DocumentEncoding"
Cohesion: 0.13
Nodes (17): DecoderFallback, EncoderFallback, CancellationToken, int, long, ReadOnlySpan, DocumentCodec, DocumentLoadOptions (+9 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.15
Nodes (13): MonitorInfo, PointStruct, int, IReadOnlyList, LibraryImport, MarshalAs, Rect, uint (+5 more)

### Community 128 - "CommandTests"
Cohesion: 0.06
Nodes (23): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+15 more)

### Community 129 - "SnapRunner"
Cohesion: 0.14
Nodes (16): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+8 more)

### Community 130 - "dependencies"
Cohesion: 0.07
Nodes (29): gemoji, github-slugger, hast-util-to-html, mdast-util-definition-list, mdast-util-to-hast, mdast-util-to-markdown, mdast-util-to-string, micromark-util-chunked (+21 more)

### Community 131 - "Task"
Cohesion: 0.14
Nodes (17): CancellationToken, Task, TimeSpan, AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened (+9 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.18
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "Folio.App.Wpf.WebHost"
Cohesion: 0.12
Nodes (9): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure, Grid, EditorHostPanel (+1 more)

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.08
Nodes (14): IDisposable, Fact, Task, EditorWebViewTests, double, int, LargeDocumentTests, Fact (+6 more)

### Community 136 - "NativeMethods"
Cohesion: 0.10
Nodes (13): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+5 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.12
Nodes (10): int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - ".Fixture_SavedUnchanged_IsByteIdentical"
Cohesion: 0.19
Nodes (9): Dictionary, Fact, JsonElement, Lazy, MemberData, Task, Theory, TheoryData (+1 more)

### Community 140 - ".Run"
Cohesion: 0.13
Nodes (13): AutomationHost, CancellationToken, ILogger, Program, UiThreadPriority, Func, string, AutomationLaunchPolicy (+5 more)

### Community 141 - "NavigationGuard"
Cohesion: 0.08
Nodes (17): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, CoreWebView2Settings, CoreWebView2WebMessageReceivedEventArgs, CoreWebView2WebResourceRequestedEventArgs (+9 more)

### Community 142 - "preview.spec.ts"
Cohesion: 0.05
Nodes (30): ADR-0017, ADR-0090, HelloResult, ViewStatePayload, APP_ORIGIN, CONTENT_TYPES, DEFAULT_HELLO, DIST (+22 more)

### Community 143 - "JumpListService"
Cohesion: 0.09
Nodes (18): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+10 more)

### Community 144 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.11
Nodes (13): KeyValuePair, IEnumerable, IReadOnlyCollection, IReadOnlyList, BackgroundPrimaryLaunch, IEnumerable, StringBuilder, WindowsCommandLine (+5 more)

### Community 145 - "SessionJson"
Cohesion: 0.16
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+1 more)

### Community 146 - "AutosaveService"
Cohesion: 0.14
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.05
Nodes (29): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision, 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision (+21 more)

### Community 148 - "SettingsStore"
Cohesion: 0.13
Nodes (16): FileRead, FileSystemWatcher, Action, bool, Func, int, IReadOnlyList, JsonSerializerOptions (+8 more)

### Community 149 - "properties"
Cohesion: 0.07
Nodes (29): edits, highlight, keepScroll, reason, $ref, description, items, type (+21 more)

### Community 150 - ".LoadAsync"
Cohesion: 0.16
Nodes (7): EncodingFitReport, CancellationToken, Fact, InlineData, Task, Theory, EncodingAndLineEndingCommandTests

### Community 151 - ".Update"
Cohesion: 0.15
Nodes (8): Fact, InlineData, JsonNode, JsonObject, Theory, SettingsSchemaTestAccess, SettingsStoreTests, TempSettingsDir

### Community 152 - "pageHost.test.ts"
Cohesion: 0.09
Nodes (16): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+8 more)

### Community 153 - "EditorSession"
Cohesion: 0.12
Nodes (9): DocSavedPayload, EditorSettings, resolveLanguageId(), EditorSession, observed(), PageHostOptions, registerDocumentHandlers(), startPageHost() (+1 more)

### Community 154 - "properties"
Cohesion: 0.06
Nodes (37): DocOpenPayload, type, description, properties, type, properties, properties, description (+29 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.16
Nodes (12): NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction, TabDragTracker (+4 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.06
Nodes (29): Competitors, ReadyThreads, Stall, State, DllImport, int, IntPtr, MarshalAs (+21 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.16
Nodes (10): Process, AutomationElement, CancellationToken, Fact, Process, Task, TimeSpan, Window (+2 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.10
Nodes (15): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+7 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "renderer.ts"
Cohesion: 0.13
Nodes (12): Block, RenderBackend, countLines(), MarkdownRenderer, RenderRequest, RenderResponse, ADR-0213, renderer (+4 more)

### Community 163 - "SessionRestoreTests"
Cohesion: 0.22
Nodes (9): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, Seed (+1 more)

### Community 164 - "AppWebEnvironment"
Cohesion: 0.11
Nodes (16): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+8 more)

### Community 165 - "monacoAdapter.ts"
Cohesion: 0.05
Nodes (33): ADR-0124, ThemeMode, bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf (+25 more)

### Community 166 - "AppPaths"
Cohesion: 0.14
Nodes (12): Folio.Core.Tests.Paths, Func, SpecialFolder, string, AppPaths, Fact, Func, InlineData (+4 more)

### Community 167 - "SnapManifestTests"
Cohesion: 0.08
Nodes (22): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, Fact, InlineData, string, Task, Theory (+14 more)

### Community 168 - "IAutomationSurface"
Cohesion: 0.15
Nodes (12): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+4 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.24
Nodes (7): Fixture, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests, TestEnvironment

### Community 171 - "docId"
Cohesion: 0.06
Nodes (38): altVersionId, baseVersion, blockErrors, changes, content, displayName, docId, durationMs (+30 more)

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
Cohesion: 0.15
Nodes (14): Folio.Core.Tests.Settings, Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func (+6 more)

### Community 176 - "Window"
Cohesion: 0.09
Nodes (21): App.Theme, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Detail, Format.DisplayName, IsDirty, IsExternallyChanged (+13 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.11
Nodes (17): Count, Private, Sample, Task, ValueTask, Action, Dictionary, Fact (+9 more)

### Community 178 - "AutomationHost"
Cohesion: 0.16
Nodes (15): Image, BitmapSource, CancellationToken, Func, ILogger, int, List, MainWindow (+7 more)

### Community 179 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 180 - "properties"
Cohesion: 0.08
Nodes (24): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+16 more)

### Community 181 - "InstanceIdentity"
Cohesion: 0.26
Nodes (5): string, InstanceIdentity, Fact, string, InstanceIdentityTests

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.13
Nodes (11): Detail, ObservableObject, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

### Community 183 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - ".WaitForAsync"
Cohesion: 0.16
Nodes (10): Func, IReadOnlyList, List, object, Task, TimeSpan, EventLog, Fact (+2 more)

### Community 186 - "ThreadCpuClock"
Cohesion: 0.29
Nodes (5): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock

### Community 187 - ".Find"
Cohesion: 0.23
Nodes (6): Fact, TimeSpan, Window, SettingsWindowTests, Bitmap, Window

### Community 188 - "AppPagePolicy"
Cohesion: 0.22
Nodes (7): string, AppPagePolicy, WebMessageVerdict, Fact, InlineData, Theory, AppPagePolicyTests

### Community 189 - "EditorHostContext"
Cohesion: 0.14
Nodes (12): EditorSettings, ForwardedShortcut, HelloResult, ThemeInfo, double, int, string, EditorHostContext (+4 more)

### Community 190 - ".WriteAllBytes"
Cohesion: 0.22
Nodes (7): ICollection, Func, int, ReadOnlySpan, AtomicFile, Fact, AtomicFileTests

### Community 191 - "GcPauseRecorder"
Cohesion: 0.12
Nodes (12): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+4 more)

### Community 192 - "FolioApp"
Cohesion: 0.17
Nodes (8): AutomationElement, int, IReadOnlyList, string, TimeSpan, FolioApp, ProcessResult, UIA3Automation

### Community 193 - "MainWindow"
Cohesion: 0.10
Nodes (11): CancelEventArgs, bool, Button, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task (+3 more)

### Community 194 - "Folio.App.Wpf.Services"
Cohesion: 0.11
Nodes (9): Folio.App.Wpf.Services, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs, Folio.Core.Recent, Action, Task, WpfUiDispatcher (+1 more)

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+4 more)

### Community 196 - "CommandInvokePayload"
Cohesion: 0.12
Nodes (18): chord, commandId, type, type, type, description, properties, required (+10 more)

### Community 197 - "ThemeService"
Cohesion: 0.18
Nodes (9): bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme, FakeTheme (+1 more)

### Community 198 - "preview.ts"
Cohesion: 0.13
Nodes (16): RenderCompletedPayload, PatchStats, DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, exceedsUtf8Bytes(), formatBytes(), InFlight, PreviewDocument (+8 more)

### Community 199 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 200 - ".Run"
Cohesion: 0.15
Nodes (12): Color, Int32Rect, NativeRect, BitmapSource, CancellationToken, Fact, FrameworkElement, NativeRect (+4 more)

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "PendingRequest"
Cohesion: 0.20
Nodes (8): CancellationTokenRegistration, ITimer, TaskCompletionSource, TimeSpan, IncomingItem, PendingRequest, TransferTimeoutItem, WorkItem

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "DialogService"
Cohesion: 0.35
Nodes (4): IReadOnlyList, IReadOnlyList, Task, DialogService

### Community 205 - "InstanceServer"
Cohesion: 0.18
Nodes (11): Action, CancellationTokenSource, ConcurrentDictionary, Exception, int, NamedPipeServerStream, OpenRequestHandler, string (+3 more)

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.15
Nodes (9): CommandPaletteWindowPresenter, Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory (+1 more)

### Community 207 - "InstanceClient"
Cohesion: 0.11
Nodes (24): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+16 more)

### Community 208 - ".CreateRestored"
Cohesion: 0.16
Nodes (11): FrozenDictionary, IReadOnlyList, FormatInfo, ViewMode, Guid, FileTypeFilter, InlineData, Theory (+3 more)

### Community 209 - "EditorHelpersTests"
Cohesion: 0.12
Nodes (11): Dictionary, IEnumerable, IReadOnlyList, EditorShortcuts, Column, Line, LfText, Fact (+3 more)

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "ScrollSync"
Cohesion: 0.13
Nodes (7): EditorScrollSurface, Expectation, ScrollSurface, ScrollSync, ScrollSyncOptions, Side, ADR-0217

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
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

### Community 218 - "Folio.App.Wpf.Tests/TestSupport.cs"
Cohesion: 0.16
Nodes (5): Task, WpfClipboard, Task, IClipboard, NullClipboard

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 220 - "patch.ts"
Cohesion: 0.17
Nodes (14): LightNode, allowedAttribute(), buildNode(), delta(), FORBIDDEN_TAGS, MissingBlockError, MountedBlock, patchBlocks() (+6 more)

### Community 221 - "IpcException"
Cohesion: 0.21
Nodes (12): Exception, DocumentEncodingException, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException (+4 more)

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "properties"
Cohesion: 0.11
Nodes (18): description, $ref, RenderCompletedPayload, ViewReadyPayload, description, type, blockErrors, durationMs (+10 more)

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "properties"
Cohesion: 0.15
Nodes (13): type, HelloResult, description, properties, type, description, type, buildId (+5 more)

### Community 226 - ".StartAsync"
Cohesion: 0.45
Nodes (4): CancellationToken, Fact, Task, SingleInstanceTests

### Community 227 - "Folio.UiTests"
Cohesion: 0.07
Nodes (13): Folio.UiTests, EditorTests, CancellationToken, Window, EncodingStatusTests, LaunchSmokeTests, PreviewTests, Window (+5 more)

### Community 228 - "helpers.ts"
Cohesion: 0.25
Nodes (13): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+5 more)

### Community 229 - "renderer.node.test.ts"
Cohesion: 0.18
Nodes (12): ADR-0216, applyPreviewUrlPolicy(), isInlineImage(), isSafeHref(), LINK_SCHEMES, ADR-0212, urlScheme(), visitElements() (+4 more)

### Community 230 - "RegionAutomationPeer"
Cohesion: 0.18
Nodes (6): AutomationControlType, AutomationPeer, Border, FrameworkElementAutomationPeer, Region, RegionAutomationPeer

### Community 231 - "FakeWindowManager"
Cohesion: 0.27
Nodes (7): From, DocumentTabViewModel, List, Tab, WindowViewModel, FakeWindowManager, To

### Community 232 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 233 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 234 - "ShellActivation"
Cohesion: 0.32
Nodes (3): Window, ShellActivation, SettingsWindowPresenter

### Community 235 - "PlacementRect"
Cohesion: 0.14
Nodes (9): IReadOnlyList, Point, Vector, TabDropHandler, IReadOnlyList, PlacementRect, IReadOnlyList, Fact (+1 more)

### Community 236 - "processor.ts"
Cohesion: 0.15
Nodes (20): Subscript, Superscript, parser, remarkFolioSyntax(), serializeDefaults, serializeMdast(), ADR-0030, abbrFromMarkdown() (+12 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "scrollMap.ts"
Cohesion: 0.20
Nodes (9): Anchor, buildScrollMap(), interpolate(), lineForY(), MapPoint, ScrollMap, ADR-0212, ADR-0217 (+1 more)

### Community 239 - ".The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes"
Cohesion: 0.37
Nodes (6): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func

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
Cohesion: 0.18
Nodes (13): ParseResult, ADR-0030, FrontMatter, HeadingInfo, readFrontMatter(), markdownExtensions, parseMdast(), SerializeOptions (+5 more)

### Community 247 - "construct"
Cohesion: 0.47
Nodes (4): construct(), escape(), inside(), open()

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

### Community 253 - "TabDragDecision"
Cohesion: 0.18
Nodes (8): Control, DpiScale, Host, Point, Vector, TabDragCompletedEventArgs, TabDragDecision, Rect

### Community 254 - "WindowCapture"
Cohesion: 0.36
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

### Community 259 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 260 - "EditorWebViewOptions"
Cohesion: 0.25
Nodes (10): CancellationToken, Action, CancellationToken, Func, TimeSpan, ValueTask, EditorWebViewOptions, DocOpenPayload (+2 more)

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

### Community 268 - ".SaveAsAsync"
Cohesion: 0.29
Nodes (7): CancellationToken, int, SafeFileHandle, Task, DocumentFile, SaveResult, CancellationToken

### Community 269 - ".ShellRenderedAsync"
Cohesion: 0.57
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 270 - "EditorHostOptions"
Cohesion: 0.32
Nodes (6): Func, int, string, TimeSpan, EditorHostOptions, ViewLabel

### Community 271 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 272 - "properties"
Cohesion: 0.25
Nodes (8): const, description, type, ProtocolConstants, chunkChars, description, properties, type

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

### Community 313 - "blocks.ts"
Cohesion: 0.24
Nodes (12): attributeOf(), blockKey(), cyrb53(), LightElement, lightOf(), LightText, numberAttr(), serialize() (+4 more)

### Community 314 - "enum"
Cohesion: 0.29
Nodes (7): host, redo, undo, user, enum, type, ChangeOrigin

### Community 315 - "ShellFeatureTests"
Cohesion: 0.27
Nodes (6): AutomationElement, CancellationToken, string, Task, Window, ShellFeatureTests

### Community 316 - "nodes.ts"
Cohesion: 0.14
Nodes (14): ADR-0210, AbbrDefinition, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap (+6 more)

### Community 317 - "WpfUiThread"
Cohesion: 0.25
Nodes (5): Dispatcher, Func, Task, Thread, WpfUiThread

### Community 318 - ".BinaryFixture_LoadAsync_IsRefusedWithDiskHash"
Cohesion: 0.20
Nodes (4): Task, Lazy, TempDirectory, TestFiles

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

### Community 323 - ".GetFileInformationByHandle"
Cohesion: 0.23
Nodes (8): ByHandleFileInformation, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation, FileLinks

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 326 - "protocolVersion"
Cohesion: 0.18
Nodes (11): HelloPayload, description, properties, type, $ref, page, protocolVersion, const (+3 more)

### Community 327 - "required"
Cohesion: 0.25
Nodes (9): buildId, forwardedShortcuts, locale, page, protocolVersion, settings, theme, required (+1 more)

### Community 328 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 329 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 330 - "enum"
Cohesion: 0.29
Nodes (7): debug, error, info, warn, LogLevel, enum, type

### Community 331 - "FakeShell"
Cohesion: 0.18
Nodes (10): CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion, CancellationToken, Channel (+2 more)

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "syntaxMark.ts"
Cohesion: 0.21
Nodes (10): Mark, eventAt(), handleMark, markConstruct, resolveAllMark(), size(), tokenizeMark(), more() (+2 more)

### Community 334 - ".Log"
Cohesion: 0.22
Nodes (7): EventId, Exception, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 335 - ".SeedAsync"
Cohesion: 0.36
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

### Community 341 - ".Format"
Cohesion: 0.36
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 342 - "Fixture"
Cohesion: 0.22
Nodes (8): ActivationWindow, Button, IInputElement, List, Menu, MenuItem, ValueTask, Fixture

### Community 343 - "required"
Cohesion: 0.25
Nodes (8): chunkChars, defaultTimeoutMs, maxConcurrentTransfers, maxIdLength, maxMessageBytes, maxTransferChars, transferIdleTimeoutMs, required

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - "UiThreadMailbox"
Cohesion: 0.10
Nodes (12): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, int, LibraryImport, KeyState, Action, ConcurrentQueue, Dispatcher (+4 more)

### Community 346 - "tokenizeAbbrDefinition"
Cohesion: 0.31
Nodes (8): tokenizeAbbrDefinition(), end(), label(), labelEscape(), space(), spaceBefore(), value(), valueStart()

### Community 347 - "TabHost"
Cohesion: 0.22
Nodes (10): CloseTab, Window.ActiveTab, Window.Tabs, Window.Tabs.Count, StatusBarHost, TabHost, ViewToolbar, VisibleWhen (+2 more)

### Community 348 - "Folio.UiTests"
Cohesion: 0.50
Nodes (3): Folio.UiTests, M1 feature to test map (folio-72m.13), Not covered here

### Community 349 - "LogLevel"
Cohesion: 0.48
Nodes (3): LogLevel, LogLevelJsonConverter, LogLevelWire

### Community 350 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

### Community 352 - "EolKind"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, DocSetOptionsPayload

### Community 353 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 356 - "ErrorSource"
Cohesion: 0.48
Nodes (3): ErrorSource, ErrorSourceJsonConverter, ErrorSourceWire

### Community 358 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 359 - "Folio.Core.Logging"
Cohesion: 0.12
Nodes (8): Folio.Core.Tests.Logging, Folio.Core.Logging, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, LogPrivacy

### Community 360 - "ModeToggleButton"
Cohesion: 0.29
Nodes (4): EventArgs, ICommand, ModeToggleButton, ToggleButton

### Community 361 - "BridgeRecords.g.cs"
Cohesion: 0.11
Nodes (18): IReadOnlyList, BridgeTextEdits, IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload (+10 more)

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "BridgeException"
Cohesion: 0.33
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 364 - "FolioCommand"
Cohesion: 0.08
Nodes (23): EventArgs, ICommand, DelegateCommand, CancellationToken, Dictionary, Exception, Func, IReadOnlyList (+15 more)

### Community 365 - "ErrorCode"
Cohesion: 0.39
Nodes (3): ErrorCode, ErrorCodeJsonConverter, ErrorCodeWire

### Community 366 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 368 - "package.json"
Cohesion: 0.25
Nodes (7): engines, node, name, packageManager, private, type, version

### Community 369 - "scripts"
Cohesion: 0.25
Nodes (8): scripts, build, ci, gen:bridge, lint, test, test:e2e, typecheck

### Community 370 - "0021. Remote content in user HTML: blocked by default, one-click allow per document"
Cohesion: 0.29
Nodes (6): 0021. Remote content in user HTML: blocked by default, one-click allow per document, Alternatives considered, Consequences, Context, Decision, References

### Community 371 - "0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not"
Cohesion: 0.29
Nodes (6): 0210. Markdown module plugin set: maintained remark packages where they exist, small in-repo extensions where they do not, Alternatives considered, Consequences, Context, Decision, References

### Community 372 - "0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off"
Cohesion: 0.29
Nodes (6): 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off, Alternatives considered, Consequences, Context, Decision, References

### Community 373 - "0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam"
Cohesion: 0.29
Nodes (6): 0212. Markdown hast stages: source-position attributes, ids, raw HTML policy and the sanitizer seam, Alternatives considered, Consequences, Context, Decision, References

### Community 374 - "0213. Markdown parsing runs in a dedicated Web Worker for the live preview"
Cohesion: 0.29
Nodes (6): 0213. Markdown parsing runs in a dedicated Web Worker for the live preview, Alternatives considered, Consequences, Context, Decision, References

### Community 375 - "enum"
Cohesion: 0.29
Nodes (7): acceptHunk, eolChange, reload, revert, enum, type, ApplyEditsReason

### Community 376 - "App"
Cohesion: 0.29
Nodes (4): Application, ILogger, string, App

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

### Community 381 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.40
Nodes (4): MouseButton, Fact, UIElement, DocumentTabControlTests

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

### Community 389 - "ShellDialog"
Cohesion: 0.40
Nodes (3): object, DialogButton, ShellDialog

### Community 392 - "defaultTimeoutMs"
Cohesion: 0.50
Nodes (4): const, description, type, defaultTimeoutMs

### Community 397 - "maxConcurrentTransfers"
Cohesion: 0.50
Nodes (4): const, description, type, maxConcurrentTransfers

### Community 398 - "maxIdLength"
Cohesion: 0.50
Nodes (4): const, description, type, maxIdLength

### Community 399 - "maxMessageBytes"
Cohesion: 0.50
Nodes (4): const, description, type, maxMessageBytes

### Community 400 - "maxTransferChars"
Cohesion: 0.50
Nodes (4): const, description, type, maxTransferChars

### Community 401 - "transferIdleTimeoutMs"
Cohesion: 0.50
Nodes (4): transferIdleTimeoutMs, const, description, type

## Knowledge Gaps
- **1420 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+1415 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **28 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `.SaveAsAsync`, `TabDragTests`, `AutosaveStatusViewModel`, `EditorHostService`, `WindowViewModel`, `MainWindow`, `AppViewModel`, `.CreateRestored`, `BridgeSession`, `.ApplyEdits`, `Folio.Core.Documents`, `.OpenDocumentAsync`, `SessionStore`, `DocumentTabControl`, `.Write`, `.Post`, `PrimaryShell`, `TabEditorTests`, `FakeDialogs`, `PlacementRect`, `TextDocument`, `.NewDocument`, `Folio.Core.Session`, `TabDragDecision`, `DocumentEncoding`?**
  _High betweenness centrality (0.048) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `SpareEditorTests`, `IDisposable`, `JumpListService`, `AutosaveService`, `SettingsStore`, `AutosaveStatusViewModel`, `WindowViewModel`, `ThemeService`, `SessionCoordinator`, `Folio.Core.Documents`, `.OpenDocumentAsync`, `Folio.App.Wpf.Tests/TestSupport.cs`, `.Post`, `SettingsViewModel`, `PrimaryShell`, `RecentStore`, `FakeDialogs`, `FolioCommand`, `AutosaveTests`?**
  _High betweenness centrality (0.033) - this node is a cross-community bridge._
- **Why does `Folio.Core.Ipc` connect `Folio.Core.Paths` to `FolioApp`, `SnapRunner`, `Task`, `SnapManifestTests`, `IpcProtocol`, `FakeShell`, `.ReadFrameAsync`, `InstanceClient`, `AutomationProtocol`, `AutomationEndpoint`, `IpcException`, `.NewIdentity`?**
  _High betweenness centrality (0.029) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _1420 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
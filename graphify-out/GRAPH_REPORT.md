# Graph Report - Folio  (2026-12-09)

## Corpus Check
- 488 files · ~310,896 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 7119 nodes · 16229 edges · 356 communities (339 shown, 17 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 1691 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `080dfb65`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Build Spec: Folio, a Windows document viewer/editor
- Folio.UiTests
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
- main.ts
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
- 0021. Remote content in user HTML: blocked by default, one-click allow per document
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
- .WriteAllBytes
- protocol.ts
- client.test.ts
- RollingFileLoggerProvider
- AppViewModel
- BridgeEndpointTests
- RecentStoreTests
- .ApplyEdits
- BridgeSession
- BridgeClient
- Folio.Core.Paths
- Folio.ViewModels.Shell
- SettingsSchema
- AutomationEndpoint
- EditorHarness
- WindowViewModelTests
- SessionStore
- InstanceClient
- AutomationProtocolTests
- properties
- DocumentTabControl
- Folio.Core.Bridge.Protocol
- FolioCommand
- properties
- IUiDispatcher
- DocumentCodecTests
- .Args
- SettingsViewModel
- Window
- PrimaryShell
- RecentStore
- TabEditorTests
- .WaitForResponseAsync
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- FakeModel
- TextDocument
- DocumentFileTests
- .NewDocument
- AutosaveTests
- .Create
- BridgeMessages
- docId
- .Create
- CommandPaletteWindow
- Folio.Core.Documents
- definitions
- WebViewBridgeTransport
- SessionCoordinatorTests
- .Split
- JumpListTests
- BridgeRecords.g.cs
- DocumentEncoding
- MonitorInterop
- CommandTests
- SnapRunner
- FolioApp
- Task
- SpareEditorTests
- Folio.App.Wpf.Tests.Infrastructure
- UiThreadMonitor
- IDisposable
- NativeMethods
- properties
- BridgeContractTests
- .LoadAsync
- .Run
- NavigationGuard
- harness.ts
- JumpListService
- BackgroundPrimaryLaunchTests
- SessionJson
- AutosaveService
- decisions/README.md
- SettingsStore
- properties
- .FlushAsync
- .Update
- transport.ts
- EditorSession
- properties
- TabDragTracker
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- WaitLaunchTests
- UiLatencyProbe
- ForegroundWatcher
- kind
- .CopyFixture
- AppWebEnvironment
- grammars.ts
- .Resolve
- SnapManifest.cs
- IAutomationSurface
- NativeStack
- .CreateKeyBindings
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
- AppPaths
- AutosaveStatusViewModel
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- TransferRef
- SuspensionTests
- ThreadCpuClock
- .Find
- AppPagePolicy
- EditorHostContext
- SessionTypes.cs
- GcPauseRecorder
- SnapManifestTests
- MainWindow
- Folio.App.Wpf.Services
- BackgroundPrimaryProcess
- CommandInvokePayload
- ThemeService
- .RequestAsync
- AutosaveStatusTests
- AutomationCaptureTests
- RecordingLoggerFactory
- PendingRequest
- TextRange
- DialogService
- InstanceServer
- CommandPaletteViewModel
- Position
- .CreateRestored
- EditorHelpersTests
- BrowserFreezer
- ForeignPipeTests
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- RecentStoreOptions
- TestApp
- .MakeNonActivating
- Folio.App.Wpf.Interop
- IpcException
- DocFlushResult
- .Decode
- .IsAppOrigin
- properties
- FakeTimeProvider
- enum
- IClipboard
- IAutomationHandler
- RegionAutomationPeer
- FakeWindowManager
- Selection
- TextEdit
- ShellActivation
- .FitTo
- Gesture
- gen-bridge.ts
- protocolVersion
- .The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes
- .QueryScheduling
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- .TearOffPlacement
- DllImport
- FakeClock
- TabInsertionAdorner
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- .ReadAllBytes
- required
- WindowCapture
- .Only_the_selected_tab_shows_the_accent_bar
- IBridgeTransport
- .Normalize
- CommandPaletteFilter
- SettingsWindowLoadTests
- .ParseArgs
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- required
- .ShellRenderedAsync
- EditorHostOptions
- AutomationProtocol
- properties
- TabHost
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
- 0050. Settings schema: sections, defaults, versioning, additive growth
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
- enum
- enum
- App
- .Map
- WpfUiThread
- TempDirectory
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0200. LaTeX is out of the initial release
- .CaptureComposed
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- WpfUiDispatcher
- IpcProtocol
- Folio.Snap
- 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme
- 0072. Shell UI tests never send real input to the foreground window
- 0163. Settings and autosave are attached to `AppViewModel` after construction
- 0182. Prune the recent list after first paint, on the thread pool
- InlineDispatcher
- ConnectedPair
- 0160. Autosave: quiet delay, same save path, never over disk changes
- 0161. The settings window applies changes immediately
- 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside
- 0164. Settings window tests and screenshots
- FolderNotice
- defaultTimeoutMs
- maxConcurrentTransfers
- maxIdLength
- maxMessageBytes
- maxTransferChars
- transferIdleTimeoutMs
- .Reorder_index_accounts_for_the_tab_leaving_its_old_slot
- Folio.UiTests
- .Closing_a_dirty_tab_follows_the_prompt_answer
- TempDir
- ValueTask
- OpenRecentMenu
- StatusBarHost
- vite-env.d.ts

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 82 edges
2. `TextDocument` - 76 edges
3. `WindowViewModel` - 67 edges
4. `EditorWebView` - 66 edges
5. `BridgeEndpoint` - 65 edges
6. `AppViewModel` - 64 edges
7. `BridgeEndpointTests` - 51 edges
8. `RecentStore` - 50 edges
9. `BridgeSession` - 49 edges
10. `EditorHostService` - 48 edges

## Surprising Connections (you probably didn't know these)
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `TabDragTests` --references--> `TabStripTarget`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Controls/TabDragTracker.cs
- `TestEnvironment` --references--> `AppWebEnvironment`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/Infrastructure/WebHostHarness.cs → src/Folio.App.Wpf/WebHost/AppWebEnvironment.cs
- `EditorHarness` --references--> `EditorWebView`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/Infrastructure/WebHostHarness.cs → src/Folio.App.Wpf/WebHost/EditorWebView.cs
- `BridgeTestPage` --references--> `BridgeEndpoint`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/Editor/BridgeTestPage.cs → src/Folio.Core/Bridge/BridgeEndpoint.cs

## Import Cycles
- None detected.

## Communities (356 total, 17 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.05
Nodes (36): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+28 more)

### Community 2 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.07
Nodes (27): Folio, 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats (+19 more)

### Community 3 - "Folio.UiTests"
Cohesion: 0.07
Nodes (17): Folio.UiTests, ExitCode, ImageStats, StdErr, StdOut, EditorTests, ProcessResult, LaunchSmokeTests (+9 more)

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
Cohesion: 0.05
Nodes (43): ajv, eslint, @eslint/js, globals, happy-dom, monaco-editor, @playwright/test, dependencies (+35 more)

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

### Community 24 - "main.ts"
Cohesion: 0.08
Nodes (30): ADR-0123, ForwardedShortcut, PAGE_BUILD_ID, ADR-0133, buildShortcutTable(), chordOf(), clampZoom(), installKeyboardRouter() (+22 more)

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 26 - "Third-Party Notices"
Cohesion: 0.50
Nodes (3): Development and test only (not shipped), License rule, Third-Party Notices

### Community 29 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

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

### Community 47 - "0021. Remote content in user HTML: blocked by default, one-click allow per document"
Cohesion: 0.29
Nodes (6): 0021. Remote content in user HTML: blocked by default, one-click allow per document, Alternatives considered, Consequences, Context, Decision, References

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
Cohesion: 0.05
Nodes (46): JsonConverter, JsonSerializerOptions, Type, ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, ChangeOrigin, ChangeOriginJsonConverter (+38 more)

### Community 59 - "BridgeSessionTests"
Cohesion: 0.07
Nodes (33): BlockingCollection, IAsyncDisposable, SendOrPostCallback, SynchronizationContext, ValueTask, Shell, ValueTask, Shell (+25 more)

### Community 60 - "EditorHostService"
Cohesion: 0.05
Nodes (40): Adopted, Created, Grid, SpareEditor, EditorHostPanel, bool, CancellationToken, Dictionary (+32 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.07
Nodes (29): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+21 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.05
Nodes (24): ADR-0124, MonacoContentChange, EolKind, Selection, TextRange, ThemeInfo, ThemeMode, createMonacoEditorPort() (+16 more)

### Community 63 - ".NewIdentity"
Cohesion: 0.07
Nodes (33): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, string, InstanceIdentity, Func, int (+25 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (13): char, InlineValue, Name, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult (+5 more)

### Community 65 - "WindowViewModel"
Cohesion: 0.05
Nodes (26): Placement, Dispatcher, Size, ITabDropShell, Dictionary, EditorHostService, MainWindow, Point (+18 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.08
Nodes (29): EventSubscription, RequestHandler, bool, CancellationToken, CancellationTokenSource, Channel, ConcurrentDictionary, Dictionary (+21 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.12
Nodes (21): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+13 more)

### Community 68 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 69 - "EditorWebView"
Cohesion: 0.06
Nodes (31): CoreWebView2Controller, CoreWebView2MoveFocusRequestedEventArgs, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, DependencyPropertyChangedEventArgs, Action, bool (+23 more)

### Community 70 - "client.ts"
Cohesion: 0.06
Nodes (52): DirectionOf, HostEventType, HostRequestType, KindOf, MAX_TYPE_LENGTH, MessageMeta, MESSAGES, MessageType (+44 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.20
Nodes (11): Buffer, Session, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+3 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.07
Nodes (23): Document, IReadOnlySet, Problem, RecoveredBuffer, CancellationToken, Task, ISessionPersistence, AppViewModel (+15 more)

### Community 73 - ".WriteAllBytes"
Cohesion: 0.08
Nodes (27): ByHandleFileInformation, ICollection, IOException, CancellationToken, Exception, FileStream, int, List (+19 more)

### Community 74 - "protocol.ts"
Cohesion: 0.05
Nodes (46): ADR-0024, ADR-0122, ApplyEditsReason, ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload (+38 more)

### Community 75 - "client.test.ts"
Cohesion: 0.07
Nodes (37): DiagnosticLevel, fromMonacoChanges(), MonacoRange, ADR-0049, TransferChunk, TransferRef, isHigh(), isLow() (+29 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.06
Nodes (31): DateOnly, FileInfo, ILoggerProvider, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions (+23 more)

### Community 77 - "AppViewModel"
Cohesion: 0.07
Nodes (21): bool, CancellationToken, Dictionary, EventArgs, Func, int, IReadOnlyList, List (+13 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.19
Nodes (9): CancellationToken, Dictionary, Fact, InlineData, int, List, Task, Theory (+1 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.17
Nodes (8): byte, CancellationToken, DocumentTabViewModel, Fact, Task, TaskCompletionSource, DocumentTabViewModelTests, HeldSave

### Community 81 - "BridgeSession"
Cohesion: 0.08
Nodes (20): Action, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel, EventArgs, ILogger, int (+12 more)

### Community 82 - "BridgeClient"
Cohesion: 0.09
Nodes (23): isMessageType(), pageReceives(), PayloadOf, ResultOf, BridgeClient, isObject(), toRequestError(), serializeEnvelope() (+15 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.07
Nodes (15): Folio.Core.Tests.Ipc, Folio.Core.Tests.Snap, Folio.Core.Tests.CommandLine, Folio.Snap, Folio.Core.Paths, Folio.Core.Tests.Logging, Folio.Core.Logging, Folio.Core.CommandLine (+7 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.08
Nodes (15): Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Autosave, Folio.ViewModels.Shell, Folio.Core.Settings, Folio.ViewModels.Documents, Folio.Core.Tests.Settings (+7 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (21): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+13 more)

### Community 86 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (30): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, int (+22 more)

### Community 87 - "EditorHarness"
Cohesion: 0.09
Nodes (26): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Action, CancellationToken, Exception, Func, JsonElement (+18 more)

### Community 88 - "WindowViewModelTests"
Cohesion: 0.15
Nodes (7): CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.10
Nodes (26): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken, ConditionalWeakTable, DateTime (+18 more)

### Community 90 - "InstanceClient"
Cohesion: 0.12
Nodes (21): ClientPid, Request, bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream (+13 more)

### Community 91 - "AutomationProtocolTests"
Cohesion: 0.10
Nodes (11): FakeAutomation, IAsyncLifetime, ConcurrentQueue, Fact, InlineData, string, Theory, ValueTask (+3 more)

### Community 92 - "properties"
Cohesion: 0.05
Nodes (42): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+34 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.10
Nodes (16): Control, DependencyProperty, DpiScale, Host, MouseEventArgs, bool, DependencyObject, double (+8 more)

### Community 94 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.09
Nodes (16): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long (+8 more)

### Community 95 - "FolioCommand"
Cohesion: 0.07
Nodes (23): EventArgs, ICommand, DelegateCommand, CancellationToken, Dictionary, Exception, Func, IReadOnlyList (+15 more)

### Community 96 - "properties"
Cohesion: 0.05
Nodes (41): code, level, message, source, type, additionalProperties, description, properties (+33 more)

### Community 97 - "IUiDispatcher"
Cohesion: 0.06
Nodes (24): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+16 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (6): Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - ".Args"
Cohesion: 0.17
Nodes (11): IReadOnlyList, TimeSpan, Fact, AutomationElement, CancellationToken, Fact, string, Task (+3 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.09
Nodes (28): AsyncRelayCommand, IAsyncRelayCommand, NumericParse, double, int, long, AutosaveSettings, EditorSettings (+20 more)

### Community 101 - "Window"
Cohesion: 0.05
Nodes (36): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+28 more)

### Community 102 - "PrimaryShell"
Cohesion: 0.07
Nodes (24): DispatcherUnhandledExceptionEventArgs, bool, CancellationToken, DispatcherTimer, ILogger, int, IReadOnlyCollection, IReadOnlyList (+16 more)

### Community 103 - "RecentStore"
Cohesion: 0.13
Nodes (16): JsonArray, bool, CancellationToken, int, IReadOnlyList, JsonObject, List, long (+8 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.17
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+5 more)

### Community 105 - ".WaitForResponseAsync"
Cohesion: 0.09
Nodes (21): BridgeDiagnostic, IReadOnlyDictionary, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList (+13 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.10
Nodes (21): Message, CancellationToken, IReadOnlyList, Task, CloseGuard, IReadOnlyList, Task, ConfirmRequest (+13 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.16
Nodes (7): IReadOnlyList, List, StringBuilder, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.12
Nodes (15): SaveResult, bool, CancellationToken, Exception, Func, int, IReadOnlyList, SemaphoreSlim (+7 more)

### Community 109 - "FakeModel"
Cohesion: 0.08
Nodes (12): TextEdit, { cases }, Eol, LineDocument, NEW_LINE, RoundTripCase, ADR-0034, ADR-0120 (+4 more)

### Community 110 - "TextDocument"
Cohesion: 0.11
Nodes (14): Encoder, IncrementalHash, DiskState, ReadOnlyReason, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle (+6 more)

### Community 111 - "DocumentFileTests"
Cohesion: 0.22
Nodes (5): CancellationToken, Fact, SupportedOSPlatform, Task, DocumentFileTests

### Community 112 - ".NewDocument"
Cohesion: 0.14
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.23
Nodes (11): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+3 more)

### Community 114 - ".Create"
Cohesion: 0.16
Nodes (8): SettingsHarness, Fact, Func, InlineData, JsonNode, Task, Theory, SettingsViewModelTests

### Community 115 - "BridgeMessages"
Cohesion: 0.07
Nodes (34): DocApplyEditsPayload, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult, DocSavedPayload, DocSetOptionsPayload (+26 more)

### Community 116 - "docId"
Cohesion: 0.06
Nodes (36): docId, seq, state, surface, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewReadyPayload (+28 more)

### Community 117 - ".Create"
Cohesion: 0.12
Nodes (12): int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact, InlineData, MemberData (+4 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.08
Nodes (24): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+16 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.11
Nodes (9): Folio.Core.Tests.IO, Folio.Core.Tests.Session, Folio.ViewModels.Session, Folio.Core.Tests.Documents, Folio.Core.Session, Folio.Core.IO, Folio.Core.Text, Folio.Core.Documents (+1 more)

### Community 120 - "definitions"
Cohesion: 0.06
Nodes (34): crlf, dark, editor, highContrast, lf, light, preview, raw (+26 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.11
Nodes (19): Action, bool, CancellationToken, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func (+11 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.17
Nodes (8): SessionRestoreResult, IReadOnlyList, CancellationToken, Fact, Guid, IReadOnlyList, Task, SessionCoordinatorTests

### Community 123 - ".Split"
Cohesion: 0.15
Nodes (14): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+6 more)

### Community 124 - "JumpListTests"
Cohesion: 0.14
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - "BridgeRecords.g.cs"
Cohesion: 0.10
Nodes (23): IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload, DocFlushPayload, DocFlushResult (+15 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.12
Nodes (16): DecoderFallback, EncoderFallback, Encoding, CancellationToken, int, long, ReadOnlySpan, DocumentCodec (+8 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.10
Nodes (18): MonitorInfo, PointStruct, FrameworkElement, Rect, int, IReadOnlyList, LibraryImport, MarshalAs (+10 more)

### Community 128 - "CommandTests"
Cohesion: 0.16
Nodes (4): Fact, string, Task, CommandTests

### Community 129 - "SnapRunner"
Cohesion: 0.15
Nodes (15): CancellationToken, IReadOnlyList, string, Task, RestoreNoticeSeeder, SnapShot, CancellationToken, Dictionary (+7 more)

### Community 130 - "FolioApp"
Cohesion: 0.15
Nodes (12): MenuItem, Fact, AutomationElement, Func, string, Window, FolioApp, Window (+4 more)

### Community 131 - "Task"
Cohesion: 0.19
Nodes (13): AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, Exception, int (+5 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.18
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "Folio.App.Wpf.Tests.Infrastructure"
Cohesion: 0.17
Nodes (6): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.10
Nodes (15): IDisposable, Fact, Task, EditorWebViewTests, TestEnvironment, double, int, LargeDocumentTests (+7 more)

### Community 136 - "NativeMethods"
Cohesion: 0.11
Nodes (13): NativePoint, CancellationTokenSource, ConsoleCancel, bool, ConsoleOutput, int, LibraryImport, long (+5 more)

### Community 137 - "properties"
Cohesion: 0.07
Nodes (30): id, kind, type, v, description, type, Envelope, description (+22 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.13
Nodes (10): IReadOnlyList, BridgeTextEdits, TextEdit, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - ".LoadAsync"
Cohesion: 0.13
Nodes (16): CancellationToken, int, SafeFileHandle, Task, DocumentFile, ReadOnlyMemory, EncodedDocument, Dictionary (+8 more)

### Community 140 - ".Run"
Cohesion: 0.11
Nodes (16): AutomationHost, LoggerFactory, CancellationToken, ILogger, Program, UiThreadPriority, Func, IReadOnlyList (+8 more)

### Community 141 - "NavigationGuard"
Cohesion: 0.08
Nodes (16): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, CoreWebView2Settings, CoreWebView2WebResourceRequestedEventArgs, Action (+8 more)

### Community 142 - "harness.ts"
Cohesion: 0.09
Nodes (19): ADR-0017, ADR-0090, APP_ORIGIN, CONTENT_TYPES, DEFAULT_HELLO, DIST, EditorPage, FakeHostApi (+11 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.11
Nodes (13): KeyValuePair, IEnumerable, IReadOnlyCollection, IReadOnlyList, BackgroundPrimaryLaunch, IEnumerable, StringBuilder, WindowsCommandLine (+5 more)

### Community 145 - "SessionJson"
Cohesion: 0.14
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+1 more)

### Community 146 - "AutosaveService"
Cohesion: 0.13
Nodes (14): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+6 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.07
Nodes (22): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs), 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context (+14 more)

### Community 148 - "SettingsStore"
Cohesion: 0.13
Nodes (16): FileRead, FileSystemWatcher, Action, bool, Func, int, IReadOnlyList, JsonSerializerOptions (+8 more)

### Community 149 - "properties"
Cohesion: 0.07
Nodes (28): baseVersion, edits, highlight, keepScroll, reason, items, DocApplyEditsPayload, description (+20 more)

### Community 150 - ".FlushAsync"
Cohesion: 0.12
Nodes (12): Task, SessionFlushResult, SessionSnapshot, bool, CancellationToken, Func, object, Task (+4 more)

### Community 151 - ".Update"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "transport.ts"
Cohesion: 0.12
Nodes (10): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+2 more)

### Community 153 - "EditorSession"
Cohesion: 0.13
Nodes (5): DocFlushResult, DocGetTextResult, DocSavedPayload, EditorSettings, EditorSession

### Community 154 - "properties"
Cohesion: 0.09
Nodes (27): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+19 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.14
Nodes (14): NoOtherStrips, NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction (+6 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.23
Nodes (5): LogPrivacy, Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.22
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.14
Nodes (14): Stall, bool, byte, Dictionary, double, Func, int, List (+6 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.17
Nodes (10): Process, AutomationElement, CancellationToken, Fact, Process, Task, TimeSpan, Window (+2 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.10
Nodes (15): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+7 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "kind"
Cohesion: 0.08
Nodes (25): both, event, hostToPage, pageToHost, request, response, properties, type (+17 more)

### Community 163 - ".CopyFixture"
Cohesion: 0.22
Nodes (9): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, Seed (+1 more)

### Community 164 - "AppWebEnvironment"
Cohesion: 0.11
Nodes (16): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+8 more)

### Community 165 - "grammars.ts"
Cohesion: 0.10
Nodes (21): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+13 more)

### Community 166 - ".Resolve"
Cohesion: 0.16
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 167 - "SnapManifest.cs"
Cohesion: 0.13
Nodes (16): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, GeneratedRegex, int, IReadOnlyList, Regex, SnapDefaultsSpec (+8 more)

### Community 168 - "IAutomationSurface"
Cohesion: 0.11
Nodes (16): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+8 more)

### Community 169 - "NativeStack"
Cohesion: 0.21
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 170 - ".CreateKeyBindings"
Cohesion: 0.12
Nodes (14): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+6 more)

### Community 171 - "properties"
Cohesion: 0.09
Nodes (23): altVersionId, changes, origin, description, $ref, $ref, description, type (+15 more)

### Community 172 - ".CaptureFrame"
Cohesion: 0.21
Nodes (9): int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods, NativePoint, NativeRect (+1 more)

### Community 173 - "TabDragTests"
Cohesion: 0.25
Nodes (3): Fact, Vector, TabDragTests

### Community 174 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 175 - ".StartWatching"
Cohesion: 0.24
Nodes (8): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, Task

### Community 176 - "Window"
Cohesion: 0.09
Nodes (21): App.Theme, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Detail, EncodingDisplay, Format.DisplayName, IsDirty (+13 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.17
Nodes (13): Count, Private, Sample, Action, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.23
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "WebViewHostWindow"
Cohesion: 0.13
Nodes (11): HandleRef, HwndHost, KeyboardFocusChangedEventArgs, HwndSource, int, LibraryImport, MarshalAs, Task (+3 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "AppPaths"
Cohesion: 0.22
Nodes (5): string, AppPaths, Fact, string, InstanceIdentityTests

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.15
Nodes (11): Detail, ObservableObject, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string (+3 more)

### Community 183 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 184 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 185 - "SuspensionTests"
Cohesion: 0.17
Nodes (11): Func, IReadOnlyList, List, object, Task, TimeSpan, EventLog, Fact (+3 more)

### Community 186 - "ThreadCpuClock"
Cohesion: 0.16
Nodes (8): DllImport, IntPtr, MarshalAs, uint, ThreadCpuClock, long, Task, UiResponsiveness

### Community 187 - ".Find"
Cohesion: 0.23
Nodes (6): Fact, TimeSpan, Window, SettingsWindowTests, Bitmap, Window

### Community 188 - "AppPagePolicy"
Cohesion: 0.18
Nodes (8): CoreWebView2WebMessageReceivedEventArgs, string, AppPagePolicy, WebMessageVerdict, Fact, InlineData, Theory, AppPagePolicyTests

### Community 189 - "EditorHostContext"
Cohesion: 0.15
Nodes (10): EditorSettings, ForwardedShortcut, HelloResult, ThemeInfo, double, IEnumerable, int, IReadOnlyList (+2 more)

### Community 190 - "SessionTypes.cs"
Cohesion: 0.12
Nodes (17): Action, Exception, int, long, TimeProvider, TimeSpan, BufferUnavailable, Clean (+9 more)

### Community 191 - "GcPauseRecorder"
Cohesion: 0.12
Nodes (12): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+4 more)

### Community 192 - "SnapManifestTests"
Cohesion: 0.20
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 193 - "MainWindow"
Cohesion: 0.12
Nodes (10): CancelEventArgs, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task, WindowEditorHost (+2 more)

### Community 194 - "Folio.App.Wpf.Services"
Cohesion: 0.16
Nodes (5): Folio.App.Wpf.Services, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.App.Wpf.Dialogs, Folio.Core.Recent

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+4 more)

### Community 196 - "CommandInvokePayload"
Cohesion: 0.12
Nodes (18): chord, commandId, type, type, type, description, properties, required (+10 more)

### Community 197 - "ThemeService"
Cohesion: 0.18
Nodes (9): bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme, FakeTheme (+1 more)

### Community 198 - ".RequestAsync"
Cohesion: 0.33
Nodes (5): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient

### Community 199 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 200 - "AutomationCaptureTests"
Cohesion: 0.23
Nodes (7): Color, Int32Rect, NativeRect, BitmapSource, Fact, NativeRect, AutomationCaptureTests

### Community 201 - "RecordingLoggerFactory"
Cohesion: 0.13
Nodes (11): ILoggerFactory, EventId, Exception, Func, ILogger, ILoggerProvider, IReadOnlyList, List (+3 more)

### Community 202 - "PendingRequest"
Cohesion: 0.14
Nodes (10): PendingRequest, Action, CancellationTokenRegistration, ITimer, TaskCompletionSource, TimeSpan, IncomingItem, PendingRequest (+2 more)

### Community 203 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 204 - "DialogService"
Cohesion: 0.21
Nodes (8): IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService, Window

### Community 205 - "InstanceServer"
Cohesion: 0.17
Nodes (12): Action, CancellationTokenSource, ConcurrentDictionary, Exception, int, NamedPipeServerStream, OpenRequestHandler, string (+4 more)

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.17
Nodes (8): Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, InlineData, List, Theory, FakePalettePresenter

### Community 207 - "Position"
Cohesion: 0.14
Nodes (16): column, line, $ref, Position, ViewRevealPayload, $ref, description, properties (+8 more)

### Community 208 - ".CreateRestored"
Cohesion: 0.21
Nodes (8): FrozenDictionary, IReadOnlyList, FormatInfo, Guid, FileTypeFilter, Fact, Task, RestoredTabTests

### Community 209 - "EditorHelpersTests"
Cohesion: 0.22
Nodes (6): Dictionary, EditorShortcuts, Fact, InlineData, Theory, EditorHelpersTests

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "ForeignPipeTests"
Cohesion: 0.23
Nodes (8): CancellationToken, Fact, NamedPipeServerStream, SecurityIdentifier, Task, TimeSpan, ForeignPipeTests, NeverReadyPrimary

### Community 212 - "WindowCapture"
Cohesion: 0.20
Nodes (10): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, nint, uint, Window (+2 more)

### Community 213 - "JitMethodMap"
Cohesion: 0.14
Nodes (10): EventListener, ModuleInitializer, bool, EventKeywords, EventSource, EventWrittenEventArgs, int, List (+2 more)

### Community 214 - "ThemeInfo"
Cohesion: 0.13
Nodes (15): accent, mode, reducedMotion, description, type, ThemeInfo, $ref, accent (+7 more)

### Community 215 - "enum"
Cohesion: 0.13
Nodes (15): bad_request, cancelled, conflict, forbidden, internal, not_found, timeout, too_large (+7 more)

### Community 216 - ".StartAsync"
Cohesion: 0.22
Nodes (9): CancellationToken, ILogger, Task, RecentPruner, Fact, RecentExistenceCheck, string, Task (+1 more)

### Community 217 - "RecentStoreOptions"
Cohesion: 0.14
Nodes (11): IEnumerable, Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentChangedEventArgs (+3 more)

### Community 218 - "TestApp"
Cohesion: 0.16
Nodes (5): Action, AppViewModel, Queue, FakeDispatcher, TestApp

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 220 - "Folio.App.Wpf.Interop"
Cohesion: 0.15
Nodes (3): Folio.App.Wpf, Folio.App.Wpf.Interop, BuildInfo

### Community 221 - "IpcException"
Cohesion: 0.21
Nodes (12): Exception, DocumentEncodingException, AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException (+4 more)

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - ".Decode"
Cohesion: 0.31
Nodes (3): int, DecodeResult, EnvelopeCodec

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "properties"
Cohesion: 0.15
Nodes (13): type, HelloResult, description, properties, type, description, type, buildId (+5 more)

### Community 226 - "FakeTimeProvider"
Cohesion: 0.22
Nodes (7): DateTimeOffset, ITimer, TimerCallback, TimeSpan, ValueTask, FakeTimeProvider, FakeTimer

### Community 227 - "enum"
Cohesion: 0.17
Nodes (12): bridge, debug, error, info, unhandledRejection, warn, ErrorSource, LogLevel (+4 more)

### Community 228 - "IClipboard"
Cohesion: 0.20
Nodes (5): Task, WpfClipboard, Task, IClipboard, FakeClipboard

### Community 229 - "IAutomationHandler"
Cohesion: 0.39
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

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
Cohesion: 0.25
Nodes (4): CommandPaletteWindowPresenter, Window, ShellActivation, SettingsWindowPresenter

### Community 235 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 236 - "Gesture"
Cohesion: 0.25
Nodes (5): IReadOnlyList, string, Gesture, InlineData, Theory

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "protocolVersion"
Cohesion: 0.18
Nodes (11): HelloPayload, description, properties, type, $ref, page, protocolVersion, const (+3 more)

### Community 239 - ".The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes"
Cohesion: 0.45
Nodes (5): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests

### Community 240 - ".QueryScheduling"
Cohesion: 0.27
Nodes (4): Competitors, ReadyThreads, State, ReadOnlySpan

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

### Community 246 - ".TearOffPlacement"
Cohesion: 0.22
Nodes (6): Vector, TabDragCompletedEventArgs, IReadOnlyList, Point, Vector, TabDropHandler

### Community 247 - "DllImport"
Cohesion: 0.31
Nodes (3): DllImport, IntPtr, MarshalAs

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

### Community 253 - "required"
Cohesion: 0.25
Nodes (9): buildId, forwardedShortcuts, locale, page, protocolVersion, settings, theme, required (+1 more)

### Community 254 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 255 - ".Only_the_selected_tab_shows_the_accent_bar"
Cohesion: 0.28
Nodes (6): Chrome, ResourceDictionary, SelectedBar, Fact, TabStyleTests, Border

### Community 256 - "IBridgeTransport"
Cohesion: 0.22
Nodes (7): CancellationToken, ValueTask, IBridgeTransport, CancellationToken, int, ValueTask, CountingTransport

### Community 257 - ".Normalize"
Cohesion: 0.31
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 260 - ".ParseArgs"
Cohesion: 0.39
Nodes (5): IReadOnlyList, string, Task, TimeSpan, Program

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

### Community 268 - "required"
Cohesion: 0.25
Nodes (8): chunkChars, defaultTimeoutMs, maxConcurrentTransfers, maxIdLength, maxMessageBytes, maxTransferChars, transferIdleTimeoutMs, required

### Community 269 - ".ShellRenderedAsync"
Cohesion: 0.46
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

### Community 273 - "TabHost"
Cohesion: 0.29
Nodes (7): CloseTab, Window.ActiveTab, Window.Tabs, Window.Tabs.Count, TabHost, VisibleWhen, DocumentTabControl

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

### Community 287 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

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

### Community 313 - "enum"
Cohesion: 0.29
Nodes (7): acceptHunk, eolChange, reload, revert, enum, type, ApplyEditsReason

### Community 314 - "enum"
Cohesion: 0.29
Nodes (7): host, redo, undo, user, enum, type, ChangeOrigin

### Community 315 - "App"
Cohesion: 0.29
Nodes (4): Application, ILogger, string, App

### Community 316 - ".Map"
Cohesion: 0.38
Nodes (4): int, IReadOnlyList, string, JumpListMapper

### Community 317 - "WpfUiThread"
Cohesion: 0.29
Nodes (5): Dispatcher, Func, Task, Thread, WpfUiThread

### Community 318 - "TempDirectory"
Cohesion: 0.29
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

### Community 323 - "0184. Taskbar jump list from the recent store, applied through a seam"
Cohesion: 0.33
Nodes (5): 0184. Taskbar jump list from the recent store, applied through a seam, Consequences, Context, Decision, References

### Community 324 - "0200. LaTeX is out of the initial release"
Cohesion: 0.33
Nodes (5): 0200. LaTeX is out of the initial release, Consequences, Context, Decision, Implementation of the `.tex` decision (folio-72m.31)

### Community 325 - ".CaptureComposed"
Cohesion: 0.33
Nodes (5): Image, BitmapSource, List, Surface, Window

### Community 326 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.40
Nodes (4): MouseButton, Fact, DocumentTabControlTests, UIElement

### Community 327 - "WpfUiDispatcher"
Cohesion: 0.40
Nodes (3): Action, Task, WpfUiDispatcher

### Community 328 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 329 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 330 - "0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme"
Cohesion: 0.40
Nodes (4): 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme, Consequences, Context, Decision

### Community 331 - "0072. Shell UI tests never send real input to the foreground window"
Cohesion: 0.40
Nodes (4): 0072. Shell UI tests never send real input to the foreground window, Consequences, Context, Decision

### Community 332 - "0163. Settings and autosave are attached to `AppViewModel` after construction"
Cohesion: 0.40
Nodes (4): 0163. Settings and autosave are attached to `AppViewModel` after construction, Consequences, Decision, Why

### Community 333 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 335 - "ConnectedPair"
Cohesion: 0.40
Nodes (4): NamedPipeClientStream, NamedPipeServerStream, ValueTask, ConnectedPair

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

### Community 341 - "defaultTimeoutMs"
Cohesion: 0.50
Nodes (4): const, description, type, defaultTimeoutMs

### Community 342 - "maxConcurrentTransfers"
Cohesion: 0.50
Nodes (4): const, description, type, maxConcurrentTransfers

### Community 343 - "maxIdLength"
Cohesion: 0.50
Nodes (4): const, description, type, maxIdLength

### Community 344 - "maxMessageBytes"
Cohesion: 0.50
Nodes (4): const, description, type, maxMessageBytes

### Community 345 - "maxTransferChars"
Cohesion: 0.50
Nodes (4): const, description, type, maxTransferChars

### Community 346 - "transferIdleTimeoutMs"
Cohesion: 0.50
Nodes (4): transferIdleTimeoutMs, const, description, type

### Community 348 - "Folio.UiTests"
Cohesion: 0.50
Nodes (3): Folio.UiTests, M1 feature to test map (folio-72m.13), Not covered here

## Knowledge Gaps
- **1266 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+1261 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **17 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `TabDragTests`, `AutosaveStatusViewModel`, `EditorHostService`, `WindowViewModel`, `MainWindow`, `SessionCoordinator`, `AppViewModel`, `.CreateRestored`, `.ApplyEdits`, `Folio.ViewModels.Shell`, `WindowViewModelTests`, `SessionStore`, `DocumentTabControl`, `IUiDispatcher`, `PrimaryShell`, `TabEditorTests`, `FakeDialogs`, `TextDocument`, `.NewDocument`, `.Create`, `.TearOffPlacement`, `DocumentEncoding`?**
  _High betweenness centrality (0.056) - this node is a cross-community bridge._
- **Why does `EditorWebView` connect `EditorWebView` to `BridgeEndpoint`, `AppWebEnvironment`, `SpareEditorTests`, `TabEditorTests`, `NavigationGuard`, `WebViewHostWindow`, `EditorHarness`, `WebViewBridgeTransport`, `BridgeSessionTests`, `EditorHostService`, `Folio.Core.Bridge.Protocol`?**
  _High betweenness centrality (0.040) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `IUiDispatcher`, `BridgeEndpoint`, `IDisposable`, `FakeDialogs`, `TextDocument`, `BridgeRecords.g.cs`, `BridgeSessionTests`, `EditorHostService`, `EditorHostContext`, `Folio.Core.Bridge.Protocol`, `FolioCommand`?**
  _High betweenness centrality (0.033) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _1266 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
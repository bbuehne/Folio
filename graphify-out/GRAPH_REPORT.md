# Graph Report - Folio  (2026-12-10)

## Corpus Check
- 520 files · ~334,097 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 7546 nodes · 17105 edges · 398 communities (374 shown, 24 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 1732 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `4a76ed6e`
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
- monacoAdapter.ts
- .StartAsync
- CommandLineParserTests
- WindowViewModel
- BridgeEndpoint
- InstanceServerTests
- SchemaReader
- EditorWebView
- envelope.ts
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
- client.ts
- Folio.Core.Paths
- Folio.ViewModels.Shell
- SettingsSchema
- index.ts
- EditorHarness
- WindowViewModelTests
- SessionStore
- AutomationEndpoint
- AutomationProtocolTests
- properties
- DocumentTabControl
- Folio.Core.Bridge.Protocol
- FolioCommand
- properties
- .Post
- DocumentCodecTests
- FolioApp
- SettingsViewModel
- Window
- PrimaryShell
- RecentStore
- TabEditorTests
- RecordingTransport
- FakeDialogs
- .ApplyEdits
- DocumentTabViewModel
- FakeModel
- TextDocument
- DocumentFileTests
- .NewDocument
- AutosaveTests
- main.ts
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
- dependencies
- Task
- SpareEditorTests
- Folio.App.Wpf.WebHost
- UiThreadMonitor
- IDisposable
- NativeMethods
- properties
- BridgeContractTests
- .LoadAsync
- .Run
- RequestBlocker
- harness.ts
- JumpListService
- BackgroundPrimaryLaunchTests
- SessionJson
- AutosaveService
- decisions/README.md
- SettingsStore
- properties
- SessionSnapshot
- .Update
- transport.ts
- session.ts
- properties
- TabDragTracker
- FolioLoggingTests
- CommandPaletteTests
- UiStallSampler
- WaitLaunchTests
- UiLatencyProbe
- ForegroundWatcher
- Kind
- .CopyFixture
- AppWebEnvironment
- grammars.ts
- .Resolve
- SnapManifestTests
- .CaptureComposed
- EditorKeyboardTests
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
- .WaitForAsync
- ThreadCpuClock
- .Find
- AppPagePolicy
- EditorHostContext
- SessionTypes.cs
- GcPauseRecorder
- .Args
- MainWindow
- Folio.App.Wpf.Services
- BackgroundPrimaryProcess
- CommandInvokePayload
- ThemeService
- NativeStack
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
- CSharpEmitter
- WindowCapture
- JitMethodMap
- ThemeInfo
- enum
- .StartAsync
- RecentStoreOptions
- TestApp
- .MakeNonActivating
- ConsoleOutput
- IpcException
- DocFlushResult
- TabEditor
- .IsAppOrigin
- required
- .NewIdentity
- Folio.UiTests
- helpers.ts
- IAutomationHandler
- RegionAutomationPeer
- FakeWindowManager
- Selection
- TextEdit
- ShellActivation
- PlacementRect
- processor.ts
- gen-bridge.ts
- SnapManifest.cs
- .The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes
- Window
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
- 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host
- 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority
- CultureInfo
- SystemMemory
- FakeDropShell
- syntaxSubSup.ts
- FakeClock
- TabInsertionAdorner
- 0130. Tab editors: one panel per window, created on first show, capped at 8 live
- 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client
- .ReadAllBytes
- TabDragDecision
- WindowCapture
- .Only_the_selected_tab_shows_the_accent_bar
- BridgeEndpointOptions
- .Normalize
- CommandPaletteFilter
- SettingsWindowLoadTests
- FolioSettings
- 0063. Tab, window and app view model semantics
- 0064. Command registry and gesture strings
- 0100. Restoring the session into view models: outcomes, dirty baselines, order with the command line
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe
- NavigationGuard
- .ShellRenderedAsync
- .CreateView
- AutomationProtocol
- properties
- IUiDispatcher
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
- .SendAsync
- enum
- BridgeGenTests
- nodes.ts
- WpfUiThread
- TempDirectory
- 0131. BridgeSession: how Core and the editor page stay in step
- 0142. Host edits to a suspended editor page: verified with Monaco
- 0180. The Windows read-only attribute is file state, shown from the first paint
- 0181. A folder on the command line says folders open in a later version
- 0184. Taskbar jump list from the recent store, applied through a seam
- 0200. LaTeX is out of the initial release
- .Win32_focus_landing_on_the_host_window_is_passed_to_the_page
- SchemaReader.cs
- WpfUiDispatcher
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
- KeyState
- 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor
- UiThreadMailbox
- tokenizeAbbrDefinition
- TabHost
- Folio.UiTests
- LogLevel
- FolioLogging
- ValueTask
- AppPagePolicyTests
- LockdownTests
- vite-env.d.ts
- .Post
- enum
- enum
- Folio.Core.Logging
- ModeToggleButton
- TextEdit
- 0070. Shell startup, open-request routing and `--wait` in the WPF shell
- BridgeException
- CommandRegistry
- ErrorCode
- ViewMode
- .StopAsync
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
- PageKind
- ThemeMode
- 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out
- .Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not
- enum
- FakeSurface
- 0182. Prune the recent list after first paint, on the thread pool
- 0183. The shell draws the document tab: accent bar, fill and primary text when selected
- JsonSerializerContext
- hast-util-to-html
- mdast-util-to-hast
- micromark-util-chunked
- micromark-util-resolve-all
- micromark-util-symbol
- remark-frontmatter
- remark-math
- remark-parse
- MainMenu
- OpenRecentMenu
- yaml

## God Nodes (most connected - your core abstractions)
1. `DocumentTabViewModel` - 82 edges
2. `EditorWebView` - 77 edges
3. `TextDocument` - 76 edges
4. `WindowViewModel` - 67 edges
5. `BridgeEndpoint` - 65 edges
6. `AppViewModel` - 64 edges
7. `BridgeSession` - 51 edges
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
- `FakeDropShell` --implements--> `ITabDropShell`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/TabDragTests.cs → src/Folio.App.Wpf/Services/TabDropHandler.cs
- `TestEnvironment` --references--> `AppWebEnvironment`  [EXTRACTED]
  tests/Folio.App.Wpf.Tests/Infrastructure/WebHostHarness.cs → src/Folio.App.Wpf/WebHost/AppWebEnvironment.cs

## Import Cycles
- None detected.

## Communities (398 total, 24 thin omitted)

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
Cohesion: 0.15
Nodes (16): ADR-0123, ForwardedShortcut, buildShortcutTable(), chordOf(), installKeyboardRouter(), KeyboardRouterOptions, KeyLike, MODIFIER_CODES (+8 more)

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
Cohesion: 0.06
Nodes (26): Adopted, Created, Grid, SpareEditor, EditorHostPanel, bool, Dictionary, DispatcherTimer (+18 more)

### Community 61 - "CurrentUserPipeTests"
Cohesion: 0.07
Nodes (33): ConnectedPair, PipeSecurity, PipeStream, SafeAccessTokenHandle, SafePipeHandle, ServerProcess, CancellationToken, Func (+25 more)

### Community 62 - "monacoAdapter.ts"
Cohesion: 0.05
Nodes (26): ADR-0124, MonacoContentChange, MonacoRange, ADR-0049, Selection, TextRange, ThemeInfo, ThemeMode (+18 more)

### Community 63 - ".StartAsync"
Cohesion: 0.08
Nodes (29): HungProcess, InProcessPrimary, ManualResetEventSlim, NamedWaitHandleOptions, string, InstanceIdentity, Func, int (+21 more)

### Community 64 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (13): char, InlineValue, Name, IReadOnlyList, string, CommandLineParser, CommandLineAction, CommandLineParseResult (+5 more)

### Community 65 - "WindowViewModel"
Cohesion: 0.05
Nodes (22): Dispatcher, Size, ITabDropShell, Dictionary, EditorHostService, IReadOnlyList, MainWindow, Point (+14 more)

### Community 66 - "BridgeEndpoint"
Cohesion: 0.09
Nodes (26): EventSubscription, RequestHandler, bool, CancellationToken, CancellationTokenSource, Channel, ConcurrentDictionary, Dictionary (+18 more)

### Community 67 - "InstanceServerTests"
Cohesion: 0.12
Nodes (18): Payload, ValueTask, CancellationToken, ConcurrentQueue, Fact, InlineData, Task, Theory (+10 more)

### Community 68 - "SchemaReader"
Cohesion: 0.24
Nodes (9): JsonProperty, Dictionary, GeneratedRegex, HashSet, IEnumerable, JsonElement, Regex, string (+1 more)

### Community 69 - "EditorWebView"
Cohesion: 0.07
Nodes (28): CoreWebView2Controller, CoreWebView2NavigationCompletedEventArgs, CoreWebView2ProcessFailedEventArgs, Decorator, Action, bool, CancellationToken, CancellationTokenSource (+20 more)

### Community 70 - "envelope.ts"
Cohesion: 0.11
Nodes (28): MAX_TYPE_LENGTH, MESSAGES, PROTOCOL, decodeEnvelope(), DecodeResult, ERROR_CODES, fail(), isInt() (+20 more)

### Community 71 - ".RestoreAsync"
Cohesion: 0.23
Nodes (9): Buffer, Session, CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests (+1 more)

### Community 72 - "SessionCoordinator"
Cohesion: 0.07
Nodes (23): Document, Problem, RecoveredBuffer, CancellationToken, Task, ISessionPersistence, AppViewModel, bool (+15 more)

### Community 73 - ".WriteAllBytes"
Cohesion: 0.07
Nodes (27): ByHandleFileInformation, ICollection, IOException, CancellationToken, Exception, FileStream, int, List (+19 more)

### Community 74 - "protocol.ts"
Cohesion: 0.07
Nodes (28): ADR-0024, ApplyEditsReason, CommandInvokePayload, DocChangedPayload, DocFlushPayload, DocGetTextPayload, ErrorReportPayload, ErrorSource (+20 more)

### Community 75 - "client.test.ts"
Cohesion: 0.08
Nodes (35): DiagnosticLevel, ErrorCode, TransferChunk, TransferRef, isHigh(), isLow(), LfHash, lfSha256() (+27 more)

### Community 76 - "RollingFileLoggerProvider"
Cohesion: 0.13
Nodes (14): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, FileStream, int (+6 more)

### Community 77 - "AppViewModel"
Cohesion: 0.07
Nodes (20): bool, CancellationToken, Dictionary, EventArgs, Func, int, IReadOnlyList, List (+12 more)

### Community 78 - "BridgeEndpointTests"
Cohesion: 0.17
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 79 - "RecentStoreTests"
Cohesion: 0.15
Nodes (7): Fact, IReadOnlyList, RecentExistenceCheck, Task, TimeSpan, RecentStoreTests, TempRecentDir

### Community 80 - ".ApplyEdits"
Cohesion: 0.17
Nodes (8): byte, CancellationToken, DocumentTabViewModel, Fact, Task, TaskCompletionSource, DocumentTabViewModelTests, HeldSave

### Community 81 - "BridgeSession"
Cohesion: 0.08
Nodes (19): CommandInvokePayload, ErrorReportPayload, ViewReadyPayload, Action, bool, CancellationToken, DocumentChangedEventArgs, DocumentTabViewModel (+11 more)

### Community 82 - "client.ts"
Cohesion: 0.07
Nodes (33): DirectionOf, HostEventType, HostRequestType, isMessageType(), KindOf, MessageMeta, MessageType, PageEventType (+25 more)

### Community 83 - "Folio.Core.Paths"
Cohesion: 0.10
Nodes (11): Folio.Core.Tests.Ipc, Folio.Core.Tests.CommandLine, Folio.Core.Paths, Folio.Core.CommandLine, Folio.Core.Ipc, Folio.App.Wpf, BuildInfo, int (+3 more)

### Community 84 - "Folio.ViewModels.Shell"
Cohesion: 0.08
Nodes (20): Folio.ViewModels.Settings, Folio.App.Wpf.Settings, Folio.ViewModels.Tests, Folio.ViewModels.Session, Folio.App.Wpf.Dialogs, Folio.ViewModels.Autosave, Folio.ViewModels.Shell, Folio.Core.Settings (+12 more)

### Community 85 - "SettingsSchema"
Cohesion: 0.08
Nodes (20): JsonDocumentOptions, ParseResult, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonElement, JsonNode (+12 more)

### Community 86 - "index.ts"
Cohesion: 0.11
Nodes (30): ADR-0212, ParseResult, ADR-0030, collectHeadings(), FrontMatter, HeadingInfo, readFrontMatter(), markdownExtensions (+22 more)

### Community 87 - "EditorHarness"
Cohesion: 0.09
Nodes (26): DocumentOpenedInfo, WebHostActivity, WebHostActivityKind, Action, CancellationToken, Exception, Func, Task (+18 more)

### Community 88 - "WindowViewModelTests"
Cohesion: 0.15
Nodes (7): CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 89 - "SessionStore"
Cohesion: 0.10
Nodes (26): IReadOnlyDictionary, HotExitReference, SessionTab, TabViewState, bool, CancellationToken, ConditionalWeakTable, DateTime (+18 more)

### Community 90 - "AutomationEndpoint"
Cohesion: 0.08
Nodes (30): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, int (+22 more)

### Community 91 - "AutomationProtocolTests"
Cohesion: 0.10
Nodes (11): FakeAutomation, IAsyncLifetime, ConcurrentQueue, Fact, InlineData, string, Theory, ValueTask (+3 more)

### Community 92 - "properties"
Cohesion: 0.06
Nodes (40): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+32 more)

### Community 93 - "DocumentTabControl"
Cohesion: 0.11
Nodes (13): DependencyProperty, DpiScale, MouseEventArgs, bool, DependencyObject, double, ICommand, KeyEventArgs (+5 more)

### Community 94 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.09
Nodes (15): Folio.ViewModels.Commands, Folio.ViewModels.Tests.Editor, Folio.App.Wpf.CommandPalette, Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, Folio.ViewModels.Editor, long (+7 more)

### Community 95 - "FolioCommand"
Cohesion: 0.16
Nodes (9): ICommand, ObservableObject, DelegateCommand, CancellationToken, Exception, Func, Task, CommandFailedEventArgs (+1 more)

### Community 96 - "properties"
Cohesion: 0.06
Nodes (36): code, level, message, source, description, properties, required, type (+28 more)

### Community 97 - ".Post"
Cohesion: 0.10
Nodes (16): EventArgs, RecentChangedEventArgs, Action, Exception, IReadOnlyList, TimeSpan, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs (+8 more)

### Community 98 - "DocumentCodecTests"
Cohesion: 0.13
Nodes (6): Fact, InlineData, ReadOnlySpan, Task, Theory, DocumentCodecTests

### Community 99 - "FolioApp"
Cohesion: 0.12
Nodes (15): Fact, AutomationElement, MenuItem, string, TimeSpan, Window, FolioApp, AutomationElement (+7 more)

### Community 100 - "SettingsViewModel"
Cohesion: 0.09
Nodes (19): AsyncRelayCommand, IAsyncRelayCommand, NumericParse, EventArgs, bool, CultureInfo, Dictionary, double (+11 more)

### Community 101 - "Window"
Cohesion: 0.06
Nodes (34): AllowRemoteContent, AssociateHtml, AssociateMarkdown, AutoReloadWhenClean, AutosaveChoices, AutosaveDelayError, AutosaveDelayText, AutosaveMode (+26 more)

### Community 102 - "PrimaryShell"
Cohesion: 0.13
Nodes (14): DispatcherUnhandledExceptionEventArgs, bool, CancellationToken, DispatcherTimer, ILogger, int, IReadOnlyCollection, IReadOnlyList (+6 more)

### Community 103 - "RecentStore"
Cohesion: 0.12
Nodes (19): JsonArray, bool, CancellationToken, IEnumerable, int, IReadOnlyList, JsonObject, List (+11 more)

### Community 104 - "TabEditorTests"
Cohesion: 0.18
Nodes (13): RecordingLoggerFactory, Shell, CoreWebView2, JsonElement, Task, Cdp, Fact, IEnumerable (+5 more)

### Community 105 - "RecordingTransport"
Cohesion: 0.10
Nodes (20): BridgeDiagnostic, CancellationToken, DateTimeOffset, Func, HelloResult, IReadOnlyDictionary, IReadOnlyList, ITimer (+12 more)

### Community 106 - "FakeDialogs"
Cohesion: 0.11
Nodes (20): Message, CancellationToken, IReadOnlyList, Task, IReadOnlyList, Task, ConfirmRequest, IDialogService (+12 more)

### Community 107 - ".ApplyEdits"
Cohesion: 0.20
Nodes (5): IReadOnlyList, Fact, InlineData, Theory, TextDocumentEditTests

### Community 108 - "DocumentTabViewModel"
Cohesion: 0.13
Nodes (15): SaveResult, bool, CancellationToken, Exception, Func, int, IReadOnlyList, SemaphoreSlim (+7 more)

### Community 109 - "FakeModel"
Cohesion: 0.08
Nodes (14): EolKind, TextEdit, RoundTripCase, { cases }, Eol, LineDocument, NEW_LINE, RoundTripCase (+6 more)

### Community 110 - "TextDocument"
Cohesion: 0.10
Nodes (16): Encoder, IncrementalHash, DiskState, ReadOnlyReason, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle (+8 more)

### Community 111 - "DocumentFileTests"
Cohesion: 0.22
Nodes (5): CancellationToken, Fact, SupportedOSPlatform, Task, DocumentFileTests

### Community 112 - ".NewDocument"
Cohesion: 0.14
Nodes (5): Fact, InlineData, Task, Theory, AppViewModelTests

### Community 113 - "AutosaveTests"
Cohesion: 0.07
Nodes (26): DocumentTabViewModel, Fact, Path, Tab, Task, TimeSpan, Window, WindowViewModel (+18 more)

### Community 114 - "main.ts"
Cohesion: 0.10
Nodes (20): ViewMode, PAGE_BUILD_ID, ADR-0133, EmitFn, boot(), container, layout, monaco (+12 more)

### Community 115 - "BridgeMessages"
Cohesion: 0.07
Nodes (30): DocApplyEditsPayload, DocApplyEditsResult, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocOpenResult, DocSavedPayload, DocSetOptionsPayload (+22 more)

### Community 116 - "docId"
Cohesion: 0.06
Nodes (36): docId, seq, state, surface, DocFlushPayload, DocGetTextPayload, DocSetOptionsPayload, ViewReadyPayload (+28 more)

### Community 117 - ".Create"
Cohesion: 0.11
Nodes (12): int, JsonObject, ReadOnlySpan, string, HotExitBufferFormat, Fact, InlineData, MemberData (+4 more)

### Community 118 - "CommandPaletteWindow"
Cohesion: 0.16
Nodes (9): bool, EventArgs, ILogger, int, KeyEventArgs, MouseButtonEventArgs, PropertyChangedEventArgs, RoutedEventArgs (+1 more)

### Community 119 - "Folio.Core.Documents"
Cohesion: 0.14
Nodes (8): Folio.Core.Tests.IO, Folio.Core.Tests.Session, Folio.Core.Tests.Documents, Folio.Core.Session, Folio.Core.IO, Folio.Core.Text, Folio.Core.Documents, OpenStatus

### Community 120 - "definitions"
Cohesion: 0.05
Nodes (44): column, crlf, editor, lf, line, M1, M2, preview (+36 more)

### Community 121 - "WebViewBridgeTransport"
Cohesion: 0.13
Nodes (14): Action, bool, CancellationTokenRegistration, ConcurrentQueue, Dispatcher, Exception, Func, HwndSource (+6 more)

### Community 122 - "SessionCoordinatorTests"
Cohesion: 0.13
Nodes (12): ILogger, Task, ShellSession, SessionRestoreResult, IReadOnlyList, SessionRestoreReport, CancellationToken, Fact (+4 more)

### Community 123 - ".Split"
Cohesion: 0.16
Nodes (14): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+6 more)

### Community 124 - "JumpListTests"
Cohesion: 0.13
Nodes (10): Action, DllImport, Fact, InlineData, IntPtr, Queue, string, Theory (+2 more)

### Community 125 - "BridgeRecords.g.cs"
Cohesion: 0.11
Nodes (20): IReadOnlyList, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocGetTextResult (+12 more)

### Community 126 - "DocumentEncoding"
Cohesion: 0.12
Nodes (16): DecoderFallback, EncoderFallback, Encoding, CancellationToken, int, long, ReadOnlySpan, DocumentCodec (+8 more)

### Community 127 - "MonitorInterop"
Cohesion: 0.13
Nodes (15): MonitorInfo, PointStruct, FrameworkElement, Rect, int, IReadOnlyList, LibraryImport, MarshalAs (+7 more)

### Community 128 - "CommandTests"
Cohesion: 0.11
Nodes (9): IReadOnlyList, string, Gesture, Fact, InlineData, string, Task, Theory (+1 more)

### Community 129 - "SnapRunner"
Cohesion: 0.15
Nodes (15): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+7 more)

### Community 130 - "dependencies"
Cohesion: 0.07
Nodes (29): gemoji, github-slugger, mdast-util-definition-list, mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string, micromark-extension-definition-list, micromark-util-character (+21 more)

### Community 131 - "Task"
Cohesion: 0.19
Nodes (13): AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, Exception, int (+5 more)

### Community 132 - "SpareEditorTests"
Cohesion: 0.18
Nodes (11): DependencyObject, Fact, Func, InlineData, IntPtr, string, Task, Theory (+3 more)

### Community 133 - "Folio.App.Wpf.WebHost"
Cohesion: 0.14
Nodes (6): Folio.App.Wpf.Tests, Folio.App.Wpf.WebHost, Folio.App.Wpf.Automation, Folio.App.Wpf.Controls, Folio.ViewModels, Folio.App.Wpf.Tests.Infrastructure

### Community 134 - "UiThreadMonitor"
Cohesion: 0.08
Nodes (21): DispatcherHookEventArgs, DispatcherOperation, FieldInfo, Longest, MSG, PhaseMark, Stack, Dictionary (+13 more)

### Community 135 - "IDisposable"
Cohesion: 0.09
Nodes (15): IDisposable, PauseScope, Fact, Task, EditorWebViewTests, TestEnvironment, double, int (+7 more)

### Community 136 - "NativeMethods"
Cohesion: 0.12
Nodes (11): NativePoint, CancellationTokenSource, ConsoleCancel, int, LibraryImport, long, MarshalAs, nint (+3 more)

### Community 137 - "properties"
Cohesion: 0.06
Nodes (32): id, kind, type, v, description, type, Envelope, description (+24 more)

### Community 138 - "BridgeContractTests"
Cohesion: 0.11
Nodes (10): int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo, MemberData, Theory (+2 more)

### Community 139 - ".LoadAsync"
Cohesion: 0.13
Nodes (16): CancellationToken, int, SafeFileHandle, Task, DocumentFile, ReadOnlyMemory, EncodedDocument, Dictionary (+8 more)

### Community 140 - ".Run"
Cohesion: 0.13
Nodes (13): AutomationHost, CancellationToken, ILogger, Program, UiThreadPriority, Func, string, AutomationLaunchPolicy (+5 more)

### Community 141 - "RequestBlocker"
Cohesion: 0.18
Nodes (9): CoreWebView2Settings, Action, bool, CoreWebView2, CoreWebView2Environment, Func, AppPageLockdown, RequestBlocker (+1 more)

### Community 142 - "harness.ts"
Cohesion: 0.08
Nodes (22): ADR-0017, ADR-0090, ViewStatePayload, APP_ORIGIN, CONTENT_TYPES, DEFAULT_HELLO, DIST, EditorPage (+14 more)

### Community 143 - "JumpListService"
Cohesion: 0.10
Nodes (17): JumpItemsRemovedEventArgs, JumpTask, JumpListEntry, Action, bool, ILogger, int, IReadOnlyList (+9 more)

### Community 144 - "BackgroundPrimaryLaunchTests"
Cohesion: 0.11
Nodes (13): KeyValuePair, IEnumerable, IReadOnlyCollection, IReadOnlyList, BackgroundPrimaryLaunch, IEnumerable, StringBuilder, WindowsCommandLine (+5 more)

### Community 145 - "SessionJson"
Cohesion: 0.15
Nodes (9): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, SessionModel (+1 more)

### Community 146 - "AutosaveService"
Cohesion: 0.14
Nodes (13): bool, Dictionary, DocumentChangedEventArgs, DocumentTabViewModel, int, ITimer, PropertyChangedEventArgs, Task (+5 more)

### Community 147 - "decisions/README.md"
Cohesion: 0.06
Nodes (28): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References, 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences (+20 more)

### Community 148 - "SettingsStore"
Cohesion: 0.13
Nodes (16): FileRead, FileSystemWatcher, Action, bool, Func, int, IReadOnlyList, JsonSerializerOptions (+8 more)

### Community 149 - "properties"
Cohesion: 0.07
Nodes (27): edits, highlight, keepScroll, reason, items, DocApplyEditsPayload, description, properties (+19 more)

### Community 150 - "SessionSnapshot"
Cohesion: 0.11
Nodes (12): Task, SessionFlushResult, SessionSnapshot, bool, CancellationToken, Func, object, Task (+4 more)

### Community 151 - ".Update"
Cohesion: 0.20
Nodes (5): Fact, InlineData, Theory, SettingsStoreTests, TempSettingsDir

### Community 152 - "transport.ts"
Cohesion: 0.12
Nodes (10): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, TestTransport (+2 more)

### Community 153 - "session.ts"
Cohesion: 0.05
Nodes (42): ADR-0122, fromMonacoChanges(), ChangeOrigin, DocApplyEditsPayload, DocApplyEditsResult, DocFlushResult, DocGetTextResult, DocOpenPayload (+34 more)

### Community 154 - "properties"
Cohesion: 0.08
Nodes (29): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+21 more)

### Community 155 - "TabDragTracker"
Cohesion: 0.12
Nodes (15): NoOtherStrips, NoOtherStrips, IReadOnlyList, Point, Rect, Size, ITabStripLocator, TabDragAction (+7 more)

### Community 156 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 157 - "CommandPaletteTests"
Cohesion: 0.21
Nodes (7): CancellationToken, Task, Action, Fact, Func, Task, CommandPaletteTests

### Community 158 - "UiStallSampler"
Cohesion: 0.09
Nodes (21): Competitors, ReadyThreads, Stall, State, bool, byte, Dictionary, DllImport (+13 more)

### Community 159 - "WaitLaunchTests"
Cohesion: 0.15
Nodes (11): Process, Fact, AutomationElement, CancellationToken, Fact, Process, Task, TimeSpan (+3 more)

### Community 160 - "UiLatencyProbe"
Cohesion: 0.11
Nodes (14): AutoResetEvent, Stats, bool, Dispatcher, DllImport, double, HwndSource, int (+6 more)

### Community 161 - "ForegroundWatcher"
Cohesion: 0.12
Nodes (14): BeforeAfterTestAttribute, IXunitTest, MethodInfo, DateTime, Dictionary, int, LibraryImport, List (+6 more)

### Community 162 - "Kind"
Cohesion: 0.29
Nodes (7): event, request, response, Kind, description, enum, type

### Community 163 - ".CopyFixture"
Cohesion: 0.22
Nodes (9): Seed, TestWorkspace, AutomationElement, CancellationToken, Fact, Task, Window, Seed (+1 more)

### Community 164 - "AppWebEnvironment"
Cohesion: 0.09
Nodes (18): CoreWebView2Environment, Dispatcher, Func, Lock, string, Task, TimeProvider, AppWebEnvironment (+10 more)

### Community 165 - "grammars.ts"
Cohesion: 0.10
Nodes (21): bracketPairs, FOLIO_GRAMMARS, FolioGrammar, jsonConf, jsonLanguage, latexConf, latexLanguage, tomlConf (+13 more)

### Community 166 - ".Resolve"
Cohesion: 0.16
Nodes (10): Folio.Core.Tests.Paths, Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string (+2 more)

### Community 167 - "SnapManifestTests"
Cohesion: 0.20
Nodes (6): Fact, InlineData, string, Task, Theory, SnapManifestTests

### Community 168 - ".CaptureComposed"
Cohesion: 0.11
Nodes (17): Image, BitmapSource, List, Surface, Window, BitmapSource, bool, CancellationToken (+9 more)

### Community 169 - "EditorKeyboardTests"
Cohesion: 0.27
Nodes (6): Fixture, Fact, Task, UIElement, ActivationWindow, EditorKeyboardTests

### Community 170 - ".CreateKeyBindings"
Cohesion: 0.11
Nodes (14): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+6 more)

### Community 171 - "properties"
Cohesion: 0.09
Nodes (24): altVersionId, baseVersion, changes, origin, description, $ref, $ref, description (+16 more)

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
Cohesion: 0.24
Nodes (8): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, Task

### Community 176 - "Window"
Cohesion: 0.09
Nodes (21): App.Theme, EnumEquals, DataContext.CloseTab, DataContext.Window.AutosaveStatus, Detail, EncodingDisplay, Format.DisplayName, IsDirty (+13 more)

### Community 177 - "SpareWebViewMeasurementTests"
Cohesion: 0.16
Nodes (13): Count, Private, Sample, Action, Dictionary, Fact, Func, ITestOutputHelper (+5 more)

### Community 178 - "AutomationHost"
Cohesion: 0.23
Nodes (10): CancellationToken, Func, ILogger, int, MainWindow, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 179 - "WebViewHostWindow"
Cohesion: 0.12
Nodes (12): HandleRef, HwndHost, HwndSource, int, KeyboardFocusChangedEventArgs, LibraryImport, long, MarshalAs (+4 more)

### Community 180 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 181 - "AppPaths"
Cohesion: 0.22
Nodes (5): string, AppPaths, Fact, string, InstanceIdentityTests

### Community 182 - "AutosaveStatusViewModel"
Cohesion: 0.14
Nodes (10): Detail, AppViewModel, bool, DocumentTabViewModel, EventArgs, PropertyChangedEventArgs, string, WindowViewModel (+2 more)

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
Cohesion: 0.32
Nodes (4): Fact, TimeSpan, Window, SettingsWindowTests

### Community 188 - "AppPagePolicy"
Cohesion: 0.29
Nodes (5): CoreWebView2WebResourceRequestedEventArgs, string, AppPagePolicy, InlineData, Theory

### Community 189 - "EditorHostContext"
Cohesion: 0.13
Nodes (12): EditorSettings, ForwardedShortcut, HelloResult, ThemeInfo, ValueTask, double, IEnumerable, int (+4 more)

### Community 190 - "SessionTypes.cs"
Cohesion: 0.09
Nodes (19): Action, Exception, int, long, TimeProvider, TimeSpan, BufferUnavailable, Clean (+11 more)

### Community 191 - "GcPauseRecorder"
Cohesion: 0.14
Nodes (11): bool, DateTime, EventKeywords, EventSource, EventWrittenEventArgs, int, List, object (+3 more)

### Community 192 - ".Args"
Cohesion: 0.23
Nodes (6): IReadOnlyList, Fact, Bitmap, Fact, Window, ShellTests

### Community 193 - "MainWindow"
Cohesion: 0.12
Nodes (10): CancelEventArgs, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task, WindowEditorHost (+2 more)

### Community 194 - "Folio.App.Wpf.Services"
Cohesion: 0.15
Nodes (6): Folio.App.Wpf.Services, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.Core.Recent, Task, WpfClipboard

### Community 195 - "BackgroundPrimaryProcess"
Cohesion: 0.19
Nodes (12): ProcessInformation, short, int, LibraryImport, MarshalAs, nint, SafeProcessHandle, uint (+4 more)

### Community 196 - "CommandInvokePayload"
Cohesion: 0.09
Nodes (23): chord, commandId, type, additionalProperties, type, type, type, description (+15 more)

### Community 197 - "ThemeService"
Cohesion: 0.17
Nodes (10): bool, ILogger, string, ThemeService, ThemeMode, IThemeService, ThemeVariant, FixedTheme (+2 more)

### Community 198 - "NativeStack"
Cohesion: 0.21
Nodes (8): DllImport, int, IntPtr, MarshalAs, StringBuilder, uint, ulong, NativeStack

### Community 199 - "AutosaveStatusTests"
Cohesion: 0.27
Nodes (8): DocumentTabViewModel, Fact, Path, Tab, Task, Window, WindowViewModel, AutosaveStatusTests

### Community 200 - ".Run"
Cohesion: 0.20
Nodes (8): Color, Int32Rect, NativeRect, BitmapSource, Fact, NativeRect, AutomationCaptureTests, Sta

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
Cohesion: 0.16
Nodes (12): IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService, FrozenDictionary (+4 more)

### Community 205 - "InstanceServer"
Cohesion: 0.12
Nodes (20): ClientPid, Request, Action, CancellationToken, CancellationTokenSource, ConcurrentDictionary, Exception, int (+12 more)

### Community 206 - "CommandPaletteViewModel"
Cohesion: 0.13
Nodes (10): CommandPaletteWindowPresenter, Func, IReadOnlyList, CommandPaletteViewModel, PaletteItem, ICommandPalettePresenter, InlineData, List (+2 more)

### Community 207 - "InstanceClient"
Cohesion: 0.21
Nodes (12): bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream, Task, TimeSpan (+4 more)

### Community 208 - ".CreateRestored"
Cohesion: 0.21
Nodes (6): Guid, InlineData, Theory, Fact, Task, RestoredTabTests

### Community 209 - "EditorHelpersTests"
Cohesion: 0.13
Nodes (9): Dictionary, EditorShortcuts, Column, Line, LfText, Fact, InlineData, Theory (+1 more)

### Community 210 - "BrowserFreezer"
Cohesion: 0.22
Nodes (9): CancellationTokenSource, DllImport, int, IntPtr, MarshalAs, Thread, TimeSpan, uint (+1 more)

### Community 211 - "CSharpEmitter"
Cohesion: 0.25
Nodes (8): HashSet, IReadOnlyDictionary, IReadOnlyList, string, StringBuilder, CSharpEmitter, RecordDef, SchemaModel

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
Cohesion: 0.29
Nodes (7): Action, Exception, int, RecentExistenceCheck, TimeProvider, TimeSpan, RecentStoreOptions

### Community 218 - "TestApp"
Cohesion: 0.11
Nodes (9): Task, IClipboard, Action, AppViewModel, Queue, FakeClipboard, FakeDispatcher, TempDir (+1 more)

### Community 219 - ".MakeNonActivating"
Cohesion: 0.27
Nodes (6): DllImport, int, IntPtr, long, MarshalAs, TestWindows

### Community 221 - "IpcException"
Cohesion: 0.39
Nodes (7): AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException

### Community 222 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 223 - "TabEditor"
Cohesion: 0.13
Nodes (11): BitmapSource, bool, CancellationToken, DispatcherTimer, FrameworkElement, IDisposable, ILogger, Task (+3 more)

### Community 224 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 225 - "required"
Cohesion: 0.05
Nodes (41): buildId, chunkChars, defaultTimeoutMs, forwardedShortcuts, locale, maxConcurrentTransfers, maxIdLength, maxMessageBytes (+33 more)

### Community 226 - ".NewIdentity"
Cohesion: 0.17
Nodes (12): CancellationToken, Fact, NamedPipeServerStream, SecurityIdentifier, Task, TimeSpan, ForeignPipeTests, NeverReadyPrimary (+4 more)

### Community 227 - "Folio.UiTests"
Cohesion: 0.10
Nodes (10): Folio.UiTests, EditorTests, ProcessResult, LaunchSmokeTests, Window, TabMoveTests, Fact, GeneratedRegex (+2 more)

### Community 228 - "helpers.ts"
Cohesion: 0.25
Nodes (13): hastToHtml(), parse(), renderToHtml(), serialize(), findAll(), fixtureDir, fixtureNames(), html() (+5 more)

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

### Community 235 - "PlacementRect"
Cohesion: 0.17
Nodes (8): IReadOnlyList, Point, Vector, TabDropHandler, IReadOnlyList, PlacementRect, Fact, WindowPlacementTests

### Community 236 - "processor.ts"
Cohesion: 0.18
Nodes (17): AbbrDefinition, parseMdast(), parser, remarkFolioSyntax(), serializeDefaults, serializeMdast(), ADR-0030, abbrDefinitionConstruct (+9 more)

### Community 237 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 238 - "SnapManifest.cs"
Cohesion: 0.20
Nodes (12): GeneratedRegex, int, IReadOnlyList, Regex, SnapDefaultsSpec, SnapFileSpec, SnapInput, SnapManifest (+4 more)

### Community 239 - ".The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes"
Cohesion: 0.37
Nodes (6): AutomationElement, Fact, TimeSpan, Window, CommandPaletteTests, Func

### Community 240 - "Window"
Cohesion: 0.12
Nodes (15): Category, DisplayName, GestureText, Id, IsEnabled, Items, Query, SelectedItem (+7 more)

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

### Community 246 - "FakeDropShell"
Cohesion: 0.29
Nodes (5): Placement, IReadOnlyList, List, Size, FakeDropShell

### Community 247 - "syntaxSubSup.ts"
Cohesion: 0.19
Nodes (11): construct(), escape(), inside(), open(), handler(), Spec, sub, subSupSyntax() (+3 more)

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
Cohesion: 0.22
Nodes (6): Control, Host, Point, TabDragDecision, Rect, Window

### Community 254 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 255 - ".Only_the_selected_tab_shows_the_accent_bar"
Cohesion: 0.28
Nodes (6): Chrome, ResourceDictionary, SelectedBar, Fact, TabStyleTests, Border

### Community 256 - "BridgeEndpointOptions"
Cohesion: 0.12
Nodes (13): Action, CancellationToken, IReadOnlyDictionary, TimeProvider, TimeSpan, ValueTask, BridgeDiagnosticLevel, BridgeEndpointOptions (+5 more)

### Community 257 - ".Normalize"
Cohesion: 0.24
Nodes (4): string, RecentPath, InlineData, Theory

### Community 258 - "CommandPaletteFilter"
Cohesion: 0.31
Nodes (4): IEnumerable, int, IReadOnlyList, CommandPaletteFilter

### Community 259 - "SettingsWindowLoadTests"
Cohesion: 0.36
Nodes (5): DependencyObject, Dictionary, Fact, string, SettingsWindowLoadTests

### Community 260 - "FolioSettings"
Cohesion: 0.25
Nodes (11): double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings, HtmlSettings (+3 more)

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

### Community 268 - "NavigationGuard"
Cohesion: 0.17
Nodes (6): CoreWebView2DownloadStartingEventArgs, CoreWebView2LaunchingExternalUriSchemeEventArgs, CoreWebView2NavigationStartingEventArgs, CoreWebView2NewWindowRequestedEventArgs, CoreWebView2PermissionRequestedEventArgs, NavigationGuard

### Community 269 - ".ShellRenderedAsync"
Cohesion: 0.57
Nodes (4): CancellationToken, Task, Window, RenderWait

### Community 270 - ".CreateView"
Cohesion: 0.20
Nodes (9): CancellationToken, Func, int, string, TimeSpan, ValueTask, EditorHostOptions, ViewLabel (+1 more)

### Community 271 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 272 - "properties"
Cohesion: 0.06
Nodes (32): const, description, type, const, description, type, ProtocolConstants, const (+24 more)

### Community 273 - "IUiDispatcher"
Cohesion: 0.11
Nodes (11): bool, HashSet, ILogger, IReadOnlyCollection, List, NotifyCollectionChangedEventArgs, Pending, WaitTracker (+3 more)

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
Cohesion: 0.23
Nodes (7): Folio.Core.Tests.Snap, Folio.Snap, IReadOnlyList, string, Task, TimeSpan, Program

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

### Community 313 - ".SendAsync"
Cohesion: 0.41
Nodes (5): CancellationToken, ValueTask, Fact, Task, WebViewBridgeTransportTests

### Community 314 - "enum"
Cohesion: 0.29
Nodes (7): host, redo, undo, user, enum, type, ChangeOrigin

### Community 315 - "BridgeGenTests"
Cohesion: 0.21
Nodes (5): Folio.BridgeGen, Fact, InlineData, Theory, BridgeGenTests

### Community 316 - "nodes.ts"
Cohesion: 0.17
Nodes (11): ADR-0210, BlockContentMap, ConstructNameMap, mdast, mdast-util-to-markdown, micromark-util-types, PhrasingContentMap, RootContentMap (+3 more)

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

### Community 325 - ".Win32_focus_landing_on_the_host_window_is_passed_to_the_page"
Cohesion: 0.33
Nodes (6): DllImport, Fact, int, Task, EditorFocusTests, JsonElement

### Community 326 - "SchemaReader.cs"
Cohesion: 0.17
Nodes (11): Exception, DocumentEncodingException, SimulatedCrashException, BridgeGenException, ConstantDef, EnumDef, MessageDef, PropertyDef (+3 more)

### Community 327 - "WpfUiDispatcher"
Cohesion: 0.33
Nodes (3): Action, Task, WpfUiDispatcher

### Community 328 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 329 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 330 - "enum"
Cohesion: 0.17
Nodes (12): bridge, debug, error, info, unhandledRejection, warn, ErrorSource, LogLevel (+4 more)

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
Cohesion: 0.31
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

### Community 343 - "KeyState"
Cohesion: 0.43
Nodes (3): int, LibraryImport, KeyState

### Community 344 - "0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor"
Cohesion: 0.22
Nodes (8): 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor, Consequences, Context, Decision, Findings, Not verified (only real keys can show it), References, Tests

### Community 345 - "UiThreadMailbox"
Cohesion: 0.14
Nodes (7): Folio.App.Wpf.Interop, ConcurrentQueue, Dispatcher, HwndSource, int, nint, UiThreadMailbox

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
Cohesion: 0.29
Nodes (5): LogLevel, LogLevelJsonConverter, LogLevelWire, IReadOnlyDictionary, LogWritePayload

### Community 350 - "FolioLogging"
Cohesion: 0.29
Nodes (5): LoggerFactory, ILoggerFactory, LogLevel, Task, FolioLogging

### Community 352 - "AppPagePolicyTests"
Cohesion: 0.28
Nodes (4): CoreWebView2WebMessageReceivedEventArgs, WebMessageVerdict, Fact, AppPagePolicyTests

### Community 353 - "LockdownTests"
Cohesion: 0.44
Nodes (4): Fact, string, Task, LockdownTests

### Community 356 - ".Post"
Cohesion: 0.25
Nodes (3): CoreWebView2AcceleratorKeyPressedEventArgs, CoreWebView2MoveFocusRequestedEventArgs, Action

### Community 357 - "enum"
Cohesion: 0.33
Nodes (6): dark, highContrast, light, ThemeMode, enum, type

### Community 358 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 359 - "Folio.Core.Logging"
Cohesion: 0.12
Nodes (8): Folio.Core.Tests.Logging, Folio.Core.Logging, Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions, LogPrivacy

### Community 360 - "ModeToggleButton"
Cohesion: 0.29
Nodes (4): EventArgs, ICommand, ModeToggleButton, ToggleButton

### Community 361 - "TextEdit"
Cohesion: 0.43
Nodes (3): IReadOnlyList, BridgeTextEdits, TextEdit

### Community 362 - "0070. Shell startup, open-request routing and `--wait` in the WPF shell"
Cohesion: 0.40
Nodes (4): 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context, Decision

### Community 363 - "BridgeException"
Cohesion: 0.40
Nodes (3): IReadOnlyDictionary, JsonElement, BridgeException

### Community 364 - "CommandRegistry"
Cohesion: 0.14
Nodes (13): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+5 more)

### Community 365 - "ErrorCode"
Cohesion: 0.39
Nodes (3): ErrorCode, ErrorCodeJsonConverter, ErrorCodeWire

### Community 366 - "ViewMode"
Cohesion: 0.39
Nodes (4): ViewMode, ViewModeJsonConverter, ViewModeWire, ViewSetModePayload

### Community 367 - ".StopAsync"
Cohesion: 0.18
Nodes (5): Task, Task, long, Task, UiResponsiveness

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

### Community 378 - "PageKind"
Cohesion: 0.48
Nodes (3): PageKind, PageKindJsonConverter, PageKindWire

### Community 379 - "ThemeMode"
Cohesion: 0.48
Nodes (3): ThemeMode, ThemeModeJsonConverter, ThemeModeWire

### Community 380 - "0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out"
Cohesion: 0.33
Nodes (5): 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out, Alternatives considered, Consequences, Context, Decision

### Community 381 - ".Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not"
Cohesion: 0.40
Nodes (4): MouseButton, Fact, UIElement, DocumentTabControlTests

### Community 382 - "enum"
Cohesion: 0.33
Nodes (6): both, hostToPage, pageToHost, Direction, enum, type

### Community 383 - "FakeSurface"
Cohesion: 0.47
Nodes (4): CancellationToken, FrameworkElement, Task, FakeSurface

### Community 384 - "0182. Prune the recent list after first paint, on the thread pool"
Cohesion: 0.40
Nodes (4): 0182. Prune the recent list after first paint, on the thread pool, Context, Decision, References

### Community 385 - "0183. The shell draws the document tab: accent bar, fill and primary text when selected"
Cohesion: 0.40
Nodes (4): 0183. The shell draws the document tab: accent bar, fill and primary text when selected, Context, Decision, References

### Community 386 - "JsonSerializerContext"
Cohesion: 0.40
Nodes (4): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, SnapJsonContext

## Knowledge Gaps
- **1360 isolated node(s):** `Shell`, `BuildInfo`, `TextBox`, `Query`, `StatusText` (+1355 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **24 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `DocumentTabViewModel` connect `DocumentTabViewModel` to `SpareEditorTests`, `IUiDispatcher`, `TabDragTests`, `EditorHostService`, `WindowViewModel`, `MainWindow`, `SessionCoordinator`, `DialogService`, `AppViewModel`, `.CreateRestored`, `BridgeSession`, `.ApplyEdits`, `Folio.ViewModels.Shell`, `WindowViewModelTests`, `SessionStore`, `DocumentTabControl`, `FolioCommand`, `TabEditor`, `PrimaryShell`, `TabEditorTests`, `FakeDialogs`, `TextDocument`, `.NewDocument`, `.Create`, `TabDragDecision`, `DocumentEncoding`?**
  _High betweenness centrality (0.042) - this node is a cross-community bridge._
- **Why does `EditorWebView` connect `EditorWebView` to `WebViewBridgeTransport`, `BridgeEndpoint`, `AppWebEnvironment`, `.Post`, `SpareEditorTests`, `TabEditorTests`, `NavigationGuard`, `RequestBlocker`, `.CreateView`, `EditorKeyboard`, `WebViewHostWindow`, `Fixture`, `EditorHarness`, `UiThreadMailbox`, `BridgeSessionTests`, `EditorHostService`, `Folio.Core.Bridge.Protocol`, `TabEditor`?**
  _High betweenness centrality (0.036) - this node is a cross-community bridge._
- **Why does `BridgeSession` connect `BridgeSession` to `BridgeEndpoint`, `IDisposable`, `FakeDialogs`, `CommandRegistry`, `TextDocument`, `IUiDispatcher`, `BridgeRecords.g.cs`, `BridgeSessionTests`, `LogLevel`, `EditorHostContext`, `Folio.Core.Bridge.Protocol`, `TabEditor`?**
  _High betweenness centrality (0.033) - this node is a cross-community bridge._
- **What connects `Shell`, `BuildInfo`, `TextBox` to the rest of the system?**
  _1360 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05405405405405406 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
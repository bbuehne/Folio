# Graph Report - agent-a1090f54d4fbbdb1c  (2026-12-09)

## Corpus Check
- 328 files · ~177,598 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 4480 nodes · 9715 edges · 270 communities (258 shown, 12 thin omitted)
- Extraction: 89% EXTRACTED · 11% INFERRED · 0% AMBIGUOUS · INFERRED: 1021 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `58fd603d`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- RecentStore
- SchemaReader
- CommandTests
- CommandLineParserTests
- .CreateStore
- SessionStore
- BridgeEndpointTests
- protocol.ts
- agent-sim.mjs
- devDependencies
- Folio.Core.Documents
- Folio.Core.csproj
- DocumentCodecTests
- DocumentTabViewModelTests
- AppViewModel
- SnapManifestTests
- InstanceServerTests
- FakeDialogs
- Folio architecture
- DocumentFileTests
- .Create
- TextDocument
- WindowViewModelTests
- Folio.ViewModels.Shell
- SettingsSchema
- .Split
- BridgeEndpoint
- .ApplyEdits
- WaitTracker
- DocumentTabViewModel
- DocumentEncoding
- PrimaryShell
- SnapRunner
- BridgeClient
- BridgeMessages
- properties
- Folio.Core.Bridge.Protocol
- SettingsStore
- Build Spec: Folio, a Windows document viewer/editor
- RecordingTransport
- InstanceClient
- client.test.ts
- compilerOptions
- Window
- RollingFileLoggerProvider
- version
- properties
- BridgeRecords.g.cs
- SessionJson
- .WriteThenCrashAsync
- .Update
- IpcMessages.cs
- AtomicWriter
- kind
- docId
- FolioApp
- .Resolve
- StoreRecorder
- client.ts
- PrimaryMutex
- .CreateKeyBindings
- definitions
- BridgeContractTests
- Fact
- .ReadFrameAsync
- AppViewModelTests
- transport.ts
- FolioLoggingTests
- generate-large.mjs
- .Compute
- .Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging
- .WriteAllBytes
- properties
- properties
- text.ts
- Task
- Folio.Core.Ipc
- TransferRef
- envelope.ts
- .Fixture_SavedUnchanged_IsByteIdentical
- decisions/README.md
- InstanceServer
- .StartWatching
- TransferAssembler
- Folio: standing rules for agents
- LaunchOptions
- TextRange
- ThemeService
- ReferenceRulesTests
- MainWindow
- WpfUiDispatcher
- FolioLogOptions
- Position
- InstanceIdentityTests
- properties
- .Capture
- ThemeInfo
- enum
- BridgeEnums.g.cs
- .StartAsync
- AutomationProtocolTests
- ShellTests
- OpenRequest
- properties
- .App_output_contains_web_editor_html_and_the_scripts_it_references
- DocFlushResult
- .IsAppOrigin
- .Encode
- .CaptureFrame
- enum
- required
- AppPaths
- IAutomationSurface
- contract.test.ts
- properties
- DocumentTabControl
- .GetFileInformationByHandle
- Folio.Core.Settings
- FolioSettings
- FakeWindowManager
- Selection
- required
- TextEdit
- docId
- .FitTo
- gen-bridge.ts
- CultureInfo
- .Log
- ForwardedShortcut
- FormatInfo
- properties
- protocolVersion
- FakeClock
- AutomationEndpoint
- Execution plan
- M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)
- DialogService
- .Format
- Parsers
- properties
- agent-sim
- 0063. Tab, window and app view model semantics
- ErrorCode
- required
- Type
- JsonSerializerOptions
- Utf8JsonWriter
- JsonConverter
- ErrorSource
- Surface
- ErrorReportPayload
- Beads
- NNNN. Title in plain words
- 0001. Record decisions as ADRs in docs/decisions
- 0002. Repository: GitHub bbuehne/Folio, private, MIT license
- 0003. Bridge, WebView2 hosting and Monaco move into M1
- 0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease)
- 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)
- 0006. Keep the fixture corpus byte-exact in git and in editors
- 0007. Ignore graphify-out/ except GRAPH_REPORT.md
- 0008. Markdown pipeline: unified / remark / rehype, not markdown-it
- 0009. Installer and updates: Velopack
- 0010. Velopack packId must not be "Folio"; uninstall clears only the cache
- 0011. pnpm as the package manager for Folio.Web
- 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI
- 0013. Tectonic: download a pinned release on first use, verify SHA-256
- 0014. Core owns the authoritative document; Monaco is the in-page linearization point
- 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save
- 0016. Files that do not round-trip open read-only
- 0017. Virtual host names under .invalid, with minimal access kinds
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
- 0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4
- 0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases
- 0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model
- 0040. Command-line grammar and exit codes
- 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome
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
- 0064. Command registry and gesture strings
- 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last
- 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore
- 0082. Turning hot exit off keeps existing buffers until the next clean exit
- enum
- AutomationHost
- Connection
- HotExitBufferFormat
- AutomationCaptureTests
- Utf8JsonReader
- ThemeMode
- ViewMode
- ValueTask
- SnapIntegrationTests
- BridgeError
- EolKind
- enum
- .ReadAllBytes
- IpcProtocol
- CommandInvokePayload
- bridge
- renderState.ts
- markdownIsolation.test.ts
- LogWritePayload
- Folio.App.Wpf.Automation
- IClipboard
- Folio.UiTests
- Chrome
- IAutomationHandler
- .AppendInserted
- chunkChars
- maxIdLength
- maxMessageBytes
- maxTransferChars
- transferIdleTimeoutMs
- WindowCapture
- IpcException
- IDisposable
- Third-Party Notices
- AGENTS.md
- playwright.config.ts
- markdown/README.md
- render/README.md
- views/README.md
- vitest.config.ts
- largefile/README.md
- AutomationProtocol
- 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override
- 0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable
- 0112. Render-complete for automation: shell idle now, IAutomationSurface for web views
- 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot
- 0114. No-activate mode: automation and UI test runs never take the foreground
- FolioLogging
- LogLevel
- .CaptureComposed
- enum
- message
- Folio.Snap
- DelegateCommand
- JsonSerializerContext
- IpcChannel
- .HashPath_is_stable_case_and_separator_insensitive_and_hides_the_path
- maxConcurrentTransfers

## God Nodes (most connected - your core abstractions)
1. `TextDocument` - 66 edges
2. `BridgeEndpoint` - 61 edges
3. `DocumentTabViewModel` - 53 edges
4. `BridgeEndpointTests` - 51 edges
5. `definitions` - 47 edges
6. `RecentStore` - 46 edges
7. `AppViewModel` - 45 edges
8. `WindowViewModel` - 45 edges
9. `SessionStore` - 43 edges
10. `CommandLineParserTests` - 42 edges

## Surprising Connections (you probably didn't know these)
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `BridgeEndpointTests` --references--> `BridgeRequestType`  [EXTRACTED]
  tests/Folio.Core.Tests/Bridge/BridgeEndpointTests.cs → src/Folio.Core/Bridge/BridgeMessageType.cs
- `HeldSave` --references--> `TextDocument`  [EXTRACTED]
  tests/Folio.ViewModels.Tests/DocumentTabViewModelTests.cs → src/Folio.Core/Documents/TextDocument.cs
- `AutomationProtocolTests` --references--> `AutomationClient`  [EXTRACTED]
  tests/Folio.Core.Tests/Ipc/AutomationProtocolTests.cs → src/Folio.Core/Ipc/AutomationClient.cs
- `FakeAutomation` --implements--> `IAutomationHandler`  [EXTRACTED]
  tests/Folio.Core.Tests/Ipc/AutomationProtocolTests.cs → src/Folio.Core/Ipc/AutomationCommands.cs

## Import Cycles
- None detected.

## Communities (270 total, 12 thin omitted)

### Community 0 - "RecentStore"
Cohesion: 0.06
Nodes (37): JsonArray, string, RecentPath, bool, CancellationToken, IEnumerable, int, IReadOnlyList (+29 more)

### Community 1 - "SchemaReader"
Cohesion: 0.08
Nodes (28): Folio.BridgeGen, JsonProperty, Fact, InlineData, Theory, BridgeGenTests, HashSet, IReadOnlyDictionary (+20 more)

### Community 2 - "CommandTests"
Cohesion: 0.06
Nodes (24): CancellationToken, Dictionary, Exception, Func, IReadOnlyList, Task, CommandExecutionResult, CommandRegistry (+16 more)

### Community 3 - "CommandLineParserTests"
Cohesion: 0.07
Nodes (14): char, Folio.Core.Tests.CommandLine, InlineValue, Name, IReadOnlyList, string, CommandLineParser, CommandLineAction (+6 more)

### Community 4 - ".CreateStore"
Cohesion: 0.24
Nodes (7): CancellationToken, Fact, InlineData, Task, Theory, SessionStoreTests, SessionAssert

### Community 5 - "SessionStore"
Cohesion: 0.07
Nodes (36): DateTime, HotExitReference, bool, CancellationToken, ConditionalWeakTable, DateTimeOffset, Dictionary, HashSet (+28 more)

### Community 6 - "BridgeEndpointTests"
Cohesion: 0.17
Nodes (10): CancellationToken, Dictionary, Fact, InlineData, int, IReadOnlyDictionary, List, Task (+2 more)

### Community 7 - "protocol.ts"
Cohesion: 0.05
Nodes (42): ADR-0014, ADR-0024, ADR-0025, ApplyEditsReason, ChangeOrigin, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult (+34 more)

### Community 8 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 9 - "devDependencies"
Cohesion: 0.05
Nodes (40): ajv, eslint, @eslint/js, globals, happy-dom, @playwright/test, devDependencies, ajv (+32 more)

### Community 10 - "Folio.Core.Documents"
Cohesion: 0.16
Nodes (7): Folio.Core.Tests.IO, Folio.Core.Tests.Session, Folio.Core.Tests.Documents, Folio.Core.Session, Folio.Core.IO, Folio.Core.Text, Folio.Core.Documents

### Community 11 - "Folio.Core.csproj"
Cohesion: 0.06
Nodes (32): CommunityToolkit.Mvvm, FlaUI.Core, FlaUI.UIA3, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Abstractions, net10.0-windows, Microsoft.NET.Sdk, net10.0 (+24 more)

### Community 12 - "DocumentCodecTests"
Cohesion: 0.14
Nodes (5): Fact, InlineData, ReadOnlySpan, Theory, DocumentCodecTests

### Community 13 - "DocumentTabViewModelTests"
Cohesion: 0.15
Nodes (10): byte, CancellationToken, DocumentTabViewModel, Fact, InlineData, Task, TaskCompletionSource, Theory (+2 more)

### Community 14 - "AppViewModel"
Cohesion: 0.05
Nodes (30): Dispatcher, ObservableObject, Dictionary, MainWindow, WindowManager, bool, CancellationToken, Dictionary (+22 more)

### Community 15 - "SnapManifestTests"
Cohesion: 0.06
Nodes (28): Folio.Core.Tests.Snap, Folio.Snap, Exception, DocumentEncodingException, SimulatedCrashException, Fact, InlineData, string (+20 more)

### Community 16 - "InstanceServerTests"
Cohesion: 0.17
Nodes (15): Payload, CancellationToken, ConcurrentQueue, InlineData, Task, Theory, InstanceServerTests, JsonElement (+7 more)

### Community 17 - "FakeDialogs"
Cohesion: 0.12
Nodes (17): Message, IReadOnlyList, Task, ConfirmRequest, IDialogService, OpenFileRequest, SaveFileRequest, UnsavedChangesChoice (+9 more)

### Community 18 - "Folio architecture"
Cohesion: 0.05
Nodes (36): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+28 more)

### Community 19 - "DocumentFileTests"
Cohesion: 0.22
Nodes (5): CancellationToken, Fact, SupportedOSPlatform, Task, DocumentFileTests

### Community 20 - ".Create"
Cohesion: 0.20
Nodes (7): Fact, InlineData, MemberData, Task, Theory, TheoryData, HotExitBufferFormatTests

### Community 21 - "TextDocument"
Cohesion: 0.12
Nodes (11): Encoder, IncrementalHash, ReadOnlyReason, LineEnding, LineEndingCounts, LineEndings, LineEndingStyle, int (+3 more)

### Community 22 - "WindowViewModelTests"
Cohesion: 0.17
Nodes (7): CancellationToken, Task, DocumentTabViewModel, Fact, Task, WindowViewModel, WindowViewModelTests

### Community 23 - "Folio.ViewModels.Shell"
Cohesion: 0.08
Nodes (21): Folio.App.Wpf.Tests, Folio.App.Wpf.Services, Folio.ViewModels.Commands, Folio.ViewModels.Tests, Folio.App.Wpf.Input, Folio.Core.Tests.Recent, Folio.ViewModels, Folio.ViewModels.Shell (+13 more)

### Community 24 - "SettingsSchema"
Cohesion: 0.11
Nodes (17): JsonDocumentOptions, SettingsDiagnostic, SettingsDiagnosticCode, SettingsDiagnosticSeverity, IReadOnlyList, JsonNode, JsonObject, List (+9 more)

### Community 25 - ".Split"
Cohesion: 0.16
Nodes (14): Chunks, Ref, TransferChunk, TransferRef, Dictionary, int, IReadOnlyList, long (+6 more)

### Community 26 - "BridgeEndpoint"
Cohesion: 0.07
Nodes (37): CancellationTokenRegistration, EventSubscription, PendingRequest, RequestHandler, Action, bool, CancellationToken, CancellationTokenSource (+29 more)

### Community 27 - ".ApplyEdits"
Cohesion: 0.19
Nodes (6): TextEdit, IReadOnlyList, Fact, InlineData, Theory, TextDocumentEditTests

### Community 28 - "WaitTracker"
Cohesion: 0.09
Nodes (14): NotifyCollectionChangedEventArgs, bool, HashSet, ILogger, IReadOnlyCollection, List, Pending, WaitTracker (+6 more)

### Community 29 - "DocumentTabViewModel"
Cohesion: 0.12
Nodes (17): SaveResult, CancellationToken, IReadOnlyList, Task, bool, CancellationToken, Exception, Func (+9 more)

### Community 30 - "DocumentEncoding"
Cohesion: 0.16
Nodes (12): DecoderFallback, EncoderFallback, Encoding, CancellationToken, int, ReadOnlySpan, DocumentCodec, byte (+4 more)

### Community 31 - "PrimaryShell"
Cohesion: 0.11
Nodes (14): AutomationHost, DispatcherUnhandledExceptionEventArgs, Application, ILogger, string, App, bool, CancellationToken (+6 more)

### Community 32 - "SnapRunner"
Cohesion: 0.15
Nodes (15): CancellationToken, JsonTypeInfo, Task, TimeSpan, AutomationClient, SnapShot, CancellationToken, Dictionary (+7 more)

### Community 33 - "BridgeClient"
Cohesion: 0.15
Nodes (9): isMessageType(), pageReceives(), PayloadOf, ResultOf, BridgeClient, isObject(), toRequestError(), serializeEnvelope() (+1 more)

### Community 34 - "BridgeMessages"
Cohesion: 0.07
Nodes (34): CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload, DocFlushPayload, DocFlushResult, DocGetTextPayload, DocGetTextResult (+26 more)

### Community 35 - "properties"
Cohesion: 0.07
Nodes (30): id, kind, type, v, description, type, Envelope, description (+22 more)

### Community 36 - "Folio.Core.Bridge.Protocol"
Cohesion: 0.10
Nodes (13): Folio.Core.Bridge, Folio.Core.Bridge.Protocol, Folio.Core.Tests.Bridge, IReadOnlyDictionary, JsonElement, BridgeException, long, BridgeVersion (+5 more)

### Community 37 - "SettingsStore"
Cohesion: 0.12
Nodes (17): FileRead, FileSystemWatcher, ParseResult, Action, bool, Func, int, IReadOnlyList (+9 more)

### Community 38 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.07
Nodes (27): Folio, 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats (+19 more)

### Community 39 - "RecordingTransport"
Cohesion: 0.09
Nodes (23): CancellationToken, ValueTask, BridgeDiagnostic, IBridgeTransport, CancellationToken, DateTimeOffset, Func, HelloResult (+15 more)

### Community 40 - "InstanceClient"
Cohesion: 0.25
Nodes (11): bool, CancellationToken, Func, IReadOnlyList, JsonTypeInfo, NamedPipeClientStream, Task, TimeSpan (+3 more)

### Community 41 - "client.test.ts"
Cohesion: 0.12
Nodes (19): DiagnosticLevel, DocOpenPayload, TransferChunk, TransferRef, Incoming, isHigh(), isLow(), splitPayload() (+11 more)

### Community 42 - "compilerOptions"
Cohesion: 0.07
Nodes (27): *.config.ts, DOM, DOM.Iterable, ES2023, node, scripts, src, tests (+19 more)

### Community 43 - "Window"
Cohesion: 0.08
Nodes (26): App.Theme, CloseTab, EnumEquals, VisibleWhen, DataContext.CloseTab, EncodingDisplay, Format.DisplayName, IsDirty (+18 more)

### Community 44 - "RollingFileLoggerProvider"
Cohesion: 0.12
Nodes (15): DateOnly, FileInfo, ILoggerProvider, bool, Channel, DateTimeOffset, Exception, FileStream (+7 more)

### Community 45 - "version"
Cohesion: 0.08
Nodes (27): content, displayName, languageId, newLineEol, readOnly, version, type, DocApplyEditsResult (+19 more)

### Community 46 - "properties"
Cohesion: 0.09
Nodes (23): $ref, DocApplyEditsPayload, description, properties, type, description, items, type (+15 more)

### Community 47 - "BridgeRecords.g.cs"
Cohesion: 0.12
Nodes (26): IReadOnlyDictionary, IReadOnlyList, CommandInvokePayload, DocApplyEditsPayload, DocApplyEditsResult, DocChangedPayload, DocFlushPayload, DocFlushResult (+18 more)

### Community 48 - "SessionJson"
Cohesion: 0.13
Nodes (14): JsonNode, JsonObject, JsonSerializerOptions, List, ReadOnlySpan, SessionJson, int, IReadOnlyDictionary (+6 more)

### Community 49 - ".WriteThenCrashAsync"
Cohesion: 0.14
Nodes (13): Buffer, Session, Action, Exception, int, long, TimeProvider, TimeSpan (+5 more)

### Community 50 - ".Update"
Cohesion: 0.22
Nodes (4): Fact, InlineData, Theory, SettingsStoreTests

### Community 51 - "IpcMessages.cs"
Cohesion: 0.10
Nodes (18): List, JsonElement, AutomationCapturedPayload, AutomationEmptyPayload, AutomationOpenWindowPayload, AutomationRenderedPayload, AutomationSetThemePayload, AutomationWaitRenderedPayload (+10 more)

### Community 52 - "AtomicWriter"
Cohesion: 0.20
Nodes (12): IOException, CancellationToken, Exception, FileStream, int, List, ReadOnlySpan, AtomicWriter (+4 more)

### Community 53 - "kind"
Cohesion: 0.08
Nodes (25): both, event, hostToPage, pageToHost, request, response, properties, type (+17 more)

### Community 54 - "docId"
Cohesion: 0.09
Nodes (23): DocFlushPayload, DocGetTextPayload, ViewStatePayload, description, properties, required, type, description (+15 more)

### Community 55 - "FolioApp"
Cohesion: 0.22
Nodes (7): AutomationElement, Func, string, FolioApp, Fact, Fact, UIA3Automation

### Community 56 - ".Resolve"
Cohesion: 0.17
Nodes (9): Func, SpecialFolder, Fact, Func, InlineData, SpecialFolder, string, Theory (+1 more)

### Community 57 - "StoreRecorder"
Cohesion: 0.13
Nodes (15): EventArgs, RecentChangedEventArgs, Action, Exception, IReadOnlyList, TimeSpan, SettingsChangedEventArgs, SettingsDiagnosticsChangedEventArgs (+7 more)

### Community 58 - "client.ts"
Cohesion: 0.11
Nodes (21): DirectionOf, HostEventType, HostRequestType, KindOf, MAX_TYPE_LENGTH, MessageMeta, MessageType, PageEventType (+13 more)

### Community 59 - "PrimaryMutex"
Cohesion: 0.24
Nodes (6): ManualResetEventSlim, Func, int, TaskCompletionSource, PrimaryMutex, Thread

### Community 60 - ".CreateKeyBindings"
Cohesion: 0.11
Nodes (14): KeyBinding, KeyGesture, ModifierKeys, Action, FrozenDictionary, IEnumerable, IReadOnlyList, Key (+6 more)

### Community 61 - "definitions"
Cohesion: 0.08
Nodes (23): editor, host, preview, redo, undo, user, enum, type (+15 more)

### Community 62 - "BridgeContractTests"
Cohesion: 0.10
Nodes (12): IReadOnlyList, BridgeTextEdits, int, DecodeResult, EnvelopeCodec, Fact, JsonNode, JsonTypeInfo (+4 more)

### Community 64 - ".ReadFrameAsync"
Cohesion: 0.18
Nodes (12): CancellationToken, int, ReadOnlyMemory, Stream, ValueTask, IpcFraming, CancellationToken, Fact (+4 more)

### Community 65 - "AppViewModelTests"
Cohesion: 0.20
Nodes (3): Fact, Task, AppViewModelTests

### Community 66 - "transport.ts"
Cohesion: 0.15
Nodes (9): APP_ORIGIN, createBridgeTransport(), GuardWindow, isAppTopWindow(), BridgeTransport, findWebView(), MessageListener, WebView2Transport (+1 more)

### Community 67 - "FolioLoggingTests"
Cohesion: 0.30
Nodes (4): Fact, string, Task, FolioLoggingTests

### Community 68 - "generate-large.mjs"
Cohesion: 0.13
Nodes (18): assertOutsideFixtures(), EXT, FIXTURES_DIR, generate(), HERE, isInside(), KINDS, main() (+10 more)

### Community 69 - ".Compute"
Cohesion: 0.17
Nodes (10): Folio.Core.Tests, CancellationToken, ReadOnlySpan, Stream, Task, ContentHash, Fact, string (+2 more)

### Community 70 - ".Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging"
Cohesion: 0.24
Nodes (8): HostProcess, CancellationToken, Channel, Fact, Process, Task, HostProcess, ProcessSingleInstanceTests

### Community 71 - ".WriteAllBytes"
Cohesion: 0.22
Nodes (7): ICollection, Func, int, ReadOnlySpan, AtomicFile, Fact, AtomicFileTests

### Community 72 - "properties"
Cohesion: 0.12
Nodes (17): description, $ref, description, items, type, DocChangedPayload, DocSavedPayload, description (+9 more)

### Community 73 - "properties"
Cohesion: 0.10
Nodes (21): cursor, firstVisibleLine, scrollTop, selections, viewMode, zoom, $ref, EditorViewState (+13 more)

### Community 74 - "text.ts"
Cohesion: 0.17
Nodes (18): fromMonacoChanges(), MonacoContentChange, MonacoRange, ADR-0049, TextEdit, isHigh(), isLow(), LfHash (+10 more)

### Community 75 - "Task"
Cohesion: 0.20
Nodes (13): AutomationCaptured, AutomationOpenWindow, AutomationRendered, AutomationTheme, AutomationWindowOpened, CancellationToken, Exception, int (+5 more)

### Community 76 - "Folio.Core.Ipc"
Cohesion: 0.13
Nodes (9): Folio.Core.Tests.Ipc, Folio.Core.Paths, Folio.Core.Tests.Logging, Folio.Core.Logging, Folio.Core.CommandLine, Folio.Core.Ipc, Folio.Core.Tests.Paths, int (+1 more)

### Community 77 - "TransferRef"
Cohesion: 0.10
Nodes (20): chunkCount, sha256, totalLength, transferId, $ref, TransferRef, chunkCount, sha256 (+12 more)

### Community 78 - "envelope.ts"
Cohesion: 0.18
Nodes (19): PROTOCOL, decodeEnvelope(), DecodeResult, ERROR_CODES, fail(), isInt(), isObject(), isValidId() (+11 more)

### Community 79 - ".Fixture_SavedUnchanged_IsByteIdentical"
Cohesion: 0.11
Nodes (13): Task, Dictionary, Fact, JsonElement, Lazy, MemberData, Task, Theory (+5 more)

### Community 80 - "decisions/README.md"
Cohesion: 0.08
Nodes (20): 0055. Logging: Microsoft.Extensions.Logging API with an in-house rolling file sink, Consequences, Context, Decision, Privacy policy (applies to all code that logs), 0070. Shell startup, open-request routing and `--wait` in the WPF shell, Consequences, Context (+12 more)

### Community 81 - "InstanceServer"
Cohesion: 0.14
Nodes (13): IAsyncDisposable, NamedPipeServerStream, Action, CancellationTokenSource, ConcurrentDictionary, Exception, int, OpenRequestHandler (+5 more)

### Community 82 - ".StartWatching"
Cohesion: 0.24
Nodes (8): Fact, InlineData, string, Task, Theory, SettingsStoreLiveTests, Func, Task

### Community 83 - "TransferAssembler"
Cohesion: 0.15
Nodes (7): BridgeRequestError, Held, BridgeError, ErrorCode, error(), failed(), TransferAssembler

### Community 84 - "Folio: standing rules for agents"
Cohesion: 0.12
Nodes (16): Agent Context Profiles, Beads (bd 1.2.2), Beads Issue Tracker, Build and test, Commits, File preservation (SPEC 5.3, 9.9), Folio: standing rules for agents, Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes) (+8 more)

### Community 85 - "LaunchOptions"
Cohesion: 0.10
Nodes (14): Folio.App.Wpf.Interop, bool, ConsoleOutput, int, LibraryImport, MarshalAs, uint, NativeMethods (+6 more)

### Community 86 - "TextRange"
Cohesion: 0.12
Nodes (17): endColumn, endLine, startColumn, startLine, TextRange, $ref, $ref, endColumn (+9 more)

### Community 87 - "ThemeService"
Cohesion: 0.22
Nodes (8): bool, ILogger, string, ThemeService, IThemeService, ThemeVariant, FixedTheme, FakeTheme

### Community 88 - "ReferenceRulesTests"
Cohesion: 0.21
Nodes (6): Assembly, Folio.Architecture.Tests, ArchitectureRules, Fact, string, ReferenceRulesTests

### Community 89 - "MainWindow"
Cohesion: 0.12
Nodes (9): CancelEventArgs, bool, DependencyObject, EventArgs, ILogger, PropertyChangedEventArgs, Task, MainWindow (+1 more)

### Community 90 - "WpfUiDispatcher"
Cohesion: 0.33
Nodes (3): Action, Task, WpfUiDispatcher

### Community 91 - "FolioLogOptions"
Cohesion: 0.33
Nodes (5): Action, LogLevel, TimeProvider, TimeSpan, FolioLogOptions

### Community 92 - "Position"
Cohesion: 0.14
Nodes (16): column, line, $ref, Position, ViewRevealPayload, $ref, description, properties (+8 more)

### Community 93 - "InstanceIdentityTests"
Cohesion: 0.29
Nodes (3): Fact, string, InstanceIdentityTests

### Community 94 - "properties"
Cohesion: 0.08
Nodes (31): DocOpenPayload, type, description, properties, type, properties, properties, type (+23 more)

### Community 95 - ".Capture"
Cohesion: 0.23
Nodes (8): AutomationElement, Bitmap, int, LibraryImport, MarshalAs, uint, NativeRect, WindowCapture

### Community 96 - "ThemeInfo"
Cohesion: 0.13
Nodes (15): accent, mode, reducedMotion, description, type, ThemeInfo, $ref, accent (+7 more)

### Community 97 - "enum"
Cohesion: 0.13
Nodes (15): bad_request, cancelled, conflict, forbidden, internal, not_found, timeout, too_large (+7 more)

### Community 98 - "BridgeEnums.g.cs"
Cohesion: 0.25
Nodes (6): ApplyEditsReason, ApplyEditsReasonJsonConverter, ApplyEditsReasonWire, Kind, KindJsonConverter, KindWire

### Community 99 - ".StartAsync"
Cohesion: 0.15
Nodes (15): ValueTask, string, InstanceIdentity, CancellationToken, OpenRequestHandler, Task, TimeSpan, ValueTask (+7 more)

### Community 100 - "AutomationProtocolTests"
Cohesion: 0.12
Nodes (9): FakeAutomation, IAsyncLifetime, ConcurrentQueue, InlineData, string, Theory, ValueTask, AutomationDisabledTests (+1 more)

### Community 101 - "ShellTests"
Cohesion: 0.22
Nodes (5): IReadOnlyList, Process, TimeSpan, Bitmap, ShellTests

### Community 102 - "OpenRequest"
Cohesion: 0.15
Nodes (11): OpenTarget, CancellationToken, IReadOnlyList, Task, TaskCompletionSource, OpenRequest, WaitCompletion, CancellationToken (+3 more)

### Community 103 - "properties"
Cohesion: 0.18
Nodes (11): HelloResult, description, properties, type, description, type, locale, settings (+3 more)

### Community 104 - ".App_output_contains_web_editor_html_and_the_scripts_it_references"
Cohesion: 0.33
Nodes (4): Fact, GeneratedRegex, Regex, WebOutputTests

### Community 105 - "DocFlushResult"
Cohesion: 0.15
Nodes (13): length, lfSha256, DocFlushResult, description, properties, required, type, description (+5 more)

### Community 106 - ".IsAppOrigin"
Cohesion: 0.22
Nodes (7): ReadOnlySpan, string, OriginValidator, Fact, InlineData, Theory, OriginValidatorTests

### Community 107 - ".Encode"
Cohesion: 0.22
Nodes (9): Column, Line, CancellationToken, int, SafeFileHandle, Task, DocumentFile, ReadOnlyMemory (+1 more)

### Community 108 - ".CaptureFrame"
Cohesion: 0.21
Nodes (10): Int32Rect, NativePoint, int, LibraryImport, MarshalAs, NativeRect, uint, CaptureNativeMethods (+2 more)

### Community 109 - "enum"
Cohesion: 0.17
Nodes (12): bridge, debug, error, info, unhandledRejection, warn, ErrorSource, LogLevel (+4 more)

### Community 110 - "required"
Cohesion: 0.18
Nodes (12): buildId, forwardedShortcuts, locale, page, protocolVersion, settings, theme, HelloPayload (+4 more)

### Community 111 - "AppPaths"
Cohesion: 0.20
Nodes (7): Func, string, AutomationLaunchPolicy, string, AppPaths, Fact, AutomationPolicyTests

### Community 112 - "IAutomationSurface"
Cohesion: 0.11
Nodes (15): BitmapSource, bool, CancellationToken, ConditionalWeakTable, FrameworkElement, IDisposable, IReadOnlyList, Task (+7 more)

### Community 113 - "contract.test.ts"
Cohesion: 0.23
Nodes (10): MESSAGES, ADR-0023, ADR-0046, ajv, contractDir, goldenFiles(), payloadValidator(), readJson() (+2 more)

### Community 114 - "properties"
Cohesion: 0.25
Nodes (8): const, description, type, ProtocolConstants, defaultTimeoutMs, description, properties, type

### Community 115 - "DocumentTabControl"
Cohesion: 0.10
Nodes (13): AutomationControlType, AutomationPeer, Border, Folio.App.Wpf.Controls, DependencyProperty, FrameworkElementAutomationPeer, MouseButtonEventArgs, DependencyObject (+5 more)

### Community 116 - ".GetFileInformationByHandle"
Cohesion: 0.23
Nodes (8): ByHandleFileInformation, LibraryImport, MarshalAs, SafeFileHandle, SupportedOSPlatform, uint, ByHandleFileInformation, FileLinks

### Community 117 - "Folio.Core.Settings"
Cohesion: 0.22
Nodes (6): Folio.Core.Settings, Folio.Core.Tests.Settings, JsonNode, JsonObject, SettingsSchemaTestAccess, TempSettingsDir

### Community 118 - "FolioSettings"
Cohesion: 0.30
Nodes (11): double, int, long, AutosaveSettings, EditorSettings, FileAssociationSettings, FolioSettings, HtmlSettings (+3 more)

### Community 119 - "FakeWindowManager"
Cohesion: 0.27
Nodes (7): From, Tab, DocumentTabViewModel, List, WindowViewModel, FakeWindowManager, To

### Community 120 - "Selection"
Cohesion: 0.18
Nodes (11): active, anchor, $ref, $ref, Selection, active, anchor, description (+3 more)

### Community 121 - "required"
Cohesion: 0.18
Nodes (11): fontFamily, fontSize, insertSpaces, lineNumbers, minimap, tabSize, wordWrap, EditorSettings (+3 more)

### Community 122 - "TextEdit"
Cohesion: 0.18
Nodes (11): range, text, TextEdit, range, text, $ref, type, description (+3 more)

### Community 123 - "docId"
Cohesion: 0.09
Nodes (24): altVersionId, baseVersion, changes, docId, edits, highlight, keepScroll, origin (+16 more)

### Community 124 - ".FitTo"
Cohesion: 0.40
Nodes (3): IReadOnlyList, Fact, WindowPlacementTests

### Community 125 - "gen-bridge.ts"
Cohesion: 0.18
Nodes (10): bridgeGenProject, config, csharpOutDir, protocolPath, repoRoot, result, schema, schemaPath (+2 more)

### Community 126 - "CultureInfo"
Cohesion: 0.36
Nodes (5): CultureInfo, IValueConverter, Type, EnumEqualsConverter, VisibleWhenConverter

### Community 127 - ".Log"
Cohesion: 0.24
Nodes (6): EventId, Func, IDisposable, ILogger, LogLevel, FileLogger

### Community 128 - "ForwardedShortcut"
Cohesion: 0.25
Nodes (8): type, type, ForwardedShortcut, description, properties, type, chord, commandId

### Community 129 - "FormatInfo"
Cohesion: 0.20
Nodes (9): DocumentTabViewModel, Func, string, WorkspaceCommands, FrozenDictionary, IReadOnlyList, FormatInfo, ViewMode (+1 more)

### Community 130 - "properties"
Cohesion: 0.25
Nodes (8): type, additionalProperties, type, properties, additionalProperties, type, args, context

### Community 131 - "protocolVersion"
Cohesion: 0.20
Nodes (10): type, properties, $ref, buildId, page, protocolVersion, const, description (+2 more)

### Community 132 - "FakeClock"
Cohesion: 0.24
Nodes (7): DateTimeOffset, FakeClock, DateTimeOffset, long, TickingTime, TimeProvider, TimeZoneInfo

### Community 133 - "AutomationEndpoint"
Cohesion: 0.19
Nodes (9): AutomationViewMode, CancellationToken, Func, JsonTypeInfo, Task, TimeSpan, AutomationEndpoint, Timeout (+1 more)

### Community 134 - "Execution plan"
Cohesion: 0.22
Nodes (8): 1. Beads layout, 2. Graphify, 3. Who does what (subagent model policy), 4. Parallelism, 5. Subagent brief template, 6. Gates, 7. Known risks to watch, Execution plan

### Community 135 - "M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)"
Cohesion: 0.22
Nodes (8): Blockers, Built, Decisions, Deferred, Gate M0 results (2026-12-09), Known issues / follow-ups, M0 Scaffold  (status: gate passed, tag m0, 2026-12-09), Progress

### Community 136 - "DialogService"
Cohesion: 0.21
Nodes (8): Folio.App.Wpf.Dialogs, IReadOnlyList, object, DialogButton, ShellDialog, IReadOnlyList, Task, DialogService

### Community 137 - ".Format"
Cohesion: 0.36
Nodes (5): DateTimeOffset, Exception, LogLevel, StringBuilder, LogLineFormatter

### Community 138 - "Parsers"
Cohesion: 0.36
Nodes (3): JsonElement, Parsers, TryParse

### Community 139 - "properties"
Cohesion: 0.22
Nodes (9): properties, $ref, additionalProperties, description, type, code, details, retryable (+1 more)

### Community 140 - "agent-sim"
Cohesion: 0.22
Nodes (8): agent-sim, Content mutations (`--mutation`), Output, Safety, Save patterns (`--pattern`), Tests, Timing, Windows behaviour (observed, Windows 11, Node 24)

### Community 141 - "0063. Tab, window and app view model semantics"
Cohesion: 0.25
Nodes (7): 0063. Tab, window and app view model semantics, Alternatives considered, Amendment 2026-12-09 (folio-72m.19), Consequences, Context, Decision, References

### Community 142 - "ErrorCode"
Cohesion: 0.39
Nodes (3): ErrorCode, ErrorCodeJsonConverter, ErrorCodeWire

### Community 143 - "required"
Cohesion: 0.25
Nodes (8): chunkChars, defaultTimeoutMs, maxConcurrentTransfers, maxIdLength, maxMessageBytes, maxTransferChars, transferIdleTimeoutMs, required

### Community 144 - "Type"
Cohesion: 0.39
Nodes (4): Type, PageKind, PageKindJsonConverter, PageKindWire

### Community 145 - "JsonSerializerOptions"
Cohesion: 0.43
Nodes (4): JsonSerializerOptions, Milestone, MilestoneJsonConverter, MilestoneWire

### Community 146 - "Utf8JsonWriter"
Cohesion: 0.39
Nodes (4): ChangeOrigin, ChangeOriginJsonConverter, ChangeOriginWire, Utf8JsonWriter

### Community 147 - "JsonConverter"
Cohesion: 0.39
Nodes (4): JsonConverter, Direction, DirectionJsonConverter, DirectionWire

### Community 148 - "ErrorSource"
Cohesion: 0.39
Nodes (4): ErrorSource, ErrorSourceJsonConverter, ErrorSourceWire, ErrorReportPayload

### Community 149 - "Surface"
Cohesion: 0.39
Nodes (4): Surface, SurfaceJsonConverter, SurfaceWire, ViewReadyPayload

### Community 150 - "ErrorReportPayload"
Cohesion: 0.20
Nodes (10): source, ErrorReportPayload, description, properties, required, type, source, stack (+2 more)

### Community 151 - "Beads"
Cohesion: 0.29
Nodes (6): Beads, Core CLI Workflow, First Step, Preferred Route, Rules, What Belongs In Beads

### Community 152 - "NNNN. Title in plain words"
Cohesion: 0.29
Nodes (6): Alternatives considered, Consequences, Context, Decision, NNNN. Title in plain words, References

### Community 153 - "0001. Record decisions as ADRs in docs/decisions"
Cohesion: 0.29
Nodes (6): 0001. Record decisions as ADRs in docs/decisions, Alternatives considered, Consequences, Context, Decision, References

### Community 154 - "0002. Repository: GitHub bbuehne/Folio, private, MIT license"
Cohesion: 0.29
Nodes (6): 0002. Repository: GitHub bbuehne/Folio, private, MIT license, Alternatives considered, Consequences, Context, Decision, References

### Community 155 - "0003. Bridge, WebView2 hosting and Monaco move into M1"
Cohesion: 0.29
Nodes (6): 0003. Bridge, WebView2 hosting and Monaco move into M1, Alternatives considered, Consequences, Context, Decision, References

### Community 156 - "0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease)"
Cohesion: 0.29
Nodes (6): 0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease), Alternatives considered, Consequences, Context, Decision, References

### Community 157 - "0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)"
Cohesion: 0.29
Nodes (6): 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet), Alternatives considered, Consequences, Context, Decision, References

### Community 158 - "0006. Keep the fixture corpus byte-exact in git and in editors"
Cohesion: 0.29
Nodes (6): 0006. Keep the fixture corpus byte-exact in git and in editors, Alternatives considered, Consequences, Context, Decision, References

### Community 159 - "0007. Ignore graphify-out/ except GRAPH_REPORT.md"
Cohesion: 0.29
Nodes (6): 0007. Ignore graphify-out/ except GRAPH_REPORT.md, Alternatives considered, Consequences, Context, Decision, References

### Community 160 - "0008. Markdown pipeline: unified / remark / rehype, not markdown-it"
Cohesion: 0.29
Nodes (6): 0008. Markdown pipeline: unified / remark / rehype, not markdown-it, Alternatives considered, Consequences, Context, Decision, References

### Community 161 - "0009. Installer and updates: Velopack"
Cohesion: 0.29
Nodes (6): 0009. Installer and updates: Velopack, Alternatives considered, Consequences, Context, Decision, References

### Community 162 - "0010. Velopack packId must not be "Folio"; uninstall clears only the cache"
Cohesion: 0.29
Nodes (6): 0010. Velopack packId must not be "Folio"; uninstall clears only the cache, Alternatives considered, Consequences, Context, Decision, References

### Community 163 - "0011. pnpm as the package manager for Folio.Web"
Cohesion: 0.29
Nodes (6): 0011. pnpm as the package manager for Folio.Web, Alternatives considered, Consequences, Context, Decision, References

### Community 164 - "0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI"
Cohesion: 0.29
Nodes (6): 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI, Alternatives considered, Consequences, Context, Decision, References

### Community 165 - "0013. Tectonic: download a pinned release on first use, verify SHA-256"
Cohesion: 0.29
Nodes (6): 0013. Tectonic: download a pinned release on first use, verify SHA-256, Alternatives considered, Consequences, Context, Decision, References

### Community 166 - "0014. Core owns the authoritative document; Monaco is the in-page linearization point"
Cohesion: 0.29
Nodes (6): 0014. Core owns the authoritative document; Monaco is the in-page linearization point, Alternatives considered, Consequences, Context, Decision, References

### Community 167 - "0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save"
Cohesion: 0.29
Nodes (6): 0015. Edit protocol in line/column ranges; per-line terminators in Core; hash check before save, Alternatives considered, Consequences, Context, Decision, References

### Community 168 - "0016. Files that do not round-trip open read-only"
Cohesion: 0.29
Nodes (6): 0016. Files that do not round-trip open read-only, Alternatives considered, Consequences, Context, Decision, References

### Community 169 - "0017. Virtual host names under .invalid, with minimal access kinds"
Cohesion: 0.29
Nodes (6): 0017. Virtual host names under .invalid, with minimal access kinds, Alternatives considered, Consequences, Context, Decision, References

### Community 170 - "0018. One WebView2 per tab, created lazily, with a spare and suspension"
Cohesion: 0.29
Nodes (6): 0018. One WebView2 per tab, created lazily, with a spare and suspension, Alternatives considered, Consequences, Context, Decision, References

### Community 171 - "0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core"
Cohesion: 0.29
Nodes (6): 0019. Tab tear-off: try reparenting the WebView2, fall back to recreating from Core, Alternatives considered, Consequences, Context, Decision, References

### Community 172 - "0020. Separate WebView2 user data folder (not a profile) for user content"
Cohesion: 0.29
Nodes (6): 0020. Separate WebView2 user data folder (not a profile) for user content, Alternatives considered, Consequences, Context, Decision, References

### Community 173 - "0021. Remote content in user HTML: blocked by default, one-click allow per document"
Cohesion: 0.29
Nodes (6): 0021. Remote content in user HTML: blocked by default, one-click allow per document, Alternatives considered, Consequences, Context, Decision, References

### Community 174 - "0022. Vega relative data files are read through the bridge, not CORS"
Cohesion: 0.29
Nodes (6): 0022. Vega relative data files are read through the bridge, not CORS, Alternatives considered, Consequences, Context, Decision, References

### Community 175 - "0023. Bridge protocol: TypeScript types are the source; C# records are generated"
Cohesion: 0.29
Nodes (6): 0023. Bridge protocol: TypeScript types are the source; C# records are generated, Alternatives considered, Consequences, Context, Decision, References

### Community 176 - "0024. Bridge messages capped at 1 MiB; larger payloads are chunked"
Cohesion: 0.29
Nodes (6): 0024. Bridge messages capped at 1 MiB; larger payloads are chunked, Alternatives considered, Consequences, Context, Decision, References

### Community 177 - "0025. Core owns keybindings; the page forwards app shortcuts"
Cohesion: 0.29
Nodes (6): 0025. Core owns keybindings; the page forwards app shortcuts, Alternatives considered, Consequences, Context, Decision, References

### Community 178 - "0026. Persistence: settings roaming, state and caches local, one override for tests"
Cohesion: 0.29
Nodes (6): 0026. Persistence: settings roaming, state and caches local, one override for tests, Alternatives considered, Consequences, Context, Decision, References

### Community 179 - "0027. Single-instance identity includes user, data dir and elevation"
Cohesion: 0.29
Nodes (6): 0027. Single-instance identity includes user, data dir and elevation, Alternatives considered, Consequences, Context, Decision, References

### Community 180 - "0028. Folio.Snap drives the app over the instance pipe behind --automation"
Cohesion: 0.29
Nodes (6): 0028. Folio.Snap drives the app over the instance pipe behind --automation, Alternatives considered, Consequences, Context, Decision, References

### Community 181 - "0029. Layering is enforced by target frameworks and a reflection test"
Cohesion: 0.29
Nodes (6): 0029. Layering is enforced by target frameworks and a reflection test, Alternatives considered, Consequences, Context, Decision, References

### Community 182 - "0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range"
Cohesion: 0.29
Nodes (6): 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range, Alternatives considered, Consequences, Context, Decision, References

### Community 183 - "0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback"
Cohesion: 0.29
Nodes (6): 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback, Alternatives considered, Consequences, Context, Decision, References

### Community 184 - "0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4"
Cohesion: 0.29
Nodes (6): 0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4, Alternatives considered, Consequences, Context, Decision, References

### Community 185 - "0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases"
Cohesion: 0.29
Nodes (6): 0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases, Alternatives considered, Consequences, Context, Decision, References

### Community 186 - "0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model"
Cohesion: 0.29
Nodes (6): 0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model, Alternatives considered, Consequences, Context, Decision, References

### Community 187 - "0040. Command-line grammar and exit codes"
Cohesion: 0.29
Nodes (6): 0040. Command-line grammar and exit codes, Alternatives considered, Consequences, Context, Decision, References

### Community 188 - "0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome"
Cohesion: 0.29
Nodes (6): 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome, Alternatives considered, Consequences, Context, Decision, References

### Community 189 - "0042. Instance identity also includes the logon session; mutex scoped by options"
Cohesion: 0.29
Nodes (6): 0042. Instance identity also includes the logon session; mutex scoped by options, Alternatives considered, Consequences, Context, Decision, References

### Community 190 - "0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery"
Cohesion: 0.29
Nodes (6): 0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery, Alternatives considered, Consequences, Context, Decision, References

### Community 191 - "0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed"
Cohesion: 0.29
Nodes (6): 0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed, Alternatives considered, Consequences, Context, Decision, References

### Community 192 - "0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree"
Cohesion: 0.29
Nodes (6): 0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree, Alternatives considered, Consequences, Context, Decision, References

### Community 193 - "0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8)"
Cohesion: 0.29
Nodes (6): 0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8), Alternatives considered, Consequences, Context, Decision, References

### Community 194 - "0049. doc.changed carries Monaco's change list: old ranges, one batch"
Cohesion: 0.29
Nodes (6): 0049. doc.changed carries Monaco's change list: old ranges, one batch, Alternatives considered, Consequences, Context, Decision, References

### Community 195 - "0050. Settings schema: sections, defaults, versioning, additive growth"
Cohesion: 0.29
Nodes (6): 0050. Settings schema: sections, defaults, versioning, additive growth, Alternatives considered, Consequences, Context, Decision, References

### Community 196 - "0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file"
Cohesion: 0.29
Nodes (6): 0051. Settings file: tolerant read, key-level atomic write, never overwrite a broken file, Alternatives considered, Consequences, Context, Decision, References

### Community 197 - "0052. Settings live reload: directory watcher, debounce, hash guard"
Cohesion: 0.29
Nodes (6): 0052. Settings live reload: directory watcher, debounce, hash guard, Alternatives considered, Consequences, Context, Decision, References

### Community 198 - "0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit"
Cohesion: 0.29
Nodes (6): 0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit, Alternatives considered, Consequences, Context, Decision, References

### Community 199 - "0059. Recent path identity: normalized, case-insensitive, no disk access"
Cohesion: 0.29
Nodes (6): 0059. Recent path identity: normalized, case-insensitive, no disk access, Alternatives considered, Consequences, Context, Decision, References

### Community 200 - "0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins"
Cohesion: 0.29
Nodes (6): 0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins, Alternatives considered, Consequences, Context, Decision, References

### Community 201 - "0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry"
Cohesion: 0.29
Nodes (6): 0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry, Alternatives considered, Consequences, Context, Decision, References

### Community 202 - "0062. View model base types: CommunityToolkit.Mvvm 8.4.2"
Cohesion: 0.29
Nodes (6): 0062. View model base types: CommunityToolkit.Mvvm 8.4.2, Alternatives considered, Consequences, Context, Decision, References

### Community 203 - "0064. Command registry and gesture strings"
Cohesion: 0.29
Nodes (6): 0064. Command registry and gesture strings, Alternatives considered, Consequences, Context, Decision, References

### Community 204 - "0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last"
Cohesion: 0.29
Nodes (6): 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last, Alternatives considered, Consequences, Context, Decision, References

### Community 205 - "0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore"
Cohesion: 0.29
Nodes (6): 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore, Alternatives considered, Consequences, Context, Decision, References

### Community 206 - "0082. Turning hot exit off keeps existing buffers until the next clean exit"
Cohesion: 0.29
Nodes (6): 0082. Turning hot exit off keeps existing buffers until the next clean exit, Alternatives considered, Consequences, Context, Decision, References

### Community 207 - "enum"
Cohesion: 0.29
Nodes (7): acceptHunk, eolChange, reload, revert, enum, type, ApplyEditsReason

### Community 208 - "AutomationHost"
Cohesion: 0.24
Nodes (10): Shell, CancellationToken, Func, ILogger, int, Task, TaskCompletionSource, TimeSpan (+2 more)

### Community 209 - "Connection"
Cohesion: 0.26
Nodes (8): ClientPid, Request, CancellationToken, Task, Connection, CancellationToken, JsonTypeInfo, Task

### Community 210 - "HotExitBufferFormat"
Cohesion: 0.16
Nodes (10): long, DocumentLoadOptions, DocumentLoadResult, DocumentLoadStatus, DiskState, int, JsonObject, ReadOnlySpan (+2 more)

### Community 211 - "AutomationCaptureTests"
Cohesion: 0.22
Nodes (7): Color, NativeRect, BitmapSource, Fact, NativeRect, AutomationCaptureTests, Sta

### Community 212 - "Utf8JsonReader"
Cohesion: 0.39
Nodes (4): EolKind, EolKindJsonConverter, EolKindWire, Utf8JsonReader

### Community 213 - "ThemeMode"
Cohesion: 0.48
Nodes (3): ThemeMode, ThemeModeJsonConverter, ThemeModeWire

### Community 214 - "ViewMode"
Cohesion: 0.48
Nodes (3): ViewMode, ViewModeJsonConverter, ViewModeWire

### Community 216 - "SnapIntegrationTests"
Cohesion: 0.18
Nodes (9): ExitCode, ImageStats, StdErr, StdOut, Fact, string, TimeSpan, ImageStats (+1 more)

### Community 217 - "BridgeError"
Cohesion: 0.33
Nodes (6): code, message, description, required, type, BridgeError

### Community 218 - "EolKind"
Cohesion: 0.33
Nodes (6): crlf, lf, EolKind, description, enum, type

### Community 219 - "enum"
Cohesion: 0.33
Nodes (6): dark, highContrast, light, ThemeMode, enum, type

### Community 220 - ".ReadAllBytes"
Cohesion: 0.33
Nodes (4): FileShare, SharedFile, Fact, SharedFileTests

### Community 221 - "IpcProtocol"
Cohesion: 0.47
Nodes (5): int, string, ErrorCodes, IpcProtocol, MessageTypes

### Community 222 - "CommandInvokePayload"
Cohesion: 0.29
Nodes (7): chord, commandId, description, required, type, CommandInvokePayload, required

### Community 223 - "bridge"
Cohesion: 0.33
Nodes (5): bridge, Modules, Source of truth and regeneration, Tests, Use

### Community 224 - "renderState.ts"
Cohesion: 0.53
Nodes (3): boot(), RenderState, setRenderState()

### Community 225 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

### Community 226 - "LogWritePayload"
Cohesion: 0.40
Nodes (5): level, LogWritePayload, description, required, type

### Community 227 - "Folio.App.Wpf.Automation"
Cohesion: 0.33
Nodes (4): Folio.App.Wpf.Automation, CancellationToken, Task, RenderWait

### Community 228 - "IClipboard"
Cohesion: 0.18
Nodes (5): Task, WpfClipboard, Task, IClipboard, FakeClipboard

### Community 229 - "Folio.UiTests"
Cohesion: 0.20
Nodes (4): Folio.UiTests, ProcessResult, TestWorkspace, LaunchSmokeTests

### Community 230 - "Chrome"
Cohesion: 0.50
Nodes (3): Chrome, ResourceDictionary, Border

### Community 231 - "IAutomationHandler"
Cohesion: 0.42
Nodes (4): CancellationToken, Task, TimeSpan, IAutomationHandler

### Community 233 - "chunkChars"
Cohesion: 0.50
Nodes (4): const, description, type, chunkChars

### Community 234 - "maxIdLength"
Cohesion: 0.50
Nodes (4): const, description, type, maxIdLength

### Community 235 - "maxMessageBytes"
Cohesion: 0.50
Nodes (4): const, description, type, maxMessageBytes

### Community 236 - "maxTransferChars"
Cohesion: 0.50
Nodes (4): const, description, type, maxTransferChars

### Community 237 - "transferIdleTimeoutMs"
Cohesion: 0.50
Nodes (4): transferIdleTimeoutMs, const, description, type

### Community 238 - "WindowCapture"
Cohesion: 0.36
Nodes (4): BitmapSource, IReadOnlyList, CaptureOverlay, WindowCapture

### Community 239 - "IpcException"
Cohesion: 0.39
Nodes (7): AutomationException, AutomationUnavailableException, InstanceUnavailableException, IpcConnectionLostException, IpcException, IpcProtocolException, IpcRemoteErrorException

### Community 240 - "IDisposable"
Cohesion: 0.13
Nodes (9): IDisposable, string, TestAppViewModel, Action, AppViewModel, Queue, FakeDispatcher, TempDir (+1 more)

### Community 241 - "Third-Party Notices"
Cohesion: 0.50
Nodes (3): Development and test only (not shipped), License rule, Third-Party Notices

### Community 253 - "AutomationProtocol"
Cohesion: 0.32
Nodes (5): int, string, TimeSpan, AutomationProtocol, MessageTypes

### Community 254 - "0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override"
Cohesion: 0.29
Nodes (6): 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override, Alternatives considered, Consequences, Context, Decision, References

### Community 255 - "0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable"
Cohesion: 0.29
Nodes (6): 0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable, Alternatives considered, Consequences, Context, Decision, References

### Community 256 - "0112. Render-complete for automation: shell idle now, IAutomationSurface for web views"
Cohesion: 0.29
Nodes (6): 0112. Render-complete for automation: shell idle now, IAutomationSurface for web views, Alternatives considered, Consequences, Context, Decision, References

### Community 257 - "0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot"
Cohesion: 0.29
Nodes (6): 0113. Folio.Snap: a console tool driven by a JSON manifest, temp copies only, light and dark per shot, Alternatives considered, Consequences, Context, Decision, References

### Community 258 - "0114. No-activate mode: automation and UI test runs never take the foreground"
Cohesion: 0.29
Nodes (6): 0114. No-activate mode: automation and UI test runs never take the foreground, Alternatives considered, Consequences, Context, Decision, References

### Community 259 - "FolioLogging"
Cohesion: 0.29
Nodes (5): ILoggerFactory, LoggerFactory, LogLevel, Task, FolioLogging

### Community 260 - "LogLevel"
Cohesion: 0.48
Nodes (3): LogLevel, LogLevelJsonConverter, LogLevelWire

### Community 261 - ".CaptureComposed"
Cohesion: 0.33
Nodes (5): Image, BitmapSource, List, MainWindow, Surface

### Community 262 - "enum"
Cohesion: 0.33
Nodes (6): raw, rendered, split, ViewMode, enum, type

### Community 263 - "message"
Cohesion: 0.33
Nodes (6): $ref, properties, description, type, level, message

### Community 264 - "Folio.Snap"
Cohesion: 0.33
Nodes (5): Folio.Snap, Manifest (version 1), Run, Safety, What "rendered" means today

### Community 266 - "JsonSerializerContext"
Cohesion: 0.40
Nodes (4): JsonSerializerContext, BridgeJsonContext, IpcJsonContext, SnapJsonContext

### Community 267 - "IpcChannel"
Cohesion: 0.50
Nodes (3): int, Stream, IpcChannel

### Community 269 - "maxConcurrentTransfers"
Cohesion: 0.50
Nodes (4): const, description, type, maxConcurrentTransfers

## Knowledge Gaps
- **997 isolated node(s):** `Shell`, `net10.0-windows`, `Microsoft.NET.Sdk`, `Window.Title`, `App.Theme` (+992 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **12 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `PendingRequest` connect `BridgeEndpoint` to `IDisposable`, `BridgeMessages`?**
  _High betweenness centrality (0.049) - this node is a cross-community bridge._
- **Why does `Folio.Core.Documents` connect `Folio.Core.Documents` to `Folio.Core.Bridge.Protocol`, `SessionStore`, `Folio.Core.Ipc`, `AppViewModel`, `SessionJson`, `HotExitBufferFormat`, `.GetFileInformationByHandle`, `TextDocument`, `AtomicWriter`, `Folio.ViewModels.Shell`, `DocumentTabViewModel`, `DocumentEncoding`?**
  _High betweenness centrality (0.037) - this node is a cross-community bridge._
- **Why does `AppViewModel` connect `AppViewModel` to `RecentStore`, `CommandTests`, `IClipboard`, `IDisposable`, `FakeDialogs`, `ThemeService`, `Folio.ViewModels.Shell`, `StoreRecorder`, `WaitTracker`, `PrimaryShell`?**
  _High betweenness centrality (0.031) - this node is a cross-community bridge._
- **What connects `Shell`, `net10.0-windows`, `Microsoft.NET.Sdk` to the rest of the system?**
  _997 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `RecentStore` be split into smaller, more focused modules?**
  _Cohesion score 0.05791505791505792 - nodes in this community are weakly interconnected._
- **Should `SchemaReader` be split into smaller, more focused modules?**
  _Cohesion score 0.0764423076923077 - nodes in this community are weakly interconnected._
- **Should `CommandTests` be split into smaller, more focused modules?**
  _Cohesion score 0.05924978687127025 - nodes in this community are weakly interconnected._
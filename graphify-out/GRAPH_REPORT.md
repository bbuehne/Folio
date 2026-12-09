# Graph Report - Folio  (2026-12-09)

## Corpus Check
- 58 files · ~25,835 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 423 nodes · 460 edges · 38 communities (29 shown, 9 thin omitted)
- Extraction: 100% EXTRACTED · 0% INFERRED · 0% AMBIGUOUS · INFERRED: 1 edges (avg confidence: 0.8)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `2edc4693`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- agent-sim.mjs
- Folio architecture
- Build Spec: Folio, a Windows document viewer/editor
- FolioApp
- compilerOptions
- Folio.Core.csproj
- ContentHashTests
- generate-large.mjs
- devDependencies
- Folio: standing rules for agents
- ReferenceRulesTests
- package.json
- Execution plan
- M0 Scaffold  (status: in progress)
- agent-sim
- Beads
- NNNN. Title in plain words
- 0001. Record decisions as ADRs in docs/decisions
- 0002. Repository: GitHub bbuehne/Folio, private, MIT license
- 0003. Bridge, WebView2 hosting and Monaco move into M1
- 0004. Pin the .NET SDK with global.json (10.0.302, latestPatch, no prerelease)
- 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)
- 0006. Keep the fixture corpus byte-exact in git and in editors
- 0007. Ignore graphify-out/ except GRAPH_REPORT.md
- renderState.ts
- markdownIsolation.test.ts
- Third-Party Notices
- AGENTS.md
- playwright.config.ts
- bridge/README.md
- markdown/README.md
- render/README.md
- views/README.md
- vitest.config.ts
- largefile/README.md

## God Nodes (most connected - your core abstractions)
1. `compilerOptions` - 18 edges
2. `Folio: standing rules for agents` - 14 edges
3. `run()` - 12 edges
4. `Build Spec: Folio, a Windows document viewer/editor` - 12 edges
5. `Folio architecture` - 12 edges
6. `5. Features (v1)` - 11 edges
7. `ContentHashTests` - 9 edges
8. `FolioApp` - 9 edges
9. `6. Bridge v1 protocol` - 9 edges
10. `ReferenceRulesTests` - 8 edges

## Surprising Connections (you probably didn't know these)
- `FolioApp` --references--> `Application`  [EXTRACTED]
  tests/Folio.UiTests/FolioApp.cs → src/Folio.App.Wpf/App.xaml
- `App` --inherits--> `Application`  [EXTRACTED]
  src/Folio.App.Wpf/App.xaml.cs → src/Folio.App.Wpf/App.xaml
- `MainWindow` --inherits--> `Window`  [EXTRACTED]
  src/Folio.App.Wpf/MainWindow.xaml.cs → src/Folio.App.Wpf/MainWindow.xaml
- `boot()` --calls--> `setRenderState()`  [EXTRACTED]
  src/Folio.Web/src/main.ts → src/Folio.Web/src/renderState.ts

## Import Cycles
- None detected.

## Communities (38 total, 9 thin omitted)

### Community 0 - "agent-sim.mjs"
Cohesion: 0.07
Nodes (38): assertOutsideFixtures(), decodeText(), detectEncoding(), dominantEol(), encodeText(), ENCODINGS, FIXTURES_DIR, HERE (+30 more)

### Community 1 - "Folio architecture"
Cohesion: 0.06
Nodes (35): 10.1 Render-complete signal, 10. Testing strategy, 11. Open decisions -> ADRs, 1.1 Folder layout, 1.2 How the reference rules are enforced, 1. Layers and project map, 2. WinUI 3 portability, 3.1 The isolated Markdown module (`Folio.Web/src/markdown/`) (+27 more)

### Community 2 - "Build Spec: Folio, a Windows document viewer/editor"
Cohesion: 0.07
Nodes (27): Folio, 10. Repository, 11. Start, 1. Product goal, 2. Stack (decided), 3. Architecture constraints (non-negotiable), 4.1 Markdown rendering must support, 4. Supported formats (+19 more)

### Community 3 - "FolioApp"
Cohesion: 0.09
Nodes (15): Folio.UiTests, Folio.App.Wpf, IDisposable, Application, App, TabHost, Window, MainWindow (+7 more)

### Community 4 - "compilerOptions"
Cohesion: 0.07
Nodes (26): *.config.ts, DOM, DOM.Iterable, ES2023, node, src, tests, compilerOptions (+18 more)

### Community 5 - "Folio.Core.csproj"
Cohesion: 0.11
Nodes (17): FlaUI.Core, FlaUI.UIA3, net10.0-windows, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+9 more)

### Community 6 - "ContentHashTests"
Cohesion: 0.16
Nodes (11): CancellationToken, Folio.Core.Tests, Folio.Core.Text, ReadOnlySpan, Task, ContentHash, Stream, Fact (+3 more)

### Community 7 - "generate-large.mjs"
Cohesion: 0.13
Nodes (18): assertOutsideFixtures(), EXT, FIXTURES_DIR, generate(), HERE, isInside(), KINDS, main() (+10 more)

### Community 8 - "devDependencies"
Cohesion: 0.10
Nodes (21): eslint, @eslint/js, globals, happy-dom, @playwright/test, devDependencies, eslint, @eslint/js (+13 more)

### Community 9 - "Folio: standing rules for agents"
Cohesion: 0.12
Nodes (16): Agent Context Profiles, Beads (bd 1.2.2), Beads Issue Tracker, Build and test, Commits, File preservation (SPEC 5.3, 9.9), Folio: standing rules for agents, Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes) (+8 more)

### Community 10 - "ReferenceRulesTests"
Cohesion: 0.21
Nodes (6): Assembly, Folio.Architecture.Tests, ArchitectureRules, Fact, string, ReferenceRulesTests

### Community 11 - "package.json"
Cohesion: 0.13
Nodes (14): engines, node, name, packageManager, private, scripts, build, ci (+6 more)

### Community 12 - "Execution plan"
Cohesion: 0.22
Nodes (8): 1. Beads layout, 2. Graphify, 3. Who does what (subagent model policy), 4. Parallelism, 5. Subagent brief template, 6. Gates, 7. Known risks to watch, Execution plan

### Community 13 - "M0 Scaffold  (status: in progress)"
Cohesion: 0.22
Nodes (8): Blockers, Built, Decisions, Deferred, In progress, Known issues / follow-ups, M0 Scaffold  (status: in progress), Progress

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

### Community 23 - "0007. Ignore graphify-out/ except GRAPH_REPORT.md"
Cohesion: 0.29
Nodes (6): 0007. Ignore graphify-out/ except GRAPH_REPORT.md, Alternatives considered, Consequences, Context, Decision, References

### Community 24 - "renderState.ts"
Cohesion: 0.53
Nodes (3): boot(), RenderState, setRenderState()

### Community 25 - "markdownIsolation.test.ts"
Cohesion: 0.33
Nodes (3): markdownDir, root, tempDirs

## Knowledge Gaps
- **230 isolated node(s):** `net10.0-windows`, `Microsoft.NET.Sdk`, `TabControl`, `net10.0`, `Microsoft.NET.Sdk` (+225 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **9 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `devDependencies` connect `devDependencies` to `package.json`?**
  _High betweenness centrality (0.005) - this node is a cross-community bridge._
- **What connects `net10.0-windows`, `Microsoft.NET.Sdk`, `TabControl` to the rest of the system?**
  _230 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `agent-sim.mjs` be split into smaller, more focused modules?**
  _Cohesion score 0.07308970099667775 - nodes in this community are weakly interconnected._
- **Should `Folio architecture` be split into smaller, more focused modules?**
  _Cohesion score 0.05555555555555555 - nodes in this community are weakly interconnected._
- **Should `Build Spec: Folio, a Windows document viewer/editor` be split into smaller, more focused modules?**
  _Cohesion score 0.06896551724137931 - nodes in this community are weakly interconnected._
- **Should `FolioApp` be split into smaller, more focused modules?**
  _Cohesion score 0.08831908831908832 - nodes in this community are weakly interconnected._
- **Should `compilerOptions` be split into smaller, more focused modules?**
  _Cohesion score 0.07407407407407407 - nodes in this community are weakly interconnected._
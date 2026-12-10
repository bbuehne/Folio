# Execution plan

How Folio gets built from `SPEC.md`. The work queue itself lives in Beads (`bd ready`, `bd show <id>`); this file explains how that queue is worked.

## 1. Beads layout

- **9 epics**, one per milestone (`M0 Scaffold` ... `M8 Hardening`), chained so each epic depends on the previous one.
- **~80 tasks** as children of their epic. Each milestone ends in a **Gate** task that depends on every other task in the milestone and carries the SPEC 8.1 checklist.
- **Labels** on every task:
  - `mN`: milestone.
  - `model:opus` or `model:sonnet`: which model the implementing subagent runs on (section 3).
  - `layer:core|viewmodels|wpf|web|tools|fixtures|ci|docs|uitests|installer|shellext`: where the change lands. Used to decide what can run in parallel.
- Work loop per task: `bd update <id> --claim` → implement + tests → `bd close <id>` with a one-line result. New work found along the way: `bd create ... --deps discovered-from:<id>`.
- `.beads/issues.jsonl` is auto-exported and committed, so the queue survives a context reset (SPEC 9.2).

## 2. Graphify

- First build at task "Graphify setup" (M0), once the solution and web scaffold exist. Before that there is no code to graph.
- After every merged task: `graphify update .` (fast, AST only, no API cost).
- Subagent briefs tell the agent to use `graphify query` / `graphify affected` / `graphify path` for structure questions before grepping, and to check that `GRAPH_REPORT.md` matches `git rev-parse HEAD`.
- The orchestrator runs `graphify affected "<symbol>"` before dispatching any task that changes a shared contract (bridge schema, document model, settings schema) to list the tasks and files that must be re-tested.
- Layering: `graphify path` was tried in M0 and is not a reliable layering gate: in M0 the graph has no `System.Windows` node and `Folio.Core` matches ambiguously, so "no path" proves nothing. The architecture test is the authoritative check; the graphify path query is only a manual aid.

## 3. Who does what (subagent model policy)

The main session is the **orchestrator** (Opus 5.5): picks ready tasks, writes briefs, dispatches subagents, reviews diffs, merges, runs gates, looks at screenshots, writes ADRs for judgment calls.

| Model | Used for | Examples |
|---|---|---|
| **Opus 5.5** | Correctness-critical, security-sensitive, concurrency, cross-layer contracts, design | Exact-preservation I/O, change monitor + state machine (M3), named-pipe IPC, hot exit/session, tab tear-off, bridge v1, WebView2 hosting, Markdown pipeline core, sanitization, scroll sync, isolated HTML WebView2, LaTeX compile service (post-1.0, ADR 0200), Find in Files, self-contained HTML export, Velopack, preview handler, crash handler, every Gate |
| **Sonnet 5.5** | Well-specified feature work on top of an existing contract | Fixtures, CI, settings/recent stores, WPF shell chrome, Monaco wiring, KaTeX/Mermaid/Vega/Shiki/Leaflet plugins, themes, helpers, status bar, CSV view, banners, diff view, tree, outline, quick open, PDF export, FlaUI/Playwright tests, docs |

Rule of thumb: if a bug in the task can lose a user's data, leak the host bridge, or deadlock, it is Opus.

## 4. Parallelism

- Tasks run in parallel only when they are both ready in Beads **and** touch different `layer:` labels. Parallel writers each get `isolation: "worktree"`; the orchestrator merges one at a time, rebuilds, reruns tests, then `graphify update .`.
- Typical lanes: **Core** (.NET library + tests), **Web** (TS bundle + Vitest/Playwright), **Shell** (WPF + FlaUI), **Assets** (fixtures, tools, docs). Example M0 wave after "Repo hygiene": solution, web scaffold, ARCHITECTURE.md, fixtures in parallel (4 agents).
- Shared contracts (bridge schema, document model, settings schema) are changed by one agent at a time, never in parallel with their consumers.
- Keep waves at 2–4 agents; more creates merge churn without speeding up the gate.

## 5. Subagent brief template

Every brief contains: the Beads id and its full description, the SPEC sections it implements, files/projects it may touch, the "check library docs via Context7 before using an API, pin versions" rule, the license rule, the Graphify query-first instruction, the definition of done (tests written and passing, `dotnet build` zero warnings, `bd close` note), and what **not** to do (no stubs presented as done, never weaken tests, never modify `fixtures/` originals).

The orchestrator does not trust the agent's report: it reads the diff and reruns build and tests before closing the task.

## 6. Gates

Gate tasks run on the orchestrator: full build with warnings as errors, all four test suites, Folio.Snap light/dark screenshots inspected by eye and saved to `docs/screenshots/mN/`, PROGRESS.md updated, `graphify update .`, commit, tag `mN`, push. A gate failure reopens or creates tasks; the milestone does not close.

## 7. Known risks to watch

- **FlaUI on GitHub Actions**: hosted runners may not give an interactive desktop. If not, FlaUI runs locally at gates and CI documents the gap (ADR), rather than skipping tests silently.
- **Tectonic first-run downloads** need network; offline CI needs a cached bundle. (Post-1.0: LaTeX is out of the initial release, ADR 0200.)
- **Tab tear-off in WPF** is the shell feature most likely to need several approaches.
- **Preview handler** (COM, out-of-process) is last in M7 on purpose; it may ship deferred with a written reason.
- **Owner's machine**: file associations, PATH and context-menu registration are tested only against isolated HKCU test keys; installing for real is the owner's action (SPEC 9.4).

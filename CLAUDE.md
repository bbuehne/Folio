# Folio: standing rules for agents

Folio is a Windows-native viewer/editor for Markdown, HTML and LaTeX (.NET 10 WPF shell + WebView2 + Monaco + a TypeScript/Vite web layer). Its top job is being a live, safe window onto files that AI agents are rewriting. You must be able to resume from this repo alone (SPEC 9.2).

Read in this order: `SPEC.md` (product + operating rules; wins over everything), `docs/ARCHITECTURE.md` (how it is built), `docs/EXECUTION_PLAN.md` (how the queue is worked), `docs/decisions/` (ADRs), `docs/PROGRESS.md` (state per milestone), then `bd ready`.

## Layers (SPEC 3, non-negotiable)
- `Folio.Core` (net10.0, no WPF/WebView2): all business logic, I/O, watching, settings, session, IPC, bridge codec. Unit tested.
- `Folio.ViewModels` (net10.0, references Core only): VMs, `BridgeSession`, shell seam interfaces.
- `Folio.App.Wpf` (net10.0-windows): thin shell, WebView2 hosting, dialogs. Everything a WinUI 3 port would rewrite stays here.
- `Folio.Web` (TS/Vite/pnpm): Monaco, renderers, preview, diff, outline. Talks to the host only through the versioned bridge. The Markdown module (`src/markdown/`) stays isolated (no Monaco/bridge/DOM imports) for the future WYSIWYG editor.
- Bridge is exposed only to app pages (origin check). User HTML never gets it.
- Enforced by: `net10.0` targets, `tests/Folio.Architecture.Tests` (reference rules), ESLint `no-restricted-imports` on the markdown module (ARCHITECTURE 1.2). A `graphify path` query is not a reliable layering gate: in M0 the graph has no `System.Windows` node and `Folio.Core` matches ambiguously, so "no path" proves nothing. The architecture test is the authoritative check; the graphify path query is only a manual aid.
- Ports (ADR 0842): macOS desktop and an iOS companion are planned, Linux later. Every ADR about a feature, protocol, stored data or platform service fills the template's **Platforms** section (`docs/decisions/0000-adr-template.md`, checklist in `docs/design/platform-ports.md` section 6). Keep platform services behind interfaces and stored data OS-neutral.
- Layout: `src/` projects, `tests/`, `tools/` (Folio.Snap, Folio.BridgeGen, agent simulator), `fixtures/`, `docs/` (ADRs in `docs/decisions/NNNN-title.md`, screenshots in `docs/screenshots/mN/`). Generated `Bridge/Generated/*.g.cs` is committed and never hand-edited.

## File preservation (SPEC 5.3, 9.9)
- The app and your tooling never alter a user file except on explicit save. Preserve encoding, BOM, per-line EOLs and trailing-newline state exactly.
- Never modify originals under `fixtures/`. Tests copy fixtures to a temp dir first. Tests and automation run with `--data-dir <temp>` / `FOLIO_DATA_DIR`, never the real app data.

## Libraries
- Before using any library API, check current docs (Context7, else official docs). No coding from memory. Pin exact versions.
- License allowlist: MIT, Apache-2.0, BSD, ISC, MPL-2.0 or similarly permissive. No GPL/AGPL in anything shipped. A disallowed license on the only workable option is a stop condition.
- Every added dependency updates `THIRD_PARTY_NOTICES.md` in the same commit.

## Gates (SPEC 8.1; the orchestrator runs these, all must pass before a milestone closes)
- [ ] `dotnet build` warnings-as-errors, zero warnings
- [ ] All xUnit, Vitest, Playwright and FlaUI tests pass
- [ ] Every feature has tests (Core unit; rendering snapshots against fixtures; at least one FlaUI smoke test per user-facing shell feature)
- [ ] `tools/Folio.Snap` light and dark screenshots taken, looked at by eye, fixed, saved to `docs/screenshots/mN/`
- [ ] `docs/PROGRESS.md` updated (built / deferred with reason / known issues / decisions)
- [ ] `graphify update .` and the layering path checks pass
- [ ] Commit, tag `mN`, push (never force)

Use Folio.Snap often, not just at gates. It waits on the render-complete signal (`data-folio-render-state="complete"`), never fixed sleeps (ARCHITECTURE 10.1).

## Machine load (owner rule, 2026-12-18)
The owner works on this PC while agents run; on 2026-12-18 five parallel agents with builds, repeated suite runs, Playwright and window tests made it nearly unresponsive. So:
- At most **2 agents at a time**, and only **one** of them doing heavy work (full builds, test suites, Playwright, window tests) at any moment.
- **No repeat-until-fail loops locally.** At most 3 consecutive runs of a suite to chase a flake; more repetition goes to CI (dispatch the workflow), not this machine.
- Playwright locally with `--workers=2`. `dotnet build`/`test` with `-m:2 -nodeReuse:false`, and `dotnet build-server shutdown` when done, so no MSBuild workers linger.
- Before heavy work, check CPU (`\Processor(_Total)\% Processor Time`); above ~60% wait or ask.
- Prefer CI for verification that is heavy but not urgent.

## Operating rules when unattended (SPEC 9)
- Do not stop to ask. On ambiguity pick the option most consistent with SPEC, write an ADR in `docs/decisions/` with status **"Accepted (revisit)"**, continue.
- Stop and wait for the owner ONLY when: a credential, payment or account is required; an action affects anything outside this repo folder and app data (system-wide installs, registry beyond per-user HKCU test keys, other repos); the only workable dependency has a disallowed license; or the same blocker has defeated three genuinely different approaches. When stopping: write it in `docs/PROGRESS.md` and a Beads issue, then do any other unblocked work before idling.
- Never cut scope silently. If something is much harder, try another approach. If truly impossible, finish the rest of the milestone and mark the item Deferred with a written reason in PROGRESS.md. No stubs presented as done.
- Never weaken, skip or delete a test to pass a gate. If a test is wrong, fix it and say why in the commit message.
- Release versions follow from the changelog's headings (`docs/RELEASING.md` section 3): ask `node tools/release/next-version.mjs --previous <latest release>`, never pick a number. New things a person can see or use go under **Added**.
- Small commits after each completed task. Never force-push, never rewrite published history. Keep `main` green; never end a session with a failing build.
- Owner's standing rule: a "temporary" remove/replace/change is allowed only with a documented plan for the real fix: a Beads issue (`bd create ... --deps discovered-from:<id>`) plus a note in `docs/PROGRESS.md`. Do not mask problems.
- Honesty: do not claim "done/works" without running the tests; state what is unverified, mocked or assumed.
- Owner decisions so far: repo `bbuehne/Folio` MIT (q1), public since the 0.9.0 beta (q24-q27): anything committed, including `.beads/`, is public, so keep unfixed security details out of it; bridge, WebView2 hosting and Monaco moved from M2 into M1 (q2).

## Beads (bd 1.2.2)
```bash
bd ready                                   # unblocked work; add --label m1 / --label layer:core
bd show <id>                               # full description + deps
bd update <id> --claim                     # atomically claim (assignee + in_progress)
bd note <id> "what I found / decided"      # append to notes as you go
bd create "title" -t task -l m1,model:sonnet,layer:core --parent <epic> --deps discovered-from:<id> -d "..."
bd close <id> -r "one-line result" --suggest-next
bd label add <id> <label>                  # labels: mN, model:opus|sonnet, layer:core|viewmodels|wpf|web|tools|fixtures|ci|docs|uitests|installer|shellext
```
- Every milestone has a Gate task depending on all others in it; a gate failure reopens or creates tasks, the milestone does not close.
- `.beads/issues.jsonl` is auto-exported and is committed with your work (do not hand-edit it). Use `bd` for all tracking: no markdown TODO lists.
- Close only after build and tests pass and (orchestrator) you read the diff.

## Graphify (query first, grep second)
Bare `graphify` is the **global knowledge-graph CLI**. Never run it via `uv run` (some repos have an unrelated in-repo tool with that name).
- Structure questions: `graphify query "<question>"`, `graphify path "A" "B"`, `graphify explain "X"`, `graphify affected "X"` (what is impacted if X changes). Grep is fine for string literals and prose.
- Freshness: `graphify-out/GRAPH_REPORT.md` records the commit it was built from; if it differs from `git rev-parse HEAD`, run `graphify update .` (AST only, no API cost). Run it after every merged change. No `graph.json` yet: `graphify update .`, or `/graphify .` for the first named build.
- Before changing a shared contract (bridge schema, document model, settings schema) run `graphify affected "<symbol>"` and list what must be re-tested.
- At each gate: run `graphify update .` and commit the refreshed `graphify-out/GRAPH_REPORT.md`. Layering is enforced by `tests/Folio.Architecture.Tests`, not by graphify.
- Scope is set by `.graphifyignore` (excludes fixtures/, build output, node_modules, .beads/).

## Orchestration and model policy (EXECUTION_PLAN 3-5)
- The main session is the orchestrator (Opus 5.5): picks ready tasks, writes briefs, dispatches, reviews, merges, runs gates, inspects screenshots, writes ADRs.
- **Opus** for anything where a bug can lose user data, leak the bridge, or deadlock: exact-preservation I/O, change monitor/state machine, named-pipe IPC, hot exit/session, tab tear-off, bridge v1, WebView2 hosting, Markdown core, sanitization, scroll sync, isolated HTML WebView2, LaTeX service, Find in Files, HTML export, Velopack, preview handler, crash handler, every Gate.
- **Sonnet** for well-specified work on an existing contract: fixtures, CI, settings/recent stores, WPF chrome, Monaco wiring, KaTeX/Mermaid/Vega/Shiki/Leaflet plugins, themes, status bar, CSV view, banners, diff view, tree, outline, quick open, PDF export, FlaUI/Playwright tests, docs.
- Parallel only when tasks are both ready and touch different `layer:` labels; 2-4 agents per wave; parallel writers get worktree isolation, merged one at a time with rebuild, retest, `graphify update .`. Shared contracts are changed by one agent at a time.
- A brief contains: Beads id and description, SPEC sections, files it may touch, the Context7 + pinned-versions rule, the license rule, graphify query-first, definition of done (tests written and passing, zero-warning build, `bd close` note), and the don'ts (no stubs as done, never weaken tests, never touch `fixtures/` originals).
- The orchestrator does not trust agent reports: it reads the diff and reruns build and tests itself before `bd close`.

## Commits
Format: `<Mn>: <summary> (<beads-id>)`, e.g. `M0: repo hygiene, build props, MIT license (folio-53h.1)`. End the message with the trailer:
`Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`
The Beads block below defaults to "do not commit unless authorized". In this repo the orchestrator's instructions and SPEC 9.6 authorize small task commits; a current "do not commit" from the orchestrator or owner still wins, so subagents commit only when their brief says so.

## Build and test
Verified in M0:
```bash
dotnet build Folio.slnx -c Debug                      # TreatWarningsAsErrors is on in Directory.Build.props
dotnet test --solution Folio.slnx -c Debug --no-build # xUnit v3 on Microsoft.Testing.Platform (global.json test.runner); UI tests need a desktop session
pnpm --dir src/Folio.Web install --frozen-lockfile
pnpm --dir src/Folio.Web run ci          # typecheck + lint + Vitest + build
pnpm --dir src/Folio.Web run test:e2e    # Playwright (msedge channel) against dist/; run after build
FOLIO_E2E_PORT=$(qm ports claim e2e) pnpm --dir src/Folio.Web run test:e2e   # the same on the owner's PC (Bash): each checkout has its own port
node --test "tools/**/*.test.mjs" "connectors/**/*.test.mjs"  # tools, release version, folio-link
```
MTP fails a test run that discovers zero tests (exit 8): never add an empty test project, and never mask it with `--ignore-exit-code`.
Use `uv` for any Python (never pip/venv directly).

<!-- BEGIN BEADS INTEGRATION v:1 profile:minimal hash:6cd5cc61 -->
## Beads Issue Tracker

This project uses **bd (beads)** for issue tracking. Run `bd prime` to see full workflow context and commands.

### Quick Reference

```bash
bd ready              # Find available work
bd show <id>          # View issue details
bd update <id> --claim  # Claim work
bd close <id>         # Complete work
```

### Rules

- Use `bd` for ALL task tracking — do NOT use TodoWrite, TaskCreate, or markdown TODO lists
- Run `bd prime` for detailed command reference and session close protocol
- Use `bd remember` for persistent knowledge — do NOT use MEMORY.md files

**Architecture in one line:** issues live in a local Dolt DB; sync uses `refs/dolt/data` on your git remote; `.beads/issues.jsonl` is a passive export. See https://github.com/gastownhall/beads/blob/main/docs/SYNC_CONCEPTS.md for details and anti-patterns.

## Agent Context Profiles

The managed Beads block is task-tracking guidance, not permission to override repository, user, or orchestrator instructions.

- **Conservative (default)**: Use `bd` for task tracking. Do not run git commits, git pushes, or Dolt remote sync unless explicitly asked. At handoff, report changed files, validation, and suggested next commands.
- **Minimal**: Keep tool instruction files as pointers to `bd prime`; use the same conservative git policy unless active instructions say otherwise.
- **Team-maintainer**: Only when the repository explicitly opts in, agents may close beads, run quality gates, commit, and push as part of session close. A current "do not commit" or "do not push" instruction still wins.

## Session Completion

This protocol applies when ending a Beads implementation workflow. It is subordinate to explicit user, repository, and orchestrator instructions.

1. **File issues for remaining work** - Create beads for anything that needs follow-up
2. **Run quality gates** (if code changed) - Tests, linters, builds
3. **Update issue status** - Close finished work, update in-progress items
4. **Handle git/sync by active profile**:
   ```bash
   # Conservative/minimal/default: report status and proposed commands; wait for approval.
   git status

   # Team-maintainer opt-in only, unless current instructions forbid it:
   git pull --rebase
   git push
   git status
   ```
5. **Hand off** - Summarize changes, validation, issue status, and any blocked sync/commit/push step

**Critical rules:**
- Explicit user or orchestrator instructions override this Beads block.
- Do not commit or push without clear authority from the active profile or the current user request.
- If a required sync or push is blocked, stop and report the exact command and error.
<!-- END BEADS INTEGRATION -->

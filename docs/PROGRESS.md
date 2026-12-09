# Progress

Updated at every gate (SPEC 8.1) and whenever a blocker, deferral or temporary change is made. Beads (`bd ready`) is the work queue; this file is the narrative state. ADRs live in `docs/decisions/`.

Per-milestone template (copy for M1..M8):

```
## Mn <name>  (status: not started | in progress | gate passed, tag mN)
### Built
### Deferred (each item: what, why, Beads id)
### Known issues
### Decisions (ADR links, owner decisions)
```

Temporary changes: any "temporary" removal/replacement/workaround must be listed under Known issues with its Beads issue and the plan for the real fix.

Blockers needing the owner (SPEC 9.4) go in the "Blockers" section below and in a Beads issue.

## Blockers
None.

---

## M0 Scaffold  (status: gate passed, tag m0, 2026-12-09)

### Built
- Repo hygiene: global.json (SDK 10.0.302), build props with warnings as errors, central package pins, .gitattributes keeping `fixtures/**` byte-exact, MIT license (folio-53h.1).
- `docs/ARCHITECTURE.md` with bridge v1 design (folio-53h.4); 32 ADRs in `docs/decisions/` (folio-53h.5).
- `CLAUDE.md`, `AGENTS.md`, this file (folio-53h.6). `docs/EXECUTION_PLAN.md`. Beads graph for M0-M8 (92 issues).
- Fixture corpus, 68 files incl. 13 byte-exact encoding variants with SHA-256 manifest (folio-53h.7).
- Agent simulator (11 save patterns) and large-file generator, 42 tests (folio-53h.8).
- `Folio.slnx`: Folio.Core (ContentHash), Folio.ViewModels (empty), Folio.App.Wpf (launchable window), tests: Core 7, Architecture 4, FlaUI UI 2 (folio-53h.2). xUnit v3 on Microsoft.Testing.Platform v2.
- Folio.Web: Vite 8 / TS 6 / pnpm, ESLint markdown isolation rule, Vitest 8 tests, Playwright e2e asserting no non-local requests (folio-53h.3).
- Web bundle built into the app output as `web/` by MSBuild, incremental (folio-53h.13).
- Graphify graph and `.graphifyignore` (folio-53h.10).
- GitHub Actions CI on windows-latest + Dependabot (folio-53h.9); repo bbuehne/Folio (folio-53h.11). First CI run green, including FlaUI on the hosted runner.

### Gate M0 results (2026-12-09)
- `dotnet build Folio.slnx`: 0 warnings, 0 errors.
- .NET tests 13/13 (Core 7, Architecture 4, UI 2); Vitest 8/8; Playwright 1/1; tools 42/42. CI run 48414371026 green.
- Screenshots: not applicable in M0 (Folio.Snap is an M1 task, folio-72m.12).

### Deferred
None.

### Known issues / follow-ups
- `Folio.ViewModels.Tests` removed until ViewModels has code: MTP fails zero-test runs (exit 8). Recreated in folio-72m.7.
- `graphify path` cannot prove absence of WPF references; layering is enforced by the architecture test only (ADR 0029).
- Remark plugins must accept the syntax in `fixtures/markdown/emoji-deflist-subsup-mark-abbr.md` (folio-7aq.4).
- `error.tex` line 10 unverified against real Tectonic output (folio-7kw.3).
- Windows: readers without FileShare.Delete break agents' atomic saves; Folio must open files with ReadWrite|Delete sharing (notes on folio-72m.1, folio-e33.1).
- Commits use the GitHub noreply author email (repo-local git config), because the owner's account blocks pushes exposing the private email.

### Decisions
- Owner q1: repository bbuehne/Folio, private, MIT (ADR 0002).
- Owner q2: bridge, WebView2 hosting and Monaco moved into M1 (ADR 0003; SPEC 7 updated).
- Owner q3: make bbuehne/Folio public before M7; Velopack feed = its GitHub Releases (ADR 0033).
- ADR index: `docs/decisions/README.md`.

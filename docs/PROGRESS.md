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

## M0 Scaffold  (status: in progress)

### Built
- folio-53h.1 repo hygiene, build props, MIT license (commit 2d2c57b)
- folio-53h.7 fixture corpus (commit 0ac2376)
- folio-53h.4 `docs/ARCHITECTURE.md` with bridge v1 design (commit d3df14b)
- folio-53h.6 `CLAUDE.md`, `AGENTS.md` and this file (uncommitted at time of writing)

### In progress
- .NET solution and projects
- Web scaffold (`Folio.Web`)
- ADRs from ARCHITECTURE section 11 (folio-53h.5)
- Agent simulator
- Remaining M0 tasks (CI, Graphify setup, gate folio-53h.12): see `bd ready --label m0`

### Deferred
None.

### Known issues / follow-ups
- Remark plugin syntax needs to be checked against `fixtures/markdown/emoji-deflist-subsup-mark-abbr.md` (folio-7aq.4).
- `error.tex` line 10 (deliberate LaTeX error) is unverified against real Tectonic output (folio-7kw.3).
- Web build output wiring into the app output as `web/` is not done yet (folio-53h.13).
- Build/test commands in `CLAUDE.md` follow ARCHITECTURE and must be confirmed once the scaffold lands.

### Decisions
- Owner q1 (2026-12-09): repository is `bbuehne/Folio`, private, MIT license.
- Owner q2 (2026-12-09): message bridge, WebView2 hosting and Monaco moved from M2 into M1 (ARCHITECTURE header, item 21; recorded as an ADR in folio-53h.5).
- ADR index: `docs/decisions/` (to be created by folio-53h.5).

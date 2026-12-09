# 0007. Ignore graphify-out/ except GRAPH_REPORT.md

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Agents use the graphify knowledge graph for structure questions
(EXECUTION_PLAN 2). `graphify update .` writes `graphify-out/` (the graph JSON,
an HTML visualization and `GRAPH_REPORT.md`). The graph files are large,
regenerated after every merged task, and would create noisy diffs and merge
conflicts between parallel worktrees. `GRAPH_REPORT.md` records the commit the
graph was built from, which agents compare against `git rev-parse HEAD` to know
whether the graph is stale.

## Decision

`.gitignore`:

```
graphify-out/*
!graphify-out/GRAPH_REPORT.md
```

The directory contents are ignored; only the report is tracked. (The pattern
uses `graphify-out/*`, not `graphify-out/`, because git cannot re-include a
file inside an ignored directory.)

## Consequences

- A fresh clone or worktree has no graph: run `graphify update .` (fast,
  AST-only) before using `graphify query/path/affected`.
- The tracked report shows the graph's build commit in history, so a stale
  graph is easy to spot.
- If committing the report itself causes merge conflicts between parallel
  worktrees, stop tracking it too (revisit point).

## Alternatives considered

- **Commit the whole graph:** large churn on every task, conflicts in parallel work.
- **Ignore everything including the report:** loses the cheap freshness check
  across sessions.

## References

- EXECUTION_PLAN 2, 4
- Beads: folio-53h.1; graphify setup task in M0
- gitignore negation rules ("It is not possible to re-include a file if a parent
  directory of that file is excluded"): https://git-scm.com/docs/gitignore

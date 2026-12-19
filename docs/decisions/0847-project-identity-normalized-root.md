# 0847. Project identity: one normalized root path, shared with CC-Docket, the docket server and Minuit

- **Status:** Accepted (owner decision q57, 2026-12-18)
- **Date:** 2026-12-18
- **Related:** [docs/design/minuit-integration.md](../design/minuit-integration.md) (idea 3),
  [claude-session-bridge.md](../design/claude-session-bridge.md) section 10, [cc-docket-needs.md](../design/cc-docket-needs.md) P1,
  [ADR 0842](0842-platform-targets.md)

## Context

Docket items (CC-Docket), project cards (Minuit), the docket server's sessions and Folio's documents can only be matched to "the same
project" with a shared key. Minuit proposed a normalized root path; Folio and CC-Docket (`repoRoot`) leaned the same way. Agent sessions
often work in git worktrees inside the repository (`.claude/worktrees/<name>`), which must count as the same project.

## Decision

A project is identified by its **project root**, computed from any starting path (a file, a folder, a session's working folder):

1. **Git:** if the path is inside a git working tree, the root is the **main working tree's top-level folder**: take
   `git rev-parse --path-format=absolute --git-common-dir` (for a linked worktree this is the main repository's `.git`) and use its parent
   folder. A linked worktree therefore maps to the repository it belongs to. (Bare repositories: no root from git; fall through.)
2. **Beads:** otherwise, the nearest ancestor folder that contains a `.beads` folder.
3. **None:** otherwise the path has no project.

**Normalization** of the root (what is stored and sent):

- Full absolute path, `.` and `..` resolved, **no trailing separator** (except a drive root such as `C:\`).
- Windows: **drive letter upper-case**, **backslashes**; UNC paths kept as UNC (`\\server\share\...`), never mapped to a drive letter.
- Symbolic links and junctions are **not** resolved (the path as the folder was reached).
- The folder name's letters are kept as stored on disk where the platform can report them.

**Comparison:** by the platform's rule. Case-insensitive on Windows and on macOS's default file system, case-sensitive on Linux (ADR 0842;
Folio's single path-identity helper, folio-ltg.4).

## Consequences

- Folio computes the root for documents, workspaces and sessions with one helper; the session bridge's `hello` and docket items can carry it,
  and the Activity, Inbox and a future Minuit connector group by it.
- The same rule is proposed to CC-Docket (`repoRoot`), the docket server and Minuit, each owned by its project; the owner coordinates.
- Git is required to compute rule 1 exactly; Folio may read `.git` files directly (a worktree's `.git` file names `gitdir:`, whose
  `commondir` leads to the main repository) instead of starting `git`, as long as the result matches.

## Platforms

- **Logic:** Core (one helper), tested on Windows paths; ViewModels group by it.
- **Platform services:** file system only (and `.git` metadata); no process needed if `.git` is read directly.
- **macOS:** same rule, `/` separators, case-insensitive comparison on APFS default, case-sensitive volumes respected.
- **iOS companion:** receives roots from the hub or server and compares them as strings with the sending platform's rule; never computes them.
- **Data and protocol:** OS-neutral string as above; the comparison rule travels with the platform (a field may name it if needed).
- **Linux (later):** case-sensitive comparison.

## Alternatives considered

- **Beads `project_id` as the key:** not every project has beads, and a session's working folder must map without reading the tracker.
- **Each worktree its own project:** agents' worktrees would show as separate projects in Minuit and Folio (owner chose against).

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

## As built (folio-ltg.15, 2026-12-19)

Code: `Folio.Core.Paths.ProjectIdentity` (`TryCompute`, `Find`, `Normalize`, `TryNormalize`, `Equals`) and `Folio.Core.Paths.PathIdentity`
(the comparison rule). The class is not called `ProjectRoot` because `Folio.Core.TabColors.ProjectRoot` already exists (ADR 0823: the
tab-color rule, where a linked worktree is its own root; it is not changed here).

1. **Git read directly, never started.** Walking up from the path (the path itself first, at most 256 folders, stopping at the drive
   or share root): a `.git` folder that is a git dir (`HEAD`, and `objects` and `refs` in its common dir) makes the folder a working
   tree; a `.git` folder that is not one is skipped (as git does). A `.git` file `gitdir: <path>` (relative to the file's folder unless
   absolute) leads to the git dir; its `commondir` file (relative to the git dir unless absolute; trailing line ends trimmed, as git
   does) names the common dir. A `.git` file that does not lead to a git dir ends the search with no git root (git stops there too,
   "not a git repository"). The root is the parent of the common dir **when the common dir is a folder named `.git`**.
2. **Submodules: their own project** (Accepted (revisit)). A submodule's common dir is `<super>/.git/modules/<name>`, so "the parent of
   the common dir" would be a folder inside the superproject's `.git`, not a working tree. The root is the submodule's own working
   tree (where its `.git` file is), which is what `git rev-parse --show-toplevel` says there: a submodule has its own history, remote
   and sessions, and grouping it under the superproject would mix two repositories. The same applies to a repository whose git dir was
   moved out (`--separate-git-dir`). Known limit: a linked worktree **of** a submodule (or of a separate-git-dir repository) maps to
   itself, not to the submodule's main working tree (that needs `core.worktree` from the git config, which is not read).
3. **Bare repositories:** a folder that is itself a git dir and not named `.git` ends the git search with no root (rule 1 gives
   nothing), then rule 2 applies from the original path. A path inside a `.git` folder maps to its repository.
4. **Beads needs a project in `.beads`** (Accepted (revisit)): the `.beads` folder must hold `metadata.json`, `config.yaml`,
   `issues.jsonl` or `beads.db`. Reason: the Beads tool keeps a per-user `~/.beads` (only `eventsData/` on the owner's machine), which
   would otherwise make the whole home folder one "project".
5. **Normalization** (`Normalize`, string only, no disk): requires a fully qualified path; `\\?\` and `\\?\UNC\` prefixes of drive
   and UNC paths dropped; `GetFullPath` resolves `.`/`..` and separators; trailing separators dropped except on a root (`C:\`, `/`;
   `\\server\share\` becomes `\\server\share`); drive letter upper-case. **On-disk letter case** is applied by `Find`/`TryCompute`
   only (they already read the disk): on Windows and macOS each folder name below the drive or share is replaced by the name a
   filtered listing of its parent returns (one listing per folder; links listed under their own name, never followed; a name not
   listed, such as an 8.3 short name, or an unreadable folder, is kept as given). Server and share names keep their given case.
   A root received from elsewhere (`hello.root`) is normalized as text only.
6. **Reads** share every file (`FileShare.ReadWrite | Delete`), read at most 32 KiB of `.git`/`commondir`, and never write. A relative
   input to `Find`/`TryCompute` is taken from the process's current folder.
7. **Comparison:** `PathIdentity.PlatformCase` (insensitive on Windows, macOS, iOS; sensitive elsewhere), `PathIdentity.Equals`,
   `Comparer`, and `ComparerFor(PathCase)` for another platform's roots; ordinal ignore-case, on macOS and iOS also in either Unicode
   form (ADR 0842, amendment 2026-12-23). `ProjectIdentity.Equals` normalizes both sides and compares by that rule. Case-sensitive macOS volumes are not told
   apart yet (folio-ltg.4). `Folio.Core.Recent.RecentPath.Normalize` (ADR 0059) is nearly the same text normalization (no drive
   upper-casing, Windows only): folding it in is part of folio-ltg.4.
8. **Session bridge:** `hello.root` in protocol 3 (ADR 0840 amendment folio-ltg.15); the Inbox model exposes
   `InboxSessionViewModel.ProjectRoot` (display only). Documents, workspaces, Activity grouping and the tab-color rule do not use the
   helper yet (later tasks).
9. **Checked against git:** a test creates a temp repository with real `git` (when installed), adds a linked worktree, and compares
   `git rev-parse --path-format=absolute --git-common-dir`'s parent with `TryCompute` from the repository, a nested folder and the
   worktree (equal, git 2.45.1 on Windows). Every other test writes the git metadata by hand.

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

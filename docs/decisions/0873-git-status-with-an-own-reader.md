# 0873. Git status and changes since the last commit, read by Folio itself

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-d64.7. Builds on ADR 0868 (Show What Changed), 0833 (reading older versions), 0523 (folder watching), 0500 (ignore files),
  0375 (never in the way of other programs), 0823 (repository of a file).

## Context

A person watching agents rewrite files wants to see how a file stands against Git, in the status bar and in the tree, and what changed since the
last commit. Folio opens folders from anywhere, so looking at one must never run a program, write, or use the network because of something in it.

1. **git.exe** runs what a repository's configuration and attributes name: `core.fsmonitor`, clean filters (for `git status` too, when a file must
   be compared by content), external diff and text conversion programs. Each known one can be switched off by an option, filters only by
   listing their names first. The list differs by version, a new one would be missed, and the configuration can change between the two calls. Paths in
   it can lead to a server. Git may also not be installed.
2. **LibGit2Sharp** ships libgit2 (GPLv2 with a linking exception), which the licence list does not allow.
   **kekyo/GitReader** (Apache-2.0, maintained, reads reftables) is allowed. Its source of 2026-12-22 does not fit what is needed here: it follows a `.git` file to
   any place, keeps pack files open for up to 10 seconds, reads and hashes every untracked file for a status, does not know SHA-256 repositories, and no handling of
   `core.autocrlf`, `assume-unchanged` or `skip-worktree` was found. Other libraries were not surveyed.
3. The formats needed for reading are documented and stable: index, objects and packs, refs, reftable.

## Decision

**Folio reads the repository's files itself** (`src/Folio.Core/Git/`, no process, no dependency).

- **Nothing can be run,** because no process is started and nothing a repository names is evaluated. A test uses a repository whose configuration, hooks and
  attributes all name a program, checks that git itself runs it, and that Folio does not.
- **Nothing is written and no lock taken.** Files are opened for one read, shared for writing and deleting, and closed. `.git` is byte-identical afterwards.
- **Nothing is fetched, and no other computer is asked.** A `.git` file, a common folder, shared objects and the user's ignore file are followed only
  to a full path on a local drive, and a link inside a Git folder is refused. An object that a partial clone lacks is reported as not on this computer.
- **Git's ownership check** (`safe.directory`) protects against running what another user's repository names. Folio runs nothing, so it has nothing to
  protect here and does not repeat the check.
- **Every size is limited** (index 128 MB and 500,000 entries, a scan 200,000 files and 10 seconds, content compared 64 MB per file and 256 MB per
  scan). Damaged data or a limit gives no answer, never a wrong one.

**What is read:** loose and packed objects with deltas, shared object folders, SHA-1 and SHA-256, index versions 2 to 4, branches in files and in
reftables, linked worktrees, submodules (each answers for its own files). **Shows nothing:** no repository, a bare one, an unknown repository
extension, a split or sparse index, a repository or data on a network drive.

**Status of a file**

- Staged is the index against the last commit; modified is the file against the index, by size and time as Git does, and by content when these do not prove it.
- **Line endings alone are not a change.** If the content differs only by CRLF for LF the file counts as unchanged and the tooltip says so. Whether Git
  counts it depends on `core.autocrlf`, usually set in the system-wide configuration, which is not read.
- A file with a filter (or another stored encoding) that must be compared by content is unknown: nothing is shown. Git LFS files are compared by the hash in
  their pointer, without the lfs program.
- A rename is recognised when it is staged and the content is the same. A changed and renamed file counts as new.
- `.gitignore`, `info/exclude` and the user's own ignore file count, as in Git.

**When it is read again:** after the file, the folder, the index, HEAD or the current branch changes, on a save and when a tab is shown. Requests within 250 ms are joined. The next
read of the same thing waits at least one second and five times as long as the last one took. One read at a time in all of Folio, on the thread pool.

**In the window**

- **Status bar:** "Git: modified" (staged, untracked, ignored, conflict, no changes) for the shown tab, with a sentence as tooltip and accessible name. It is about the
  file on disk; unsaved text has its own sign.
- **Tree:** a letter after the name (M, S, U, D, !) and a dot on a folder with changes in it, in the text colour of the row, with words in the accessible name and
  tooltip. The letter carries the meaning, not a colour, so high contrast needs nothing more. Ignored entries are dimmed as before and say so.
- **Changes > Show Changes Since Last Commit** (`view.showChangesSinceCommit`, no shortcut): the tab's text against the last commit in the existing comparison
  (ADR 0868), so changes can be put back one by one. Enabled with any tab, like Show What Changed; the status bar says why when there is nothing to show.
- **Setting** `git.status` (Settings, Files), on by default. Off reads nothing of Git, the command included.

**What is watched** (added 2026-12-23): the Git folder and the folder with the file of the branch HEAD names (`refs/heads`, or `reftable`). At first
only the Git folder was. A commit moves the branch last, after its hooks, and writes nothing in the Git folder after that, so a commit that took longer
than 250 ms there could leave the old status standing until the next change.

## Consequences

- Folio has about 2,000 lines of format code to keep correct. Tests compare it with the real git over every state and format, and feed it damaged files.
- A repository in a newer format shows nothing until Folio learns it.
- A workspace that is not in a repository but holds several shows no marks in the tree; the status bar still works for each file.
- `replace` references and similarity-based renames are not followed.

## Platforms

- **Logic:** Core (reader), ViewModels (`GitStatusService`, words, command). The shell draws one text in the status bar and one in the tree.
- **Platform services:** the change monitor, for the direct children of the watched folders. No process, no Git installation.
- **macOS:** same; "a local drive" is any place the change monitor does not call poll-only. Paths compare by the platform's rule (`PathIdentity`).
- **iOS companion (iPhone, iPad):** has no repositories; it can show the words the desktop sends.
- **Data and protocol:** nothing stored but the setting. No bridge change.
- **Web layer:** unchanged.
- **Linux (later):** executable bits are compared between index and commit only, not on disk.

## Alternatives considered

- **git.exe with every known program switched off:** see Context 1. Safe only as long as the list is complete.
- **git.exe for the commit's version only:** still a process, an installation and an ownership check, for the smaller half of the work.
- **GitReader for objects and branches, own code for the index and the status:** the smaller part would come from the library, and the open pack files and the
  unchecked paths with it. Worth another look if keeping up with Git's formats becomes work.
- **LibGit2Sharp:** licence.

## References

- https://git-scm.com/docs/gitformat-index, https://git-scm.com/docs/gitformat-pack, https://git-scm.com/docs/reftable,
  https://git-scm.com/docs/racy-git, https://git-scm.com/docs/gitrepository-layout, https://git-scm.com/docs/gitattributes,
  https://git-scm.com/docs/gitignore, https://git-scm.com/docs/git-config (read from the copies installed with Git 2.45.1).
- https://github.com/kekyo/GitReader (README, `RepositoryAccessor`, `ObjectAccessor`, `WorkingDirectoryAccessor`).
- https://git-lfs.com and the pointer format in its specification (from memory of the format; checked by a test with a hand-made pointer only).

# 0500. Workspace enumeration and ignore rules: our own gitignore matcher, what of the spec it supports

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.4

## Context

SPEC 5.7 asks Find in Files to respect `.gitignore` and to stay responsive on folders with tens of thousands of files. Quick
Open (folio-y2u.3) and the workspace tree (folio-y2u.1) need the same file list and the same rules, so enumeration and ignore
matching are one reusable component in `Folio.Core.Workspace`, not part of the search.

`Microsoft.Extensions.FileSystemGlobbing` was checked first (Context7, `/dotnet/docs` "File globbing in .NET"): its patterns
support `*` and `**` only, no `?`, no bracket expressions, no escapes, no negation and no per-folder ignore files. It cannot
express gitignore, so it is not used. No third-party gitignore parser was added: a matcher written against the gitignore
documentation is about 300 lines, has no license question and is covered by a table of cases from that documentation.

## Decision

- **Components** (`src/Folio.Core/Workspace/`): `GlobPattern` (internal: gitignore wildcard syntax to an anchored,
  case-insensitive .NET regex, or a plain string compare when the pattern has no wildcard); `GitIgnoreFile` (parses one file);
  `IgnoreRules` (immutable stack of files); `PathGlobSet` (user-typed include/exclude lists); `IWorkspaceFileSystem` with
  `PhysicalWorkspaceFileSystem`; `WorkspaceFileEnumerator` with `WorkspaceEnumerationOptions` and `WorkspaceEnumerationStats`.
- **gitignore support** (https://git-scm.com/docs/gitignore, "PATTERN FORMAT"): blank lines and `#` comments; `\#` and `\!`;
  trailing spaces dropped unless escaped with `\`; `!` negation; trailing `/` = folders only; a `/` at the start or in the
  middle anchors the pattern to the file's folder, otherwise it matches the name at any depth; `*`, `?`, `[a-z]`, `[!a-z]`,
  `[^a-z]` (never matching `/`); leading `**/`, trailing `/**`, `/**/` (zero or more folders); other `**` act as `*`; CRLF
  files; a UTF-8 BOM. Precedence as git: the deepest ignore file with a matching rule decides, within a file the last matching
  rule wins, `.git/info/exclude` is below every `.gitignore`. A file inside an ignored folder cannot be re-included: the
  enumerator never enters an ignored folder, and `IgnoreRules.IsIgnoredOrInIgnoredFolder` gives the same answer for single paths.
- **Not supported:** POSIX classes (`[[:alpha:]]`), `core.excludesFile` (the global ignore file; it needs git config parsing),
  `.git/info/exclude` of a worktree whose `.git` is a file, and git's "unless the folder is tracked" behaviour (Folio has no
  index; a tracked file under an ignored pattern is left out, as `git status` would hide it if untracked).
- **Case-insensitive** matching everywhere: NTFS names are, and git on Windows defaults to `core.ignorecase=true`.
- **Where rules come from:** every `.gitignore` inside the workspace, whether or not it is a git repository (a folder an agent
  writes into often has one). When the workspace is inside a repository (an ancestor holds `.git`), the `.gitignore` files of
  the folders between the repository root and the workspace root and `.git/info/exclude` apply too. If those ancestor rules
  would ignore the workspace root itself, they are dropped: the user opened that folder on purpose.
- **Enumeration:** depth first, files of a folder before its subfolders, names in ordinal case-insensitive order, lazily.
  Folders skipped by name, ignore rules or exclude globs are never listed. Folder links (symbolic links, junctions) are not
  followed (no cycles, no escaping the workspace); file links are read. Hidden and system files are included. A subfolder that
  cannot be listed is counted and skipped; a root that cannot be listed throws.
- **Include/exclude globs** (`PathGlobSet`): comma-separated, gitignore wildcards plus `{a,b}` alternatives; a glob without `/`
  matches a name at any depth, a glob with `/` is anchored at the workspace root (`/` and `./` prefixes dropped); a matching
  folder covers everything in it; `\` is a separator, not an escape (Windows users type paths). Exclude wins over include and
  prunes folders; include filters files only.

## Consequences

- Quick Open and the tree reuse `WorkspaceFileEnumerator` (whole list) or `IgnoreRules` + `LoadAncestorRules` (per folder).
  The tree will need a "show ignored" or "show hidden" choice; both are options to add to `WorkspaceEnumerationOptions` there.
- A repository that relies on `core.excludesFile` shows those files in Folio. Revisit if users report it.
- Listings are directory queries; they do not open the files listed, so they cannot block agents' saves (ADR 0375). Ignore
  files are read with `SharedFile` (one open, closed before parsing).

## Alternatives considered

- **Microsoft.Extensions.FileSystemGlobbing:** no `?`, brackets, escapes or negation (see Context).
- **A third-party gitignore library (none evaluated in depth, licenses not checked):** adds a dependency and its own
  semantics to verify for a small, well-specified matcher; our table tests pin the behaviour instead.
- **Honour `.gitignore` only inside a git repository (ripgrep's default):** folders agents write often carry a `.gitignore`
  without being repositories (or with `.git` above the opened folder); honouring them everywhere is the more useful default.

## References

- SPEC 5.7; ARCHITECTURE 4.6; ADR 0375 (reads and replace-renames), 0501, 0502, 0503.
- https://git-scm.com/docs/gitignore (pattern format, precedence, "It is not possible to re-include a file if a parent
  directory of that file is excluded").
- https://learn.microsoft.com/dotnet/core/extensions/file-globbing (pattern formats of FileSystemGlobbing).
- Tests: `tests/Folio.Core.Tests/Workspace/IgnoreRulesTests.cs`, `PathGlobSetTests.cs`, `WorkspaceFileEnumeratorTests.cs`.

## Addendum (2026-12-21, folio-yzu.2): a matcher of our own instead of a translated regular expression

- **What changed.** `GlobPattern` no longer builds a .NET regular expression. Ignore files are untrusted input: a pattern the
  expression engine refuses, or one that is slow in it, stopped the tree, Quick Open, Find in Files and the link index for the whole
  folder. The pattern is now read into tokens and matched directly. It never throws, and it goes back only to the last `*` of the current
  folder and the last `**`, so stars do not multiply the work. There is no time limit any more because none is needed.
- **Semantics.** Where the documentation is silent, `wildmatch.c` decides, checked against `git check-ignore` 2.45.1: `-` first or last in
  brackets is itself; a range written backwards (`[z-a]`) holds only its first character; three or more stars act as two; POSIX classes
  (`[[:alpha:]]`, ASCII) are now supported, and an unknown class name makes that one pattern match nothing.
- **Kept, though git differs:** a bracket that is never closed is an ordinary character (git: the pattern matches nothing); a single
  capital in brackets ignores case (git compares it literally even with `core.ignorecase`); `a**/b` stays within one folder, as the
  documentation says (git strips the literal `a` first and then treats `**/` as leading).
- **Index builds always end.** `WorkspaceFileIndex` and `LinkIndex` report any exception as their `Error`, not only I/O and access
  errors, and a subscriber that throws no longer stops them half way (its exception is thrown when the build is done). In
  `LinkIndex` a document that fails counts as unreadable and the others are still checked.
- **Platforms:** Core only. Matching stays case-insensitive everywhere; on a case-sensitive file system it should follow the volume,
  as the paths do (ADR 0842), which is one place to change (`Token.Matches` and `CharClass.Contains`).

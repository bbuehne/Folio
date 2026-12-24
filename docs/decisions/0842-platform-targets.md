# 0842. Platform targets: macOS desktop and an iOS companion; every feature states its platforms

- **Status:** Accepted
- **Date:** 2026-12-18
- **Decided by:** the owner, after `docs/design/platform-ports.md`
- **Builds on:** [ADR 0841](0841-extensions-are-out-of-process-connectors.md) (connectors, transport-neutral protocol)

## Context

With the two-way link to Claude sessions (concept `docs/design/claude-session-bridge.md`), Folio has two roles: watching the
files agents change (needs the machine the agents run on) and answering what agents ask (works from any device). The owner
intends to port Folio. No port is scheduled yet; the goal now is that features planned from here on account for the ports.

## Decision

1. **Targets, in order:** macOS desktop (full role), then iOS for iPhone and iPad as a **companion** (Inbox and answering, reading
   documents, diffs and history; no folder watching, no Tectonic, no local connectors). **Linux later.** Windows stays the
   primary platform.
2. **The companion is an App Store app**, so notifications work properly (push notifications need a server; see 3).
3. **A phone reaches sessions through both** a desktop Folio acting as hub (paired, authenticated, encrypted) and a server (the
   CC-Docket server idea, or a Folio relay), using the same versioned JSON protocol (ADR 0841 decision 7).
4. **The owner has an Apple Developer account**: macOS builds are signed and notarized, iOS ships through the App Store. (Windows
   stays unsigned, ADR 0704.)
5. **Every ADR about a feature, protocol, stored data or platform service has a Platforms section** (added to
   `0000-adr-template.md`): where the logic lives, platform services behind interfaces, macOS, the iOS companion, OS-neutral data,
   WKWebView compatibility, and Linux notes. Process and tooling ADRs write "Not applicable".

## Consequences

- Features designed now (the session bridge's Inbox panel, Settings > Connections, notifications) must say what the iOS companion
  shows and keep their state in ViewModels.
- Core's 138 case-insensitive path comparisons and its 14 Windows-API files get an audit before the macOS port (filed as a task).
- The shell technology (Avalonia, MAUI, Uno, native) is chosen after a spike (filed as a task); nothing is built for it yet.
- Push notifications for iOS mean a server is required for the full companion experience; the hub alone notifies only while the
  app is open.

## Platforms

This decision defines the section; see the template.

## Alternatives considered

- **Linux first:** cheaper (no signing), but the owner has an Apple account and prefers macOS and iOS.
- **A web app served by the desktop hub as the companion:** cheapest, but weaker notifications on iOS; the owner chose a store app.
- **Hub only or server only:** the hub needs the desktop awake; the server needs someone to run it; the owner wants both.

## References

- `docs/design/platform-ports.md`; ADR 0704 (unsigned on Windows), 0840, 0841; Beads folio-ltg.

## Addendum: path identity audit (folio-ltg.4, 2026-12-19, Accepted (revisit))

**Decision.** Every comparison that decides whether two strings name the *same file or folder* goes through
`Folio.Core.Paths.PathIdentity` (ADR 0847): `PathIdentity.Comparison` / `Comparer` (the platform's rule: case-insensitive on
Windows, macOS and iOS, case-sensitive elsewhere), and `PathIdentity.CaseKey` where a path becomes a hashed key. Comparisons that
are not path identity keep their own rule, stated below. No behaviour changes on Windows: the platform rule there is the
`OrdinalIgnoreCase` (and `ToUpperInvariant` for keys) the code used before, so stored history keys, the pipe name and preview host
names are unchanged.

**Seams, not a switch.** Product code has no global mutable case setting. A site that tests (or a port) need with another rule
takes it by option or argument, defaulting to the platform: `FileChangeMonitorOptions.PathCase` (the change monitor's keys,
watcher slots, folder snapshots, `IsUnder`), `WorkspaceTreeLister(root, fileSystem, pathCase)` (root containment, per-folder rule
cache), `WindowViewModel.PathsEqual(a, b, rule)` (tab de-duplication). Everything else reads the platform rule directly.

**One normalizer.** `RecentPath.Normalize` (ADR 0059) and `ProjectIdentity.Normalize` (ADR 0847) now share one implementation
(`PathNormalization.Normalize`, internal). They are not quite the same rule, and both spellings are stored (recent lists, tab
colour rules and history keys use the recent one), so the shared code keeps two named spellings (`PathSpelling.Recent` /
`.Project`) that differ only on Windows: the project spelling upper-cases the drive letter, also drops the `\\.\` device prefix and
accepts `\\?\C:` without a separator; the recent spelling keeps the drive letter as typed, keeps `\\.\` forms and turns `/` into
`\` before looking at the prefix. Making them one spelling would change stored text (and orphan history keyed on a `\\.\` path), so
it was not done. Off Windows the recent spelling used to replace `/` with `\` and refuse every path; it now works there.

**Classification of the 206 `OrdinalIgnoreCase` uses in `src/Folio.Core` and `src/Folio.ViewModels` (main at ba3419b).**

| Category | Lines | Rule after the audit | Where |
| --- | ---: | --- | --- |
| Path identity (full paths, folders, containment, path-keyed sets and maps, names of entries on disk) | 89 | `PathIdentity` (moved) | change monitor and `PathPolicy`; recent list; session buffers; tab colours and repository colours; history folder check; LaTeX sources, builds, pruner, log parser, PDF host; link index `.gitignore`; preview folder roots and drive check; user style and settings file names; install layout, release notes; workspace tree, index, ignore base folder, file operations (incl. case-only rename); crash and log pruning; export same-file check; default-app path; `PATH` entries; ViewModels: open-document dedup, tabs, Quick Open, Problems/Backlinks, Replace in Files root, tab-colour dialog and service, LaTeX preview, workspace tree lookups |
| The rule itself | 3 | unchanged | `PathIdentity` (2), `ProjectIdentity.WithDiskCase` (finds the disk spelling; runs only where case is folded) |
| Windows path prefixes (`\\?\UNC\`) | 3 | unchanged (protocol tokens) | `PathNormalization` (from `RecentPath` and `ProjectIdentity`), `PathPolicy.IsUncPath` |
| File extensions and file types | 14 | unchanged: insensitive on every platform by design (`.MD` is Markdown everywhere; a type, not an identity) | `FormatInfo`, Follow End `.log`, image, data and content types, `.tex`, LaTeX log, link index Markdown/HTML |
| Name patterns and policy lists | 15 | unchanged: their own documented rule | history exclusions (ADR 0833 and 0839 rule, 3), glob patterns, `.folio-tmp`/`.folio-bak` and session temp suffixes, `pdf.worker` prefix, skipped folder names (`node_modules`, 5), Windows reserved device names (3) |
| Display order (sorting, not identity) | 8 | unchanged | link index, tab colour rules, LaTeX candidates, workspace listing, Find/Replace in Files |
| Case-mismatch detection | 1 | unchanged: deliberately ignores case to warn about a link whose case differs from the disk (link index) | `LinkIndex.CaseDiffersUnderRoot` |
| Not paths | 73 | unchanged | SHA-256 hex (5), hosts, schemes, HTTP headers and methods, HTML/CSS tokens, clipboard headers, environment variables, registry keys and value names, ProgIds, setting values and enum names, command-line arguments, zip entry names, palette names, UI filter text, diagnostics wording |

In addition, 6 path keys made with `ToUpperInvariant` now use `PathIdentity.CaseKey`: history file key (`HistoryStore.FileKey`),
instance pipe identity, LaTeX build folder, log path hash, document-folder and user-content preview hosts. 118 `OrdinalIgnoreCase`
uses remain, all in the unchanged rows (plus one doc reference).

**Windows-API files in `Folio.Core` and what a port needs.** The "14" above came from a rough count; a search on 2026-12-19
(`LibraryImport`, `DllImport`, `Microsoft.Win32`, `SupportedOSPlatform("windows")`, pipe ACLs, `WindowsIdentity`,
`SafeFileHandle`) finds 16 files: 9 call Windows-only APIs, 7 use portable .NET APIs with Windows semantics. Nothing was
refactored; the macOS column is a direction to verify in the port spike, not a checked fact.

| File | Windows dependency | Interface a port needs |
| --- | --- | --- |
| `Ipc/CurrentUserPipe.cs`, `Ipc/CurrentUserPipe.Integrity.cs` | named-pipe ACLs, token and integrity-label P/Invoke (advapi32, kernel32) | new `ICurrentUserChannel` (listen/connect for the current user only; on macOS a Unix socket in a private folder with a peer-uid check) |
| `Ipc/InstanceServer.cs`, `Ipc/InstanceClient.cs` | `NamedPipe*Stream` over `CurrentUserPipe` | the same `ICurrentUserChannel` (stream factory) |
| `Ipc/InstanceIdentity.cs` | `WindowsIdentity` user SID and session in the instance name | user id from `ICurrentUserChannel` (or `IUserIdentity`) |
| `Integration/WindowsRegistryAccess.cs` | HKCU registry | already `IRegistryAccess`; a port replaces its users (file associations, Explorer preview) with a shell-integration interface instead |
| `Integration/WindowsAssociationQuery.cs` | `AssocQueryStringW` (shlwapi) | already `IAssociationQuery` |
| `Workspace/RecycleBin.cs` | `IFileOperation` COM, `SHCreateItemFromParsingName` | already `IRecycleBin` |
| `Net/SystemProxy.cs` (`WindowsSystemProxy`) | `WinHttpGetIEProxyConfigForCurrentUser` | already injected as `Func<SystemProxySettings>`; name it `ISystemProxySource` when a second implementation exists |
| `Paths/KnownFolders.cs` | `SHGetKnownFolderPath` (LocalLow) | already a delegate into `AppPaths`; returns null off Windows |
| `Documents/FileLinks.cs` | `GetFileInformationByHandle` (link count, file id) | new `IFileIdentity` (on Unix: `st_nlink`, `st_dev`+`st_ino`); returns 1 / no identity off Windows today |
| `IO/SharedFile.cs`, `Documents/DocumentFile.cs`, `Search/ReplacePlanner.cs`, `History/HistoryStore.cs` | portable `SafeFileHandle`/`FileShare.ReadWrite \| Delete` and the reparse-point attribute; correctness relies on Windows sharing rules | none expected; re-check atomic-save and sharing behaviour on APFS in the spike |
| `Watching/FileSystemAccess.cs` | portable APIs; sharing-violation `HResult` codes, `FileSystemWatcher` behaviour | already `IFileSystemAccess` and `IDirectoryWatcherFactory`; map the Unix error codes |

**Left on purpose.** Case-sensitive macOS volumes and Windows folders with per-directory case sensitivity still use the platform
rule (needs a per-volume query: a port task). Windows-only path text outside comparisons (`/` to `\` in `LogPrivacy` and the LaTeX
build folder name, drive and UNC logic in `PathPolicy`, reserved device names) is untouched. `Folio.Core.TabColors.ProjectRoot`
(ADR 0823) stays a separate root rule.

**Amendment 2026-12-23 (folio-kgc.3): the Unicode form of a name on macOS.** APFS finds a file by either spelling of an accented
letter ("é" as one character, NFC, or as "e" and an accent, NFD) and keeps the one it was created with. Checked on APFS with 20 pairs
of names. As text the two differ, so one file could get two tabs, two histories and two sets of comments.

- `PathCase.InsensitiveAnyForm` is the rule of macOS and iOS: both sides decomposed, then without case. Windows and Linux keep theirs,
  and a test pins two keys stored on Windows.
- A `StringComparison` cannot express it, so `PathIdentity.Comparison` and `ComparisonFor` are gone. In their place: `Equals`, `Comparer`,
  `IsSameOrBelow`, and `Below`, which gives the part of a path below a folder. A path is never cut at the length of another one: the
  same folder can have two lengths.
- The path is not rewritten: it is shown, stored and opened as the disk or the user spelled it. (Rejected: composing every path where it enters
  Core. A network volume may know only the other spelling, and one missed entrance would be a silent difference.)
- Not followed: APFS also takes "ß" for "ss", "ﬁ" for "fi" and "ſ" for "s". Volumes that tell the forms apart (some network volumes) are compared
  by the same rule, as case-sensitive ones are.
- The known gap of the git index is closed: the entries below a folder are found by the platform's rule (`GitIndex.EntriesBelow`), so files
  deleted from a folder are told when the disk and the index spell the folder differently, in letter case too.
- Matching a name with a pattern or with typed text composes the name (NFC, `PathIdentity.Composed`), on macOS and iOS only. Git does the same
  with names it reads from the disk (`core.precomposeunicode`) and takes the patterns of `.gitignore` and `.gitattributes` as they are
  written, so Folio leaves those as they are too. Folio's own patterns and typed text are composed as well: the local history exclusions, the
  files to include and exclude in Find in Files, Quick Open and the filter of the activity feed. An exclusion is also tried as it is written,
  so it never excludes less than before. Quick Open shows the composed name and opens the file by its own path.
- The names of skipped folders (`search.excludedFolders`) are compared by `PathIdentity.TypedNameComparer`: without letter case on every
  platform, as before, and on macOS and iOS in either form.
- The name on disk (`NameOnDisk`) and the folders of open requests are compared by `PathIdentity`, and so is a rename to another
  spelling of the same name on a volume without an exclusive rename.

**Amendment 2026-12-23 (folio-kgc.9): words of the system, and names that only Windows refuses.**

- Texts of Core and ViewModels that name a thing of the system take it from `SystemWords`: File Explorer and the Recycle Bin are Finder
  and the Trash on a Mac. The Settings pages still speak of Windows: which of them a Mac app shows is decided with that app.
- `"`, `<`, `>`, `|`, `*` and `?` are ordinary characters of a name on a Mac. The command line, the instance channel, relative links and
  the folder that serves a document's pictures refuse them on Windows only (`PathCharacters`); before, `Why?.md` could not be opened that
  way on a Mac. Control characters stay refused everywhere, and so does a colon in a relative link.
- Decided by the owner 2026-12-24: a new file or a rename in the folder tree follows the Windows rules on every platform
  (`WorkspaceFileOperations.ValidateName`), because folders are shared between systems. Existing files with such names open on a Mac.

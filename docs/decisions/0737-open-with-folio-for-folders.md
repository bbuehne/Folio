# 0737. "Open with Folio" for folders: Directory verbs per user, opt-in, the folder opens as the workspace

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16

## Context

SPEC 5.9 asks for an Explorer "Open with Folio" entry for files **and folders**. folio-4x5.2 (ADR 0720) built the file verb
(`SystemFileAssociations\.ext\shell\Folio.Open`) and deferred folders so the shared settings schema change stayed separate
(Beads folio-4x5.9). Opening a folder already works through the command line and the instance pipe (ADR 0070, 0525): a
folder target becomes a window's workspace (tree, Find in Files).

What the documentation says. Microsoft Learn "Creating Shortcut Menu Handlers"
(<https://learn.microsoft.com/en-us/windows/win32/shell/context-menu-handlers>, read 2026-12-16) documents static verbs
(`shell\<verb>` with a display string and a `command` subkey whose default value is the command line, `%1` being the
item), that `HKCU\Software\Classes` verbs need no elevation, and the `Directory` predefined object. It does not define
`%V`; no Microsoft Learn page found in this session does. `%V` for `Directory\Background` is the long-standing convention
(VS Code's and Git for Windows' installers use `"%V"`): the folder whose background was right-clicked, since a background
menu has no selected item for `%1`. This is recorded as **unverified against an official reference**.

## Decision

- **Setting** `fileAssociations.folders` (bool, default **false**), like the file types: Folio never changes Explorer
  without a user action. Additive key, so no schema version bump (`schemaVersion` stays 1; a file without the key gets the
  default). Shown in Settings > Windows integration > Open with Folio as **Folders** (AutomationId
  `Setting_AssociateFolders`, tag "Changes Windows", installed-only like the other integration toggles) and in the
  first-run Welcome (`Welcome_AssociateFolders`), worded by the same `SettingsCatalog` row.
- **Registry** (per user, `HKCU\Software\Classes`, written only by an installed Folio through the follower and the
  Velopack hooks, ADR 0724; the registry seam of ADR 0723 in tests):
  - `Directory\shell\Folio.Open`: default `Open with Folio`, `Icon` = `"<exe>",0`, `command` = `"<exe>" "%1"`.
  - `Directory\Background\shell\Folio.Open`: the same text and icon, `command` = `"<exe>" "%V"`.
  - `<exe>` is `<install root>\current\Folio.exe` (ADR 0721). No ProgID, no `OpenWithProgids`, no Default apps capability
    (a folder is not a file type), never a value on `Directory\shell` itself (that is the default verb, not Folio's).
  - `Drive\shell` is **not** registered: right-clicking a drive icon does not offer Folio. Revisit if asked for.
- **Exact removal.** Turning the setting off, the before-uninstall hook (`FileAssociations.UnregisterAll`) and the follower
  delete the two `Folio.Open` keys (whatever they hold: `Folio.Open` is Folio's key name, as for the file verb) and then
  prune `shell`, `Background`, `Directory` upwards only while completely empty. Other apps' verbs, shell extensions and
  values are left byte for byte (Core tests compare full hive snapshots).
- **Drive roots.** For a drive's background `%V` is `C:\`, so the command line ends in `"C:\"`; the C runtime splits that
  as `C:"` (the backslash escapes the quote). `CommandLineParser` reads exactly that three-character form (`<letter>:"`)
  back as the drive root, which also makes `folio "D:\"` from a terminal work. Longer `...\"` paths keep the explained
  error (ADR 0040). Whether Explorer shows `Directory\Background` verbs on a drive root at all is not verified here.
- **Where the folder opens** (routing, through the unchanged command line and single-instance pipe):
  - A folder that a window already shows goes to that window (as an already open file goes to its tab), which is
    brought forward; no second window for the same folder.
  - Otherwise ADR 0525 is unchanged: the target window (the most recent, or a new one with `--new-window`) takes it if it
    has no folder; a window that shows another folder is never replaced, so a new window opens.
  - `AppViewModel.OpenPathsAsync` brings the target window forward as before, except when nothing opened in it and a
    folder went to another window: then that window comes forward, so the Explorer verb shows the folder it opened.
    `OpenDocumentResult.Window` carries the folder's window for this.

## Consequences

- The Windows 11 context menu shows static verbs only under "Show more options", as for the file verb (ADR 0720).
- Nothing here was exercised against a real Explorer in this session: the registry layout and `%1`/`%V` are covered by
  Core tests on the in-memory registry; the click in Explorer is verified by the owner on an installed build.

## References

- SPEC 5.9; ADR 0040, 0070, 0525, 0720, 0721, 0723, 0724, 0731; Beads folio-4x5.9.

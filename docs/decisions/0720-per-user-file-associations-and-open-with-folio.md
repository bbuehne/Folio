# 0720. Per-user file associations and "Open with Folio": registered, never made the default

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

SPEC 5.9: per-user associations for the supported extensions, registered by the installer, toggleable in Settings, and
"do not hijack associations without the user's action"; plus an Explorer "Open with Folio" entry. Folio installs per
user without administrator rights (ADR 0009, 0701), so only `HKCU\Software\Classes` is available. Windows 10/11 keep the
user's default app per extension in `HKCU\...\Explorer\FileExts\.ext\UserChoice`, protected by a hash; an app that writes
it is breaking a Windows protection, and the documented way for an app is to make itself a candidate and let the user
choose (Microsoft "Default Programs" / "File types and URI associations" docs; general knowledge, not re-read today).
The Settings window already stored two toggles, `fileAssociations.markdown` and `.html`, default off (ADR 0050).

## Decision

For each enabled type (Markdown: `.md`, `.markdown`; HTML: `.html`, `.htm`), under `HKCU\Software\Classes`:

- a ProgID, `Folio.Markdown` / `Folio.Html`: default value and `FriendlyTypeName` = "Markdown document" / "HTML document",
  `DefaultIcon` = `"<exe>",0`, `shell\open\command` = `"<exe>" "%1"`;
- `.ext\OpenWithProgids\<ProgID>` (REG_NONE, empty): Folio is listed in "Open with" and offered in Windows' default-app
  choice. The extension's default value is **never** written and `UserChoice` is **never** touched, so Folio does not
  become the default even where no default exists. The user picks Folio in Open with > Choose another app (or Settings >
  Apps > Default apps); the Settings window says so;
- `SystemFileAssociations\.ext\shell\Folio.Open` ("Open with Folio", `Icon`, `command` = `"<exe>" "%1"`): a context-menu
  verb that works whatever the default app is (on Windows 11 under "Show more options").

`<exe>` is `<install root>\current\Folio.exe`, always quoted (ADR 0721). Writes are idempotent: a value is written only
when missing or different, and Windows is told (`SHChangeNotify(SHCNE_ASSOCCHANGED)`) only when something was written.

Unregistering a type deletes Folio's ProgID tree and verb key, deletes only Folio's `OpenWithProgids` value, then
removes the keys on the way up (`OpenWithProgids`, `.ext`, `shell`, `SystemFileAssociations`) only if they are now
completely empty, never `Software\Classes` itself. Other apps' values and keys are untouched (tests compare full
snapshots). The uninstall hook unregisters every type regardless of the settings (ADR 0724).

Folders ("Open with Folio" on a folder, SPEC 5.9) are not registered yet: no setting for them exists, and adding one is
a settings-schema change; tracked as a Beads issue (see PROGRESS).

## Consequences

- Turning a toggle on never changes what double-click does until the user chooses Folio in Windows.
- A user who made Folio the default and then turns the toggle off (or uninstalls) is left with a `UserChoice` naming a
  ProgID that no longer exists; Windows then asks which app to use. Folio cannot clean `UserChoice` without writing it.
- Pruning can remove a key that existed but was already empty before Folio wrote into it (an empty key carries no data);
  a key with any value or subkey is never removed.
- Not verified on a real hive: how Explorer shows the entries, the icon, and the Windows 11 default-app flow (RELEASING.md
  manual checks, folio-4x5.8).

## Alternatives considered

- **Write `.ext` default = ProgID when the toggle is on:** silently becomes the default where no `UserChoice` exists:
  hijacking by SPEC's rule.
- **Write `UserChoice` (hash reverse-engineered by some tools):** defeats a Windows protection; refused.
- **`Applications\Folio.exe` with `SupportedTypes`:** keyed by file name, so another `Folio.exe` could collide; the
  ProgID plus `OpenWithProgids` gives the same Open with entry.
- **A registry manifest of what Folio created (for exact undo of pre-existing empty keys):** more state to keep in sync
  for no observable benefit.

## References

- SPEC 5.9; ADR 0009, 0050, 0700, 0721, 0723, 0724; Beads folio-4x5.2
- https://learn.microsoft.com/windows/win32/shell/fa-progids
- https://learn.microsoft.com/windows/win32/shell/how-to-include-an-application-on-the-open-with-dialog-box

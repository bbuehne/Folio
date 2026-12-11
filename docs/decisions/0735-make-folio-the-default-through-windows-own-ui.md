# 0735. "Make Folio the default": a capable-app registration, and the user confirms in Windows' own Default apps page

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Owner request (2026-12-11): "Can Folio trigger an alert to become the default way that a file type opens, .md for example?"
"Yes, add it." ADR 0720 registers Folio per user as a candidate (ProgIDs, `OpenWithProgids`, "Open with Folio") and never
writes the default. Windows keeps the user's default per extension under the hash-protected
`HKCU\...\Explorer\FileExts\<ext>\UserChoice`; writing or forging it defeats a Windows protection, so that stays refused.

What Microsoft documents (Microsoft Learn, read 2026-12-11 through a web-fetch agent; Windows SDK 10.0.26100 `shlwapi.h` read
locally):

- **Default Programs registration** (<https://learn.microsoft.com/windows/win32/shell/default-programs>): an app lists itself
  under `RegisteredApplications` with a value naming the path of its `Capabilities` key, which holds `ApplicationName`,
  `ApplicationDescription` (required: without it the app is not listed) and a `FileAssociations` subkey of
  `.ext = ProgID` values. The page says the capabilities path may be under HKCU or HKLM and that "The choice of default should
  be user driven". It documents only the HKLM `RegisteredApplications` key; the per-user one is documented by the next page.
  `ApplicationIcon` is not in that page's table (it is widely used; Folio writes it, its effect is unverified).
- **`ms-settings:defaultapps`** (<https://learn.microsoft.com/windows/apps/develop/launch/launch-default-apps-settings>, linked
  from <https://learn.microsoft.com/windows/apps/develop/launch/launch-settings-app>): opens Settings > Default apps; from
  Windows 11 21H2/22H2 with the 2023-04 cumulative update, and 23H2 and later, a query parameter opens the page of one app:
  `registeredAppUser=<name>` for a value under `HKEY_CURRENT_USER\Software\RegisteredApplications` (per-user installs),
  `registeredAppMachine` (HKLM), `registeredAUMID` (packaged apps). Values are URI-escaped.
- **`SHOpenWithDialog`** (<https://learn.microsoft.com/windows/win32/api/shlobj_core/nf-shlobj_core-shopenwithdialog>): "Starting
  in Windows 10, the OAIF_ALLOW_REGISTRATION, OAIF_FORCE_REGISTRATION, and OAIF_HIDE_REGISTRATION flags will be ignored"; the
  dialog can no longer change the default program, and it needs one file.
- **`IApplicationAssociationRegistrationUI::LaunchAdvancedAssociationUI`**
  (<https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-iapplicationassociationregistrationui-launchadvancedassociationui>):
  "Starting in Windows 10, this does not launch the association dialog box"; it only tells the user to use Settings. (The
  interface's own page returned 404; no explicit deprecation notice was read.)
- **`AssocQueryStringW`** (<https://learn.microsoft.com/windows/win32/api/shlwapi/nf-shlwapi-assocquerystringw>, ASSOCSTR enum page):
  reads an association for an extension; `ASSOCSTR_PROGID` (Windows 10 and later) is, per `shlwapi.h`, the ProgId "based on user
  default settings"; `ASSOCSTR_EXECUTABLE` is the executable of a verb's command; with `ASSOCF_NOTRUNCATE` a short buffer gives
  `E_POINTER`. `shlwapi.h`: `ASSOCF_NOTRUNCATE = 0x20`, `ASSOCF_INIT_IGNOREUNKNOWN = 0x400` ("dont use the Unknown progid,
  instead fail"), `ASSOCSTR_EXECUTABLE = 2`, `ASSOCSTR_PROGID = 20`. Checked read only on the owner's machine: `.md` gives
  ProgID `Folio.Markdown` and the installed `current\Folio.exe` (the owner already chose Folio), `.html` gives `BraveHTML`, and
  without `IGNOREUNKNOWN` an extension with no default answers `OpenWith.exe`.
- **`SHChangeNotify`** (<https://learn.microsoft.com/windows/win32/api/shlobj_core/nf-shlobj_core-shchangenotify>): apps that
  register handlers must send `SHCNE_ASSOCCHANGED` with `SHCNF_IDLIST` (already done by `WindowsShellChangeNotifier`, ADR 0720).

## Decision

- **Capable-app registration** (Core `FileAssociations`, part of the existing opt-in registration, per user, no admin):
  `HKCU\Software\RegisteredApplications\Folio` = `Software\Folio\Capabilities`; under it `ApplicationName` = `Folio`,
  `ApplicationDescription`, `ApplicationIcon` = `"<exe>",0`, and `FileAssociations\.md`/`.markdown` = `Folio.Markdown`,
  `.html`/`.htm` = `Folio.Html` for the enabled types only. The app values come with the first registered type and go with the
  last; `Apply` registers enabled types before unregistering the others, so switching types never removes them. Unregister
  deletes only Folio's own mappings, deletes the `RegisteredApplications\Folio` value only while it still points at Folio's
  capabilities, and removes `Software\Folio` and `Software\RegisteredApplications` only when empty (the ADR 0720 rule). The
  uninstall hook removes it all (`UnregisterAll`).
- **Versioning:** `IsRegistered` compares every value Folio owns, so a registration from before this change (no capabilities)
  is not current and the next `Apply` (after-update hook or settings follower) adds them, as the icon change did (ADR 0730).
- **The confirmation UI is Windows Settings' Default apps page for Folio:** `ms-settings:defaultapps?registeredAppUser=Folio`
  (`DefaultApps.SettingsPageUri`), opened with ShellExecute by a launcher that refuses any other URI. On Windows 11 builds
  without the 2023-04 update and on Windows 10 the parameter is not documented; the page should then open on the general
  Default apps list (not verified). Not chosen: the Open with picker (`SHOpenWithDialog`) needs a file, cannot set a default
  since Windows 10 except through its own "Always" button on a file the user opens, and would have to be shown modally from
  Folio; `LaunchAdvancedAssociationUI` only shows a "go to Settings" message since Windows 10.
- **Reading the result** (Core `DefaultApps.Check`, read only, through the `IAssociationQuery` seam; real implementation
  `WindowsAssociationQuery` = `AssocQueryStringW` with `NOTRUNCATE | INIT_IGNOREUNKNOWN`): an extension counts as Folio's when
  its default ProgID is Folio's ProgID for the type, or its `open` executable is this install's `current\Folio.exe`.
- **The prompt** (ViewModels `Integration/DefaultAppViewModel`, App.Wpf `Controls/DefaultAppBanner` under the menu of every
  main window): "Make Folio the default for Markdown files?" with **Open Default apps**, **Not now** and **Don't ask again**.
  Offered at most once per run (`OfferAtStart`, after the session's windows and the first-run Welcome; never in a `--wait`
  background primary), only when `fileAssociations.markdown` is on, `fileAssociations.askToMakeDefault` is on and `.md` does not
  open with Folio. Not now hides it for the run; Don't ask again writes `askToMakeDefault = false`. After Open Default apps the
  bar says "Choose Folio in Windows Settings" with **Check again**; the next activation of any Folio window (the user coming
  back) re-reads the defaults, and the bar then says "Folio now opens Markdown files." (or keeps waiting). Never modal, never
  focused, never repeated in a run. HTML is not prompted (the owner asked about Markdown); its status and the button cover it.
- **Permanent buttons:** Settings > File associations shows who opens Markdown and HTML, **Make Folio the default app...** and
  **Check again** (`Setting_MakeDefault`, `Setting_DefaultCheckAgain`, statuses `Setting_DefaultMarkdownStatus`/`...Html...`),
  and the check box **Offer to make Folio the default for Markdown files** (`Setting_AskToMakeDefault`). The Welcome shows the
  status and **Make Folio the default app...** (`Welcome_MakeDefault`) when the saved settings already associate a type (the
  registration exists only after Done). The button is disabled until a type is associated (Windows lists only registered apps).
- **Setting:** `fileAssociations.askToMakeDefault` (bool, default true, schema-validated). It never reaches the registry, and
  the `ShellIntegrationFollower` ignores changes to it.
- **Where it exists:** only in an installed copy that follows its settings (`ShellIntegrationPolicy.FollowsSettings`). Dev,
  test, Snap and automation runs have no model (no bar, no Settings button). Test hook (honoured only with an overridden data
  folder): `FOLIO_TEST_DEFAULT_APPS=other|folio` uses an in-process fake for the defaults and a launcher that appends the URI
  to `<data>\local\default-apps-launches.txt` and then reports Folio as the default; Folio.Snap's `simulatedDefaultApps` sets it.

## Consequences

- Folio still never writes `UserChoice` or an extension's default value; the change of default is always the user's click in
  Windows.
- A second app that also registers the name "Folio" under `RegisteredApplications` would be overwritten by Folio's value
  while Folio's associations are on (Folio's unregister leaves a foreign value alone).
- Not verified until the owner tries it on a real install (RELEASING.md 8.3): that Settings lists Folio with its icon and
  description, that `registeredAppUser=Folio` opens Folio's own page on his Windows 11 build, that choosing Folio there for
  `.md` makes the bar say so on return, and the behaviour on Windows 10.

## Alternatives considered

- **Write or forge `UserChoice`:** refused (ADR 0720).
- **`SHOpenWithDialog` for a `.md` file:** documented as unable to set defaults since Windows 10 apart from its own "Always"
  choice; needs a real file and a modal dialog.
- **`IApplicationAssociationRegistrationUI`:** shows only a "use Settings" message since Windows 10.
- **Prompt on every start until accepted:** nagging; once per run plus "Don't ask again" is the owner's "never nag" rule.

## References

- SPEC 5.9; owner request 2026-12-11; ADR 0720, 0721, 0723, 0724, 0730, 0731; Beads folio-4x5.14
- Links in Context.

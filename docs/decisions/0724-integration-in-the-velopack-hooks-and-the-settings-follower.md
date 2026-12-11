# 0724. Integration runs in the Velopack hooks and, for the toggles, in an installed primary

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

ADR 0700 reserved the install, update and uninstall hooks for folio-4x5.2/4x5.3. Hooks have 30 s (install, uninstall)
and 15 s (update), no UI, and cannot cancel. The association toggles live in settings.json, which the user can also edit
by hand (ADR 0050).

## Decision

- `--veloapp-install` (`OnAfterInstallFastCallback`) and `--veloapp-updated` (`OnAfterUpdateFastCallback`, run by the new
  version): read settings.json read-only (missing or invalid means defaults: no associations), register the enabled
  types, unregister the others, ensure `current\bin` is on PATH (`ShellIntegration.Install`/`Updated`, idempotent).
- `--veloapp-uninstall` (`OnBeforeUninstallFastCallback`): first remove every association and the PATH entry, whatever the
  settings say, then the existing cache deletion (ADR 0010). The settings file keeps the toggles, so a reinstall restores
  the user's choice.
- `--veloapp-obsolete`: nothing.
- Each hook step logs what it did to Folio's log (category `Folio.Integration`) and never throws.
- A running primary follows the toggles (`FileAssociationFollower`): once at start (an edit made while Folio was closed),
  then on every change of `fileAssociations.*` from the Settings window or an external edit, on the thread pool, one at a
  time, always applying the latest settings, failures logged. Only when `ShellIntegrationPolicy.FollowsSettings`: an
  installed layout (Setup or portable), no `--data-dir`/`FOLIO_DATA_DIR`, no `--automation`. Elsewhere the toggles are
  stored only (as before).
- PATH is not a toggle: every install has `folio` on PATH; uninstall removes it.

## Consequences

- A user who runs an installed Folio with `--data-dir` gets no registry changes from that run's toggles (the hooks still use
  the default data folder).
- Not verified: the hooks inside a real install, update and uninstall (RELEASING.md manual checks, folio-4x5.8).

## References

- SPEC 5.9; ADR 0010, 0050, 0700, 0702, 0720 to 0723; Beads folio-4x5.2, folio-4x5.3
- https://docs.velopack.io/integrating/hooks

## Amendment (2026-12-11, folio-4x5.12: PATH becomes an opt-in setting, owner decision q15)

The owner installed Folio and nothing told him what it would do or change. Decision q15 keeps Velopack's one-click per-user
install but changes the rules above:

- **PATH is now a setting**, `shell.folioOnPath`, default **off**. The bullet "PATH is not a toggle: every install has `folio`
  on PATH" is withdrawn. The install and after-update hooks apply associations **and** PATH as the settings say
  (`ShellIntegration.ApplySettings`: the entry is added when the setting is on and removed when it is off). The running
  follower, renamed `ShellIntegrationFollower`, follows `shell.*` as well as `fileAssociations.*`, under the same conditions
  (`ShellIntegrationPolicy.FollowsSettings`: installed layout, no `--data-dir`/`FOLIO_DATA_DIR`, no `--automation`).
- **Existing installs keep their PATH entry.** Before applying, the hooks and the follower run
  `ShellIntegration.MigratePathSetting`: when `shell.folioOnPath` is **not in settings.json** (any value counts as present,
  `SettingsStore.IsSetInFile`) and `<root>\current\bin` **is** on the user's PATH, it writes `true` (one key, through
  `SettingsStore.Update`, which keeps the rest of the file; it creates the file if there is none). So an update from a
  version that added PATH unconditionally changes nothing the user sees, and the Settings toggle shows the truth. A key the
  user wrote, true or false, is never overridden. An absent key never removes an existing entry: if the file cannot be
  read or used, nothing is written and the entry is kept for that run (`NotWritten`); the migration is tried again next time.
  This is the only time a hook writes settings.json; before, hooks only read it.
- **Uninstall is unchanged:** every association and the PATH entry are removed whatever the settings say.
- The first-run Welcome (ADR 0731) offers the PATH choice and the two association toggles; Settings > Command line has the
  PATH toggle (`Setting_FolioOnPath`).

Consequences: a fresh install changes nothing in the registry until the user ticks something (in the Welcome or Settings).
A user who had turned PATH off by deleting the entry by hand before this version, without a settings key, is migrated as
"absent" (correct); one who edits the PATH entry back in by hand while the key is absent gets it adopted as "on" at the next
start (accepted: the entry is Folio's own folder). Not verified in a real install: RELEASING.md 8.1.

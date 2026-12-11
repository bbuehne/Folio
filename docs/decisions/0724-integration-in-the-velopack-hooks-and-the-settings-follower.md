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

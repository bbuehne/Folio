# 0010. Velopack packId must not be "Folio"; uninstall clears only the cache

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Velopack installs per user to `%LocalAppData%\{packId}` and on uninstall
"removes the entire install directory", including anything stored in it.
Folio keeps user data under `%LOCALAPPDATA%\Folio\` (session, recent files,
**hot-exit buffers**, logs; ADR 0026). If the packId were `Folio`, the install
root and the data root would be the same folder and uninstalling would delete
unsaved work.

## Decision

- packId: **`FolioApp`** (install root `%LOCALAPPDATA%\FolioApp`). The exe and
  display name stay "Folio" (`--mainExe`, `--packTitle`).
- The uninstall hook (`OnBeforeUninstallFastCallback`, `--veloapp-uninstall`,
  30 s limit, no UI) deletes `%LOCALAPPDATA%\Folio\Cache` only (WebView2 user
  data folders, Tectonic binary and package cache). Session, recent files,
  hot-exit buffers, logs and roaming settings stay, so a reinstall picks up
  where the user left off.
- A test in folio-4x5.1 checks that no Folio data path lies inside the
  Velopack install root (`VelopackLocator.Current.RootAppDir`).

## Consequences

- Uninstall leaves user data behind by design; the release docs (folio-4x5.1)
  say where it is and how to remove it by hand.
- The packId is effectively permanent: changing it later makes existing
  installs look like a different app to the updater.
- Status is "revisit" because the name `FolioApp` and the "keep user data on
  uninstall" policy are judgment calls; the "not `Folio`" part follows from
  the documented uninstall behavior.
- To verify in folio-4x5.1: the hook runs and finishes within the limit, and
  deleting the WebView2 cache while no WebView2 process runs succeeds.

## Alternatives considered

- **packId `Folio`, data elsewhere (`%LOCALAPPDATA%\Folio.Data`):** works, but
  every path in ARCHITECTURE 8 and existing dev data would move; no benefit.
- **Store data inside the install root:** lost on uninstall; Velopack docs
  advise against it for anything that must persist.
- **Delete all data on uninstall:** would silently destroy hot-exit buffers.

## References

- SPEC 5.1 (hot exit), 7 (M7)
- ARCHITECTURE 8, section 11 item 14; ADR 0009, 0026
- Beads: folio-4x5.1
- Uninstalling: https://docs.velopack.io/integrating/uninstalling
- Preserving files and settings: https://docs.velopack.io/integrating/preserved-files
- Hooks (timeouts): https://docs.velopack.io/integrating/hooks

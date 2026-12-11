# 0721. Associations and the PATH entry point into `current\`, Velopack's stable location

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Registry entries need an exe path that stays valid across updates. Velopack installs `<root>\current\Folio.exe` and a
root-level stub `<root>\Folio.exe`. Velopack's docs describe the stub as the stable path for shortcuts. Its source
(`src/bins/src/stub.rs` at tag 1.2.161, read 2026-12-11) shows the stub starts `Update.exe start -- <args>` with
`CREATE_NO_WINDOW`, re-quotes the arguments, does not wait and always returns 0. Velopack replaces `current\` in place on
an update (ADR 0706), so `<root>\current\Folio.exe` keeps the same path.

## Decision

- File associations and "Open with Folio" start `<root>\current\Folio.exe` directly (`InstallLayout.CurrentExePath`).
- The `folio` command lives in `<root>\current\bin\` (ADR 0722), which goes on PATH: it is replaced together with the app.
- The after-update hook (run by the new version) re-applies everything, so a future version that changes a value or the
  layout repairs the registry on its first start; with no change it writes nothing.

## Consequences

- No extra hop through Update.exe on every file opened from Explorer, arguments arrive exactly as Explorer passed them,
  and foreground rights go straight to Folio.
- During the few seconds an update swaps `current\`, opening a file from Explorer can fail; it works again after the swap.
  The updater runs only after Folio's exit flow (ADR 0703), so this is rare.
- A portable copy (same layout, unzipped anywhere) registers its own path when the user turns a toggle on; it has no
  uninstall, so the user must turn the toggles off before deleting the folder (RELEASING.md).

## Alternatives considered

- **The root stub:** stable, but goes through Update.exe, does not wait (useless for `--wait`), re-quotes arguments.
- **A copy of the exe outside `current\` maintained by the hooks:** needs its own update and cleanup logic (as ADR 0706
  noted for the preview handler).

## References

- SPEC 5.9; ADR 0009, 0700, 0703, 0706, 0720, 0722; Beads folio-4x5.2, folio-4x5.3
- https://docs.velopack.io/packaging/operating-systems/windows
- https://github.com/velopack/velopack/blob/1.2.161/src/bins/src/stub.rs

# 0706. The updater and the future preview handler

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

ADR 0009: Velopack's updater kills processes running from `current\` and then replaces the folder. The Explorer preview
handler for `.md` (folio-4x5.4, not built) is a COM shell extension that SPEC 5.9 wants out-of-process so it can never
crash Explorer. If its server process runs from `current\`, an update while a preview is shown kills it, and a COM
registration that points into the old folder must still be valid after the swap.

## Decision (constraints for folio-4x5.4)

- The preview handler's local server exe lives in `current\` and is registered (HKCU) by path
  `%LOCALAPPDATA%\FolioApp\current\<exe>`; the path stays the same across updates because Velopack replaces the folder
  in place. It is registered from the install and after-update hooks and removed in the uninstall hook (folio-4x5.2
  owns the hook plumbing).
- It runs as its own process (not in Explorer or prevhost), so being killed by the updater only blanks the preview pane;
  Explorer must survive. It holds no user data and no locks on documents (read-only, share-read-write-delete).
- folio-4x5.4 must test "update while previewing" in an approved install test: show a preview, apply an update, confirm
  Explorer keeps running and the next preview works with the new version.

## Consequences

- Nothing to build in folio-4x5.1. If the in-place path turns out to break COM activation during the swap window, the
  alternative is a tiny stable activator outside `current\` (written by the install hook), recorded in a new ADR.

## Alternatives considered

- **Server outside `current\` (copied by a hook):** survives updates but needs its own update and cleanup logic.

## References

- SPEC 5.9; ADR 0009, 0700, 0703; Beads folio-4x5.4, folio-4x5.2
- https://docs.velopack.io/integrating/hooks

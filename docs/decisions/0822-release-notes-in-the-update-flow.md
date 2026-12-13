# 0822. Release notes in the update flow

- **Status:** Accepted (revisit)
- **Date:** 2026-12-13
- **Task:** folio-bie
- **Builds on:** [ADR 0700](0700-velopack-in-the-shell-startup-and-hooks.md) (Velopack in the shell),
  [ADR 0702](0702-update-checks-user-initiated-opt-in-at-startup.md) (checks), [ADR 0703](0703-updates-applied-only-after-the-exit-flow.md)
  (apply after exit), [ADR 0800](0800-crash-handler-preserving-unsaved-buffers.md) (the window notice),
  [ADR 0733](0733-files-open-in-the-rendered-view-by-default.md) (Markdown opens rendered), [ADR 0180](0180-read-only-attribute-is-file-state.md) (read-only)

## Context

Owner feedback on 0.9.1: the update offered no changelog. Release notes already travel in every package
(`tools/packaging/Pack-Folio.ps1` passes `docs/release-notes/<version>.md` to `vpk --releaseNotes`), and Folio never showed
them. Wanted: the notes before installing, a link to the release, a one-time "What's new" after the update, and a way to
reopen it from Settings.

## Decision

**Where the notes come from.**

- *Before installing:* from Velopack's own update information, API of Velopack 1.2.161 (the XML docs of that package were
  read): `UpdateInfo.TargetFullRelease.NotesMarkdown` ("the release notes in markdown format, as passed to Velopack when
  packaging the release"). `UpdateInfo` has no list of all feed entries. It exposes the target, the base release and
  `DeltasToTarget` (the delta packages between the installed version and the target). So for an update that spans several
  versions (0.9.0 to 0.9.3) the notes of the in-between versions are available only when delta packages exist, via
  `DeltasToTarget[i].NotesMarkdown`. `ReleaseNotes.Select` shows the target's notes first, then those in-between versions
  newest first, and drops blanks, duplicates and versions outside the range. When there are no deltas (a full-package
  update), the target's notes and the release page link are what is shown; the page lists the rest. The mapping is
  `VelopackUpdateService.BuildOffer`, tested with real `UpdateInfo` and `VelopackAsset` objects.
- *After the update:* a copy of the running version's notes ships beside `Folio.exe` as `release-notes.md`.
  `Pack-Folio.ps1` copies the `-ReleaseNotes` file there before `vpk pack`, so the portable zip carries it too. The shipped
  copy was chosen over reading the installed package's notes because it needs no Velopack call (the notes of the *current*
  version are not part of `UpdateManager`'s API, only of `GetLocalPackages`' nupkg files, which Velopack may prune), works the
  same in any copy that has the file, and always matches the exact build. A build without the file (dev, test, a zip made
  without notes) has no notes: nothing is shown and no button is offered.

**Where it shows.**

- *Update offer* (startup check and "Check for updates now" use the same dialog): the message names the release page URL,
  and two choices are added: **Release Notes** (when the feed has notes) and **Release Page**. Release Page opens
  `https://github.com/bbuehne/Folio/releases/tag/v<version>` in the system browser through the existing `IExternalLauncher`
  and asks again. Release Notes opens the notes in a read-only tab and ends the question: a modal prompt would cover the tab.
  The tab's first line says "To install it, choose File > Check for Updates", and the next check offers the update again.
  Nothing is downloaded or applied by looking at notes.
- *After an update:* a one-time notice "What's new in Folio <version>" in the existing window notice under the menu (the
  `RecoveryNotice`, new kind `WhatsNew`, ADR 0800's rules: informational, non-modal, never takes keyboard focus, never blocks
  startup). Its button "View release notes" opens the tab; the X dismisses. It never replaces a crash or editor notice that
  is still showing.
- *Any time:* Settings > Updates and about > "What's new in this version" (only where the build has notes).

**Rendering.** The notes become a Markdown document, `release-notes-<version>.md` in `Cache\ReleaseNotes` (Folio's own
folder), written read-only (file attribute, ADR 0180), and opened as a normal tab. So Folio's own renderer, the normal
sanitizer, CSP and link handling apply (links go to the system browser, ADR 0232) and the bridge is used exactly as for any
Markdown document: nothing untrusted gets it. No new rendering path exists. The document is the notes, plus an italic lead
line (offer only), plus a "Release page" link; the release workflow's trailing `## Install` section (download and SmartScreen
help for people outside Folio) is cut. Notes are capped at 256 KiB. The file name part is reduced to `[A-Za-z0-9.-_]`.

**One-time logic.** `State\last-run-version.txt` holds the version of the last start (Folio's own bookkeeping, not a
setting, so the settings schema is untouched). At each start of a primary that is not a background `--wait` primary,
`WhatsNewPolicy.ShouldShow(last, running, notesBundled)` decides: show only when both parse as SemVer 2, running is newer than
last (build metadata ignored) and notes exist. A fresh install (no file; the Welcome covers that), the same version, a
downgrade, an unparsable version and any build without notes show nothing. The running version is then recorded whether or
not the notice showed, so it never repeats.

## Consequences

- Test, automation and dev runs use temp data dirs and have no bundled notes: no notice, no network, no prompt.
- The notice is skipped (and not repeated) when a crash notice is on screen at the same start; the notes stay one click away
  in Settings.
- The read-only notice of that tab is Folio's own (folio-9gq, fixed): `AppViewModel` marks tabs under `Cache\ReleaseNotes` (`ReleaseNotesFiles.IsReleaseNotesFile`, also on session restore) with `DocumentTabViewModel.AppOwnedReadOnlyMessage`; the lock is unchanged and ADR 0180's text still applies to every user file.
- A restored session may reopen the notes tab of the version it showed; the next "What's new" rewrites the file.
- A tab (not an in-dialog view) means the offer dialog cannot show rendered notes in place; that was chosen over a second
  rendering path.
- Unverified: that the real feed's delta entries carry `NotesMarkdown` (so in-between versions appear), and the whole flow
  against a real installed update. Both can only be checked at the next release.

## Revisit

If owners want the notes inside the offer dialog, or the decision after reading them without checking again, replace the
modal choice with a non-modal offer notice (the same banner) that holds Restart and Update, Install When Folio Closes and
Not Now.

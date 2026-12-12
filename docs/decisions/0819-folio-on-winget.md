# 0819. Folio on winget

- Status: Accepted (revisit); on hold until releases are signed (see Findings)
- Date: 2026-12-12
- Beads: folio-a5p
- Relates to: ADR 0704 (launch unsigned), ADR 0732 (Folio-Setup.exe), ADR 0818 (free signing), ADR 0731 (PATH is opt-in)

## Context

The owner wants Folio on winget (`microsoft/winget-pkgs`) as another way to get an unsigned release. Approved now: write the
manifest and test it on a GitHub-hosted Windows runner. Not approved: submitting to winget-pkgs (the owner does that).

## Decision

- A multi-file manifest, schema 1.10.0 (supported by winget 1.10 and newer; 1.28.0 is the newest, but the hosted runner has winget 1.11 and updating it in place failed, and an older schema also suits users with older winget clients), in
  `packaging/winget/manifests/b/bbuehne/Folio/0.9.0/`, laid out as winget-pkgs expects. Identifier `bbuehne.Folio`.
- Installer: `InstallerType: exe`, x64, `Scope: user`, the release's `Folio-Setup.exe`. `Silent: --silent` (no window, Folio
  not started), `SilentWithProgress: --yes`. `ExpectedReturnCodes`: 1602 cancelledByUser, 1603 contactSupport, 87
  invalidParameter (the codes in `SetupOptions`). Exit 0 is success by default; listing it in `InstallerSuccessCodes` is
  rejected by the schema.
- Add/Remove Programs: read from Velopack's source (`src/bins/src/windows/registry.rs`, master), not guessed. Velopack writes
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\<packId>`, so the key is `FolioApp`; `DisplayName` is the pack title
  `Folio`, `Publisher` the pack authors `Folio contributors`, `DisplayVersion` the short version (`0.9.0`),
  `QuietUninstallString` is `"...\FolioApp\Update.exe" --uninstall --silent`, which winget uses to uninstall. The manifest sets
  `ProductCode: FolioApp` and one `AppsAndFeaturesEntries` item with those values, so winget can match the install.
- `UpgradeBehavior: install`. Folio updates itself with Velopack, and running a newer `Folio-Setup.exe` over an existing install
  upgrades it in place, so winget does not need to uninstall first (`uninstallPrevious` would only add a risk). Not set:
  `RequireExplicitUpgrade` (see open question below).
- `MinimumOSVersion: 10.0.22000.0` (Windows 11 only, owner).
- No `Commands`: `folio` is on PATH only when the user opts in on the Welcome window or in Settings (ADR 0731), so a plain
  install does not provide it, and winget would promise a command that does not exist.
- No `ElevationRequirement`. `elevationProhibited` would fit a per-user install but makes winget refuse to run from an
  elevated shell, and the hosted runner (and many users' terminals) is elevated. Velopack's Setup installs per user either way.
- Locale file: publisher and name as the Uninstall entry shows them; license MIT with the LICENSE URL; release notes URL of the tag.
- `.github/workflows/winget-test.yml` (manual, `contents: read`, actions pinned to the same SHAs as ci.yml) validates, installs
  silently through `winget install --manifest`, asserts the files, Uninstall entry (version), Start menu shortcut and that
  Folio was not started, launches Folio for ten seconds with `FOLIO_DATA_DIR` and `FOLIO_NO_ACTIVATE=1`, uninstalls through
  winget and asserts the install folder, Uninstall entry and shortcut are gone. It fails if the runner's winget is older than 1.10.

## Consequences

- SmartScreen and Mark-of-the-Web are not proven by the test: a hosted runner is non-interactive and probably does not
  show SmartScreen, so the workflow records the runner's state and winget's logs but a green run does not show what a user sees.
  winget downloads the file itself and checks the hash; whether Windows then warns for the unsigned `Folio-Setup.exe` is unverified.
- The manifest is bound to one release file: each release needs a new folder and hash (`packaging/winget/README.md`).
- Open: whether `RequireExplicitUpgrade: true` is wanted (`winget upgrade --all` would skip Folio because it updates itself;
  without it winget offers each new version after it is published to winget-pkgs). Revisit after the first review.
- Not verified at the time of writing: the workflow itself has not been run (only linted with actionlint); only
  `winget validate` was run locally, never an install.

## Findings (2026-12-12)

winget 1.11 applies Mark of the Web (zone 3) to the installer it downloads. On a hosted runner the marked, unsigned
Folio-Setup.exe never started (20 minutes, most likely a SmartScreen prompt), while the same file without the mark
installed silently in about 10 s. So winget does not remove the SmartScreen warning for an unsigned installer, and an
unattended winget install (including winget-pkgs validation) would most likely hang. Submission is on hold until
releases are signed (ADR 0818, folio-uuf). Details: PROGRESS, "winget and SmartScreen: findings".

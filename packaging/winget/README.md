# winget manifest for Folio

This folder holds the [winget](https://learn.microsoft.com/windows/package-manager/) manifest for Folio, laid out the way
`microsoft/winget-pkgs` expects it: `manifests/b/bbuehne/Folio/<version>/` with three files
(`bbuehne.Folio.yaml`, `.installer.yaml`, `.locale.en-US.yaml`). Package identifier `bbuehne.Folio`, schema 1.28.0.
Decisions and open points: ADR 0819.

The manifest points at the `Folio-Setup.exe` of the GitHub release, so it can only be written after the release exists.
Nothing here is submitted anywhere; submitting is a manual step by the owner.

## Update it for a new release

1. Copy the newest version folder to `manifests/b/bbuehne/Folio/<new version>/` (the file names do not change). Set
   `PackageVersion` in all three files; `ManifestVersion` stays at the schema you validate against.
2. In the installer file: new `InstallerUrl` (`.../releases/download/v<new version>/Folio-Setup.exe`), new `DisplayVersion` in
   `AppsAndFeaturesEntries`, and the new `InstallerSha256`. Get the hash from the published file, not from a local build:
   ```powershell
   gh release download v<new version> -R bbuehne/Folio -p Folio-Setup.exe -D <empty scratch folder>
   (Get-FileHash <empty scratch folder>\Folio-Setup.exe -Algorithm SHA256).Hash
   ```
   (Only hash it. Do not run it on a machine whose Folio you care about.)
3. In the locale file: new `ReleaseNotesUrl`.
4. Check it: `winget validate <version folder>`.
5. Test an install: run the workflow "winget manifest test" (Actions tab, Run workflow, manifest path = the new folder).
   It validates, installs silently on a clean Windows runner, checks the install, starts Folio for ten seconds, uninstalls
   and checks the machine is clean. A hosted runner does not show what SmartScreen tells a real user.

## Submit it (owner, manual)

1. Fork `microsoft/winget-pkgs` on GitHub and clone your fork.
2. Copy `manifests/b/bbuehne/Folio/<version>/` from this folder into the same path in the fork.
3. Run `winget validate <that folder>`, then commit on a branch such as `bbuehne.Folio-<version>`.
4. Open a pull request to `microsoft/winget-pkgs`. The title is `New package: bbuehne.Folio version <version>` for the
   first one and `New version: bbuehne.Folio version <version>` afterwards. Fill in the PR checklist.
5. Their pipeline validates and test-installs it. Answer any review comment; unsigned installers are accepted but may
   trigger a longer review.

Later versions can also be proposed with `wingetcreate update bbuehne.Folio --version <v> --urls <url> --submit`
(Microsoft's tool), which writes the hash itself.

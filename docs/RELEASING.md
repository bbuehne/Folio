# Releasing Folio

How a Folio release is built, versioned, published and rolled back, and what users see. Decisions: ADR 0009, 0010,
0033, 0700 to 0706. Task: folio-4x5.1.

## 1. What a release is

Folio is packaged with [Velopack](https://velopack.io) 1.2.161 (library and `vpk` tool pinned to the same version).
`tools/packaging/Pack-Folio.ps1` produces, in `artifacts/releases/` (git-ignored):

| File | What it is |
|---|---|
| `FolioApp-win-Setup.exe` | The installer users download. Per-user, no administrator rights. Installs the WebView2 runtime first if it is missing. |
| `FolioApp-win-Portable.zip` | The same app as a folder that runs (and updates) from wherever it is unzipped. |
| `FolioApp-<version>-full.nupkg` | The full update package installed copies download. |
| `FolioApp-<version>-delta.nupkg` | Only when a previous release was in the folder: the difference, a much smaller download. |
| `releases.win.json`, `assets.win.json`, `RELEASES` | The feed index Velopack reads, the list of files to upload, and a legacy index. |

Identity (never change these; `ReleaseConfigurationTests` keeps them in step with the app):

- pack id `FolioApp`, so the install folder is `%LOCALAPPDATA%\FolioApp`, never `%LOCALAPPDATA%\Folio` where user data
  lives (ADR 0010);
- channel `win`;
- feed: the GitHub Releases of `https://github.com/bbuehne/Folio` (ADR 0033), read without a token.

The app is published self-contained for win-x64 (ADR 0701): the .NET runtime is inside the package.

Measured on a local package (2026-12-11, version `0.0.1-local.20261211051143`): Setup.exe 77,454,894 bytes, full
nupkg 69,940,782 bytes, portable zip 69,939,748 bytes; publish folder 157,363,744 bytes in 519 files (258 binaries that
a signed build would sign).

## 2. Building a package locally

Needs: the .NET SDK from `global.json`, Node.js 24 and pnpm (the web build runs inside the publish). No secrets, no
signing, nothing installed.

```powershell
pwsh tools/packaging/Pack-Folio.ps1                    # version 0.0.1-local.<UTC timestamp>
pwsh tools/packaging/Pack-Folio.ps1 -Version 1.0.0     # a specific version
```

The script restores `vpk` (`dotnet tool restore`), publishes to `artifacts/publish/win-x64/`, checks that `Folio.exe`,
`web\editor.html`, the runtime and `Velopack.dll` are there, runs `vpk pack`, and lists the files with their sizes. It
empties `artifacts/releases/` first unless `-KeepPrevious` is given (keep it when a previous release is in the folder
and you want a delta).

## 3. Versioning

- SemVer 2: `MAJOR.MINOR.PATCH` with an optional `-prerelease` (`1.1.0-beta.1`). At least `0.0.1` (Velopack rule).
- The version exists only as the release workflow's input; it is passed to the build (`-p:Version`), so
  `Folio --version`, the build id (ADR 0133) and the package agree. No version number is committed.
- CI packages are `0.0.1-ci.<run number>`, local ones `0.0.1-local.<timestamp>`; neither is ever uploaded.
- Updates only go forward: an installed copy takes a release only if its version is higher.

## 4. Publishing a release (owner)

Publishing is a public action; only the owner does it.

1. Make sure `main` is green in CI (its `package` job also proves the package builds).
2. Optional: write `docs/release-notes/<version>.md` (Markdown; shown in the release and stored in the package).
3. GitHub > Actions > **Release** > Run workflow, on `main`, enter the version (no leading `v`). Tick "prerelease" only
   for a test release: copies on the stable feed ignore pre-releases.
4. The workflow checks the version is new, builds, runs the Core, ViewModels and Architecture tests, downloads the
   previous release (for a delta), packs, keeps the files as a workflow artifact, and uploads a **draft** release
   `Folio <version>` with tag `v<version>`.
5. Review the draft on the Releases page (files present, sizes plausible, notes right). Optionally install the draft's
   Setup.exe in Windows Sandbox or a VM (section 8).
6. Press **Publish release**. From now on installed copies that check for updates see it.

The workflow never pushes commits or tags; GitHub creates the tag when the draft is published.

## 5. What users see

**Install.** They download `FolioApp-win-Setup.exe` from the release. The build is unsigned (ADR 0704): Windows
SmartScreen shows "Windows protected your PC"; they choose "More info" > "Run anyway". Some managed machines block
unsigned installers entirely. Setup installs WebView2 if needed (Windows 11 already has it), installs to
`%LOCALAPPDATA%\FolioApp`, adds a Start menu shortcut "Folio" (no desktop shortcut) and starts Folio.

**Updates.** Folio contacts GitHub only when asked:

- File > **Check for Updates...** (also in the command palette).
- Settings > "Check for updates when Folio starts" (on by default, owner decision q14, ADR 0702).

When an update exists, a dialog offers **Restart and Update**, **Install When Folio Closes** and **Not Now**. Nothing is
downloaded before the user picks one. Restart and Update closes Folio exactly like File > Exit: open files and unsaved
changes are kept by hot exit and come back after the restart; tabs that hot exit cannot keep are asked about first,
and Cancel keeps Folio running (the update then installs when Folio is next closed). Folio never restarts on its own and
never applies an update when it is started (ADR 0703).

Checks never happen in copies that were not installed (dev builds), with `--data-dir`/`FOLIO_DATA_DIR`, with
`--automation`, or when `FOLIO_DISABLE_UPDATES=1` is set.

**Uninstall.** Windows Settings > Apps > Installed apps > Folio > Uninstall. This removes `%LOCALAPPDATA%\FolioApp`
(the program) and Folio's cache `%LOCALAPPDATA%\Folio\Cache` (WebView2 data). It keeps the user's data so a reinstall
picks up where they left off (ADR 0010):

- `%APPDATA%\Folio\` (settings, preview stylesheet)
- `%LOCALAPPDATA%\Folio\State\` (session, recent files), `HotExit\` (unsaved changes), `Logs\`, `Crash\`

To remove everything, delete those two `Folio` folders by hand after uninstalling.

## 6. Rolling back

Velopack does not downgrade installed copies by default, and deleting a release does not undo it on machines that
already updated. To roll back a bad release `1.4.0`:

1. Edit the bad release on GitHub and mark it as a pre-release (or delete it), so copies that have not updated yet stop
   seeing it. Copies on 1.4.0 stay on 1.4.0.
2. Fix forward: release `1.4.1` built from the last good commit (or with the fix). Every copy, including those on
   1.4.0, updates to it.
3. If a release can corrupt data, say so in the release notes of 1.4.1 and in the README.

A copy that cannot start any more can be repaired by downloading the Setup.exe of a good release and running it
(user data is outside the install folder).

## 7. Code signing

Releases are unsigned (ADR 0704). `Pack-Folio.ps1` already passes `-SignParams "<signtool params>"` or
`-AzureTrustedSignFile <metadata.json>` to `vpk pack`, which then signs every binary and Setup.exe. Turning it on in the
release workflow needs the owner to obtain a certificate or Azure Trusted Signing account and add its credentials as
repository secrets; no workflow change beyond passing that parameter.

## 8. Testing an install (needs the owner)

Installing touches `%LOCALAPPDATA%\FolioApp`, an HKCU uninstall entry and the Start menu, so agents do not do it on
the owner's machine (folio-4x5.8). Recommended: Windows Sandbox or a throwaway VM, which is discarded afterwards.

1. Build: `pwsh tools/packaging/Pack-Folio.ps1 -Version 0.0.1` (and a second time with `-Version 0.0.2
   -KeepPrevious -OutputDir <other folder>` for an update test).
2. In the sandbox: run `FolioApp-win-Setup.exe`. Expect the SmartScreen prompt, then Folio starting. Check
   `%LOCALAPPDATA%\FolioApp\current\Folio.exe`, the Start menu entry, and that `%LOCALAPPDATA%\Folio` holds only data.
3. Check for Updates with nothing newer published: "up to date" (needs network to github.com).
4. Update test: needs a newer *published* release on the feed (drafts are invisible to the app). Use a published
   pre-release on a test fork, or publish the real next release; there is no local feed override in the app (by design:
   a configurable feed is an attack surface).
5. With a dirty untitled tab: Restart and Update. Expect the update window, Folio restarting on the new version
   (`Folio --version`), and the dirty tab restored by hot exit.
6. Uninstall from Settings > Apps. Expect `%LOCALAPPDATA%\FolioApp` and `%LOCALAPPDATA%\Folio\Cache` gone, everything
   else in `%LOCALAPPDATA%\Folio` and `%APPDATA%\Folio` unchanged, and the uninstall log line in
   `%LOCALAPPDATA%\Folio\Logs` ("Uninstall: cache folder ... deleted").

`Setup.exe --installto <folder>` changes only the program folder; it was not checked whether it still writes the HKCU
uninstall entry and the shortcut, so it is not a substitute for a sandbox.

## 9. Where to look when something goes wrong

- Folio's log (`%LOCALAPPDATA%\Folio\Logs`), category `Folio.Updates`: availability at startup, the feed, every check,
  the user's choice, and the hand-over to the updater.
- Velopack keeps its own log for installed copies (location chosen by Velopack; not documented here because it was not
  observed in an install yet).

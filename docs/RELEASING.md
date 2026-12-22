# Releasing Folio

How a Folio release is built, versioned, published and rolled back, and what users see. Decisions: ADR 0009, 0010,
0033, 0700 to 0706, 0720 to 0724, 0731, 0732. Tasks: folio-4x5.1, folio-4x5.2 (file associations), folio-4x5.3 (`folio` on
PATH), folio-4x5.12 (first-run Welcome, opt-in PATH), folio-4x5.13 (confirm screen before install).

## 1. What a release is

Folio is packaged with [Velopack](https://velopack.io) 1.2.161 (library and `vpk` tool pinned to the same version).
`tools/packaging/Pack-Folio.ps1` produces, in `artifacts/releases/` (git-ignored):

| File | What it is |
|---|---|
| `Folio-Setup.exe` | The installer users download (ADR 0732). It shows what will happen and asks **Install** or **Cancel**; only after Install does it run Velopack's one-click Setup, which is embedded in it. Per-user, no administrator rights. Installs the WebView2 runtime first if it is missing. |
| `FolioApp-win-Portable.zip` | The same app as a folder that runs (and updates) from wherever it is unzipped. |
| `FolioApp-<version>-full.nupkg` | The full update package installed copies download. |
| `FolioApp-<version>-delta.nupkg` | Only when a previous release was in the folder: the difference, a much smaller download. |
| `releases.win.json`, `assets.win.json`, `RELEASES` | The feed index Velopack reads, the list of files to upload, and a legacy index. |

Velopack's own `FolioApp-win-Setup.exe` is not released on its own (it installs without asking): the script moves it to
`artifacts/velopack-setup/`, embeds it in `Folio-Setup.exe`, and lists `Folio-Setup.exe` as the installer in
`assets.win.json`, which is the list `vpk upload` sends. The update feed (`releases.win.json`, the nupkg packages) is
unchanged.

Identity (never change these; `ReleaseConfigurationTests` keeps them in step with the app):

- pack id `FolioApp`, so the install folder is `%LOCALAPPDATA%\FolioApp`, never `%LOCALAPPDATA%\Folio` where user data
  lives (ADR 0010);
- channel `win`;
- feed: the GitHub Releases of `https://github.com/bbuehne/Folio` (ADR 0033), read without a token.

The app is published self-contained for win-x64 (ADR 0701): the .NET runtime is inside the package. The package also holds
`current\bin\folio.exe`, the `folio` command (ADR 0722): a NativeAOT launcher, alone in its folder, that Folio puts on
the user's PATH when the user asks for it (Welcome or Settings; off by default, ADR 0731).

Measured on a local package (2026-12-11, version `0.0.1-local.20261211051143`): Setup.exe 77,454,894 bytes, full
nupkg 69,940,782 bytes, portable zip 69,939,748 bytes; publish folder 157,363,744 bytes in 519 files (258 binaries that
a signed build would sign). With the confirm screen (2026-12-11, version `0.0.4-local`): `Folio-Setup.exe` 81,010,688
bytes, holding Velopack's Setup of 79,072,360 bytes (the bootstrapper itself adds about 1.9 MB).

## 2. Building a package locally

Needs: the .NET SDK from `global.json`, Node.js 24 and pnpm (the web build runs inside the publish), Visual Studio 2022 or
later (or the Build Tools) with the C++ x64 tools (the NativeAOT linker for `folio.exe`), and git (the launcher tests use
it). No secrets, no signing, nothing installed.

```powershell
pwsh tools/packaging/Pack-Folio.ps1                    # version 0.0.1-local.<UTC timestamp>
pwsh tools/packaging/Pack-Folio.ps1 -Version 1.0.0     # a specific version
```

The script restores `vpk` (`dotnet tool restore`), publishes to `artifacts/publish/win-x64/`, publishes the `folio`
launcher NativeAOT to `bin\folio.exe`; both the app and the launcher ship the patched .NET runtime in `$RuntimeVersion` (10.0.16, GHSA-p3jp-9v83-76w9; the script refuses a runtime older than 10.0.14), ADR 0722, folio-4x5.10,
checks that `Folio.exe`, `web\editor.html`, the runtime, `Velopack.dll` and `bin\folio.exe` (alone in `bin\`) are there,
runs `tests/Folio.Cli.Tests` against that `folio.exe` (including a real `git commit` using it as the editor; skip with
`-SkipLauncherTests`), runs `vpk pack`, then builds `Folio-Setup.exe` (NativeAOT, Velopack's Setup embedded with its
SHA-256), signs it if signing is configured, swaps it in as the installer in `assets.win.json`, runs
`Folio-Setup.exe --dry-run` (shows and installs nothing; checks the confirm text, the dialog's icon and comctl32 v6, and
that the embedded Setup extracts, verifies and is deleted again), and lists the files with their sizes. It
empties `artifacts/releases/` first unless `-KeepPrevious` is given (keep it when a previous release is in the folder
and you want a delta).

## 3. Versioning

**Which number comes next** follows from the headings in [CHANGELOG.md](../CHANGELOG.md) since the latest published release:

| The changelog lists | Raise | Example |
|---|---|---|
| Only Fixed, Changed or Security | the last number | 0.9.17 to 0.9.18 |
| Anything Added, Removed or Deprecated | the middle number | 0.9.17 to 0.10.0 |
| (from 1.0.0 on) anything Removed | the first number | 1.4.2 to 2.0.0 |

1.0.0 itself is the owner's decision: Folio is then no longer a beta. After 0.9 comes 0.10.

`node tools/release/next-version.mjs --previous <latest release>` says which number it is and why. The release workflow runs the
same check and stops at another number; its input `version-reason` accepts another, higher one and shows the reason in the log.
The check trusts the headings: something new that a person can see or use belongs under **Added**, not under Changed.

Before 0.10.0 this was not checked, and several 0.9.x releases that added something raised only the last number.

- SemVer 2: `MAJOR.MINOR.PATCH` with an optional `-prerelease` (`1.1.0-beta.1`). At least `0.0.1` (Velopack rule).
- The version exists only as the release workflow's input; it is passed to the build (`-p:Version`), so
  `Folio --version`, the build id (ADR 0133) and the package agree. No version number is committed.
- CI packages are `0.0.1-ci.<run number>`, local ones `0.0.1-local.<timestamp>`; neither is ever uploaded.
- Updates only go forward: an installed copy takes a release only if its version is higher.

## 4. Publishing a release (owner)

Publishing is a public action; only the owner does it.

1. Make sure `main` is green in CI (its `package` job also proves the package builds).
2. Move the entries under `[Unreleased]` in CHANGELOG.md to a section `[<version>] - <date>`, with the version that section 3
   gives.
   Optional: write `docs/release-notes/<version>.md` (Markdown; shown in the release and stored in the package). Once
   releases are signed through SignPath, the notes must end with the "Code signing policy" link and the SignPath
   attribution line ([CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md)).
3. GitHub > Actions > **Release** > Run workflow, on `main`, enter the version (no leading `v`). Tick "prerelease" only
   for a test release: copies on the stable feed ignore pre-releases.
4. The workflow checks that the version is new and fits the changelog (section 3), builds, runs the Core, ViewModels and Architecture tests, downloads the
   previous release (for a delta), packs, keeps the files as a workflow artifact, and uploads a **draft** release
   `Folio <version>` with tag `v<version>`.
5. Review the draft on the Releases page (files present, sizes plausible, notes right). Optionally install the draft's
   Setup.exe in Windows Sandbox or a VM (section 8).
6. Press **Publish release**. From now on installed copies that check for updates see it.

The workflow never pushes commits or tags; GitHub creates the tag when the draft is published.

The release title is `Folio <version> <title-suffix>`; the suffix input defaults to `beta`. Set the title there, not by
editing the draft afterwards: for 0.9.1 a rename through the API (`PATCH` with the name only) dropped the draft's tag, and
publishing created a placeholder `untagged-…` tag instead of `v0.9.1` (fixed by setting `tag_name` again; folio-b7b). If a
draft must be edited, use the web page or `gh release edit`, and check afterwards that the tag is still `v<version>`.

## 5. What users see

**Install.** They download `Folio-Setup.exe` from the release. The build is unsigned (ADR 0704): Windows
SmartScreen shows "Windows protected your PC"; they choose "More info" > "Run anyway". Some managed machines block
unsigned installers entirely. A small window "Install Folio `<version>`?" then says what will happen (for this user
only, no administrator rights; the install folder; Start menu; WebView2 if missing; nothing else changes until Folio's
first start, where PATH and file types are chosen; updates from GitHub Releases, can be turned off; uninstall from
Windows Settings > Apps) and offers **Install** and **Cancel**. Cancel (or Esc, or closing the window) installs and
writes nothing. Install runs Velopack's Setup from a private temporary folder, which is deleted afterwards: it installs
WebView2 if needed (Windows 11 already has it), installs to `%LOCALAPPDATA%\FolioApp`, adds a Start menu shortcut "Folio"
(no desktop shortcut) and starts Folio.

**Scripted installs.** `Folio-Setup.exe --yes` installs without the question (Velopack's progress window still shows);
`--silent` (also `-s`, `/S`) shows nothing and does not start Folio; `--installto <folder>` and `--log <file>` are passed
to Velopack's Setup; `--dry-run` installs nothing and prints what it would do; `--help` lists everything. Exit code:
Velopack Setup's own (0 = installed), 1602 = cancelled, 1603 = the embedded installer is missing or damaged or could not
be started, 87 = invalid arguments.

**First run: the Welcome** (ADR 0731, owner decision q15). The Folio that Setup starts opens a "Welcome to Folio" window over
its main window: where Folio was installed, the Start menu shortcut, where updates come from (with the "Check for updates when
Folio starts" box), and three boxes, all unticked on a fresh install: "Add the folio command to my PATH", "Use Folio for
Markdown files", "Use Folio for HTML files". Nothing is changed until **Done**; **Not now** (or closing it) changes nothing. The
window says these can be changed later in File > Settings; File > Welcome to Folio opens it again. It opens by itself only on
that first start after Setup.

**The `folio` command.** Off by default. When the user ticks "Add the folio command to my PATH" (Welcome or Settings >
Command line), Folio adds `%LOCALAPPDATA%\FolioApp\current\bin` to the user's PATH (HKCU only; other PATH entries are left
exactly as they were); unticking removes it. An install made before this setting existed had the entry added by Setup: an
update keeps it and ticks the setting (ADR 0724 amendment). Terminals opened afterwards know `folio`: `folio notes.md`, `folio --wait file`,
`folio mcp`. As git's editor: `git config --global core.editor "folio --wait"`; the commit finishes when the message tab is
closed. Terminals that were already open keep their old PATH until restarted.

**File associations.** Nothing changes at install: the Welcome's boxes and Settings > File associations are off by default. Ticking "Markdown files"
or "HTML files" (in an installed Folio) adds Folio to Explorer's **Open with** list for `.md`/`.markdown` or `.html`/`.htm`
and an **Open with Folio** command to their right-click menu (Windows 11: under "Show more options"). Folio never makes
itself the default app; Windows protects that choice. To open these files with Folio on double-click: right-click a file >
Open with > Choose another app > Folio > Always (or Windows Settings > Apps > Default apps). Unticking removes Folio's
entries again. A portable copy registers its own folder when ticked; untick before deleting a portable folder.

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
(the program), Folio's cache `%LOCALAPPDATA%\Folio\Cache` (WebView2 data), Folio's file-association and "Open with Folio"
entries under `HKCU\Software\Classes`, and Folio's entry in the user's PATH if it was added (only that entry), whatever
the settings say. If Folio had been chosen as a
default app, Windows asks again which app to use for those files. It keeps the user's data so a reinstall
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

A copy that cannot start any more can be repaired by downloading the `Folio-Setup.exe` of a good release and running it
(user data is outside the install folder).

## 7. Code signing

Releases are unsigned (ADR 0704). `Pack-Folio.ps1` already passes `-SignParams "<signtool params>"` or
`-AzureTrustedSignFile <metadata.json>` to `vpk pack`, which then signs every binary and Velopack's Setup.exe; the script signs `Folio-Setup.exe` with the same parameters and
vpk's bundled signtool.exe (ADR 0732; not tried yet, no certificate exists). Turning it on in the
release workflow needs the owner to obtain a certificate or Azure Trusted Signing account and add its credentials as
repository secrets; no workflow change beyond passing that parameter.

## 8. Testing an install (needs the owner)

Installing touches `%LOCALAPPDATA%\FolioApp`, an HKCU uninstall entry and the Start menu, so agents do not do it on
the owner's machine (folio-4x5.8). Recommended: Windows Sandbox or a throwaway VM, which is discarded afterwards.

1. Build: `pwsh tools/packaging/Pack-Folio.ps1 -Version 0.0.1` (and a second time with `-Version 0.0.2
   -KeepPrevious -OutputDir <other folder>` for an update test).
2. In the sandbox: run `Folio-Setup.exe`. Expect the SmartScreen prompt, the confirm screen (section 8.2), then after
   Install Folio starting. Check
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

### 8.1 Manual checks for the Welcome, file associations and `folio` on PATH (folio-4x5.2, folio-4x5.3, folio-4x5.12)

These need the real registry, Explorer and a fresh terminal, which agents never touch on the owner's machine (ADR 0723).
Do them in the same sandbox. Before installing, export the starting state for comparison:
`reg export HKCU\Software\Classes before-classes.reg` and `reg query HKCU\Environment /v Path > before-path.txt`.

1. After install, before touching the Welcome: Folio's main window with the "Welcome to Folio" window over it, in front
   (note whether it came to the front by itself or flashed in the taskbar: ADR 0731 expects it in front, unverified). It
   shows `%LOCALAPPDATA%\FolioApp`, the "Folio" Start menu shortcut, the GitHub Releases address, "Check for updates when
   Folio starts" ticked and the three other boxes unticked. Now `reg query HKCU\Environment /v Path` equals
   `before-path.txt`, and `reg export HKCU\Software\Classes mid-classes.reg` has no `Folio.` entries: Setup changed nothing
   yet. The log (`%LOCALAPPDATA%\Folio\Logs`) has "Velopack first run True; Welcome available True, shown at start True" and
   "Install hook: ... PATH setting migration: EntryAbsent ... PATH NotPresent".
1a. Press **Not now**. Expect nothing written (`%APPDATA%\Folio\settings.json` absent or unchanged). Close and start Folio
   from the Start menu: no Welcome (only the first run opens it). File > Welcome to Folio opens it again.
1b. Tick "Add the folio command to my PATH", press **Done**. Within a second `reg query HKCU\Environment /v Path` ends with
   `...\FolioApp\current\bin`, every earlier entry unchanged (type still REG_EXPAND_SZ); settings.json has
   `"shell": { "folioOnPath": true }`; Settings > Command line shows it ticked.
2. Open a **new** cmd and a new PowerShell: `where folio` finds only `...\current\bin\folio.exe`; `folio --version` prints
   the version (in cmd it may appear after the next prompt: Folio is a GUI program, ADR 0070); `folio notes.md` opens it.
3. git editor: `git config --global core.editor "folio --wait"`, then `git commit` in a test repo (from cmd and from Git
   Bash). Expect the message tab, the commit to complete when the tab is closed, Folio to keep running; and Ctrl+C in the
   terminal while waiting: "stopped waiting", exit 6, the tab stays open.
4. Settings > File associations: tick Markdown. Expect (within a second) right-click on a `.md` file to show "Open with
   Folio" (Windows 11: Show more options) with Folio's icon, and Open with to list Folio. Double-click still opens the
   previous default. Choose Folio via Open with > Choose another app > Always: double-click now opens Folio. Repeat for HTML.
5. Untick both. Expect the "Open with Folio" entries gone; `reg query HKCU\Software\Classes\Folio.Markdown` fails; other
   apps' entries under `.md\OpenWithProgids` are still there.
6. Tick Markdown again, then update to a newer version (section 8 step 5). Expect associations and PATH still in place and
   pointing at `current\` (the log has "Update hook: ... PATH setting migration: KeySet ... associations changed False ...
   PATH AlreadyPresent"), and no Welcome after the update's restart.
6a. Migration from a version that added PATH unconditionally (built before folio-4x5.12): install that version, check PATH has
   the entry and settings.json has no `shell` key, update to this one. Expect the entry kept, settings.json gaining
   `"shell": { "folioOnPath": true }` (log: "PATH setting migration: Migrated"), and Settings > Command line ticked. Untick it:
   the entry goes.
7. Uninstall. Then `reg export HKCU\Software\Classes after-classes.reg` and compare with `before-classes.reg` (expect no
   difference except entries Windows itself added, such as `UserChoice`-related keys under `...\Explorer\FileExts`, which
   are outside `Software\Classes`); the PATH value equals `before-path.txt`; `where folio` in a new terminal finds nothing.

`Setup.exe --installto <folder>` changes only the program folder; it was not checked whether it still writes the HKCU
uninstall entry and the shortcut, so it is not a substitute for a sandbox.

### 8.2 Manual checks for the confirm screen (folio-4x5.13)

Agents never show the screen or run the install path on the owner's machine (it would install Folio there); only
`--help` and `--dry-run` run in tests and in `Pack-Folio.ps1`. In the sandbox:

1. Before anything: `Folio-Setup.exe --dry-run > dry.txt` prints the screen text, "Dialog: task dialog and Folio icon
   available.", the Setup size with "SHA-256 verified", and "Temporary folder removed."; exit code 0.
2. Double-click `Folio-Setup.exe`. Expect the window "Folio `<version>` Setup" with Folio's icon (in the window and the
   title bar), the question "Install Folio `<version>`?", the text in section 5 with the real install folder, and the
   buttons **Install** (default) and **Cancel**. Read it at 100 % and 200 % display scaling.
3. Press **Cancel** (then again with Esc, and with the close box). Expect nothing installed: no `%LOCALAPPDATA%\FolioApp`,
   no Start menu entry, no `%TEMP%\Folio-Setup-*` folder; `echo %ERRORLEVEL%` after `start /wait Folio-Setup.exe` is 1602.
4. Run it again and press **Install**. Expect Velopack's splash, then Folio starting; afterwards no `%TEMP%\Folio-Setup-*`
   folder is left and `start /wait` returns 0.
5. Uninstall, then `start /wait Folio-Setup.exe --silent`: no window at all, Folio installed and not started, exit 0.
6. `Folio-Setup.exe --silent --installto C:\FolioTest` installs there (see the note above about `--installto`).

### 8.3 Manual checks for "Make Folio the default" (folio-4x5.14, ADR 0735)

This is the only way to verify the real flow: agents never open Windows Settings, never write the default-app registry and
never click in Windows' own UI on the owner's profile. It can be done on the owner's real profile (Folio changes nothing
there that the user does not click), or in the sandbox. Note first which app opens `.md` and `.html` now (on the owner's
machine `.md` already opened with Folio on 2026-12-11, so to see the offer pick another app first, see step 2).

1. Update to (or install) this version with Settings > File associations > Markdown ticked. Expect within a second
   `reg query HKCU\Software\RegisteredApplications /v Folio` to give `Software\Folio\Capabilities`, and
   `reg query HKCU\Software\Folio\Capabilities /s` to show `ApplicationName` Folio, `ApplicationDescription`,
   `ApplicationIcon` and `FileAssociations` with `.md` and `.markdown` = `Folio.Markdown` (the log, category
   `Folio.Integration`, has "associations changed True" once, after the update). Nothing under
   `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.md\UserChoice` changed (compare
   `reg query ...\FileExts\.md\UserChoice` before and after).
2. Windows Settings > Apps > Default apps: Folio is listed (note whether it shows Folio's icon and the description). If `.md`
   already opens with Folio, choose another app for `.md` there now (to see the offer).
3. Restart Folio. Expect, under the menu, "Make Folio the default for Markdown files?" with Open Default apps, Not now and
   Don't ask again, not focused (typing still goes to the document). The log has "Default app offer: True".
4. Press **Open Default apps**. Expect Windows Settings to open on Folio's own page (Windows 11 21H2/22H2 with the 2023-04
   update, 23H2 and later; note your build with `winver`). On an older build it may open the general Default apps page: note
   which. The bar now says "Choose Folio in Windows Settings" with Check again.
5. In Settings set `.md` (and `.markdown`) to Folio, then click back into Folio. Expect the bar to say "Folio now opens
   Markdown files." and Settings > File associations to say "Windows opens .md and .markdown files with Folio." Double-click a
   `.md` file in Explorer: Folio opens it.
6. Close the bar (X). Restart Folio: no bar (`.md` opens with Folio). Set `.md` back to another app in Windows, restart: the bar
   comes back once; press **Not now**: gone until the next start. Restart, press **Don't ask again**: settings.json gets
   `"askToMakeDefault": false`, no bar on later starts; Settings > File associations still has Make Folio the default app...,
   and the check box "Offer to make Folio the default for Markdown files" is unticked.
7. Tick HTML and use Settings > **Make Folio the default app...** for `.html`/`.htm`; Check again updates the HTML line.
8. Untick both types: `HKCU\Software\RegisteredApplications\Folio` and `HKCU\Software\Folio` are gone, other apps' values
   under `RegisteredApplications` untouched, Folio no longer listed in Default apps. (A `UserChoice` that still names
   `Folio.Markdown` makes Windows ask which app to use: expected, ADR 0720.) Uninstall removes the same entries.

### 8.4 Manual checks for the Explorer preview pane (folio-4x5.4, ADR 0736)

Agents never register the handler on the owner's profile, never open Explorer's preview pane and never restart Explorer.
The real Explorer path is therefore unverified until these steps are done. The tests drive the same exe through COM from a
test window instead. Do the steps in the sandbox, or on the real profile: the setting writes only per-user keys and
removes them exactly.

Before you start:

- Export the starting state: `reg export HKCU\Software\Classes before-classes.reg` and
  `reg query HKCU\Software\Microsoft\Windows\CurrentVersion\PreviewHandlers > before-ph.txt` (that key may not exist).
- Note which app previews `.md` today. PowerToys, for example, registers its own Markdown preview. Folio leaves another
  app's per-user handler in place.

1. **Enable.** Install or update to this version. Open Settings > File Explorer and tick "Preview Markdown files in File
   Explorer's preview pane". Within a second you should see:
   - `reg query "HKCU\Software\Classes\CLSID\{7AC1DBD7-76AA-48FB-9CFD-C90B0A6ED294}" /s` shows `DisplayName` "Folio
     Markdown preview" and `LocalServer32` = `"...\FolioApp\current\Folio.PreviewHandler.exe"`.
   - `reg query "HKCU\Software\Classes\.md\ShellEx\{8895B1C6-B41F-4C1C-A562-0D564250836F}"` gives that CLSID (also for
     `.markdown`).
   - The log, category `Folio.Integration`, has "explorer preview" with the registered extensions. If an extension is
     listed under "left to another handler", another app's handler is registered there; note which app.
2. **Preview.** Open File Explorer on a folder of Markdown files, for example a copy of the repo's `fixtures\markdown`.
   Turn on the preview pane (Alt+P) and select `kitchen-sink.md`. Expect the rendered document in Folio's style within a
   few seconds: headings, table, code highlighting, math, task lists. Then check:
   - Select `mermaid.md` and `vega-lite.md`: the diagrams draw.
   - Select `relative-links-images.md`: the local image shows if Explorer passed a path. If it does not show, Explorer used
     a stream; that is expected, so note which.
   - Remote images never load.
   - Clicking a link does nothing.
   - `Folio.PreviewHandler.exe` shows in Task Manager while the pane is open, and is gone about a minute after you leave
     Markdown files.
   - Explorer stays responsive throughout: scroll the file list, rename a file, and press Alt+P twice.

   **If nothing shows**, or Explorer says the preview is unavailable:
   - Check whether `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler\Logs\preview-handler-*.log` exists. If it does
     not, Explorer never started the server.
     - The handler writes only there and to `...\PreviewHandler\WebView2`. Explorer starts it at Low integrity, and a Low
       process cannot write `%LOCALAPPDATA%` (folio-4x5.18; 0.0.8 still tried `%LOCALAPPDATA%\Folio\Logs` and failed).
     - The first log line gives the integrity level the server runs at. Expect `integrity Low` from Explorer.
   - If the pane shows a plain message instead of the document, it now says what failed, for example "could not start
     WebView2 (error 0x...)", and names that log folder. Send the message and the log.
   - Note the Windows build (`winver`) and what else is registered for `.md` (`reg query HKCR\.md /s`).
   - Report it. This is the case ADR 0736's fallback (a prevhost shim) exists for.
3. **Light and dark (follows Windows, not Folio; ADR 0736 amendment 2).** Switch Windows to dark (Settings >
   Personalization > Colors > Choose your mode, or the "app mode" setting under Custom) and select another Markdown file:
   the preview is dark. Back to light, then select another file: light. A preview already showing changes only when you
   select a file again.
   - Folio's own theme does not affect the preview: set Folio's Settings > Theme to Dark with Windows in light mode and
     select another file. The preview stays light, while Folio's own window is dark. Then Folio Light with Windows dark:
     the preview is dark.
   - With a high contrast theme on, the preview uses Folio's high contrast colours.
4. **Large file and other inputs.**
   - Generate a file over the limit: `node tools/largefile/generate-large.mjs` (see `tools/largefile/README.md`) makes large
     files, or copy any Markdown file over 5 MB. Select it: a short notice ("larger than the preview limit of 5 MB. Open it in Folio to see it."), quickly, with no
     freeze. Lower Settings > Large files to 1 MB and select a 2 MB file: the notice again.
   - A `.md` file that is really binary (rename a `.png`) shows "does not look like text".
   - A file held open by another program, for example `Get-Content -Wait` in PowerShell, still previews.
   - None of these files is changed: compare `Get-FileHash` before and after.
5. **Explorer stays stable.**
   - Select Markdown files quickly one after another for half a minute.
   - With a preview showing, end `Folio.PreviewHandler.exe` in Task Manager: the pane goes blank, Explorer keeps running,
     and selecting another `.md` file previews again.
   - With a preview showing, update Folio (section 8 step 5): Explorer keeps running and the next preview works.
   - No Explorer restart or crash at any point. If there is one, note the time and look in Event Viewer > Windows Logs >
     Application.
6. **Turn it off.** Untick the setting. Within a second the CLSID key and both `ShellEx\{8895...}` keys are gone, other
   values under `.md` are unchanged, and the preview pane shows "No preview available" for `.md` (or the other app's
   preview).
   - About a minute later, once `Folio.PreviewHandler.exe` has exited, the next settings change or the next start of
     Folio removes `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler` (the log says "Explorer preview is off; its
     folder ... was removed", or "kept while a preview handler process still runs").
7. **Uninstall removes it.** Tick it again, then uninstall Folio. Then:
   - `reg export HKCU\Software\Classes after-classes.reg` matches `before-classes.reg` for everything Folio wrote: no
     `{7AC1DBD7-...}` CLSID and no `ShellEx\{8895...}` value naming it.
   - The `PreviewHandlers` value is gone, and the key itself if Folio created it.
   - No `Folio.PreviewHandler.exe` is running.
   - `%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler` is gone, and `LocalLow\Folio` too if nothing else was in it.
     A 0.0.8 leftover, `%LOCALAPPDATA%\Folio\Cache\WebView2\ExplorerPreview`, goes with the cache. If a preview was open
     during the uninstall, note whether the folder or a running `Folio.PreviewHandler.exe` was left behind (unverified).
     The uninstall log line "preview handler folder ... deleted / not deleted" in `%LOCALAPPDATA%\Folio\Logs` says which.

## 9. Where to look when something goes wrong

- Folio's log (`%LOCALAPPDATA%\Folio\Logs`), category `Folio.Updates`: availability at startup, the feed, every check,
  the user's choice, and the hand-over to the updater.
- Velopack keeps its own log for installed copies (location chosen by Velopack; not documented here because it was not
  observed in an install yet).

# 0732. Pre-install confirm screen: `Folio-Setup.exe`, a NativeAOT bootstrapper with Velopack's Setup inside

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Owner decision q15 (2026-12-11): Velopack's one-click Setup installed Folio with no word about what it would do. Keep the
one-click, per-user install, but show a short confirm screen first: what will happen, Install or Cancel; Velopack's Setup
runs only after Install. PATH and file associations are chosen in the app on first start (separate work), so the screen
says that nothing else changes now.

Velopack 1.2.161 has no hook or option that shows a page before installing (`Setup.exe --help`: `--silent`, `--verbose`,
`--log`, `--installto`; Context7, Velopack docs). The screen runs before anything is installed, so it cannot need the .NET
runtime. `vpk upload github` uploads exactly the files listed in `assets.<channel>.json`; the update feed
`releases.<channel>.json` lists only the nupkg packages (Velopack source at tag 1.2.161: `GitReleaseUploadCommandRunner`,
`BuildAssets`).

## Decision

- **New project `src/Folio.Setup`** (assembly `Folio-Setup`, no Folio references, an architecture test checks this),
  published NativeAOT for win-x64 by `Pack-Folio.ps1` like the `folio` launcher (ADR 0722), with the same patched
  runtime pin. GUI subsystem; manifest: `asInvoker`, Common Controls 6, per-monitor v2 DPI; `ApplicationIcon` is
  `Folio.ico` (icon group 32512 in the exe).
- **Screen:** a Win32 task dialog (`TaskDialogIndirect`, `LibraryImport`, structures as in CommCtrl.h of the Windows SDK
  10.0.26100: packed to 1 byte, 160 bytes on x64; a test checks size and offsets). Title "Folio `<version>` Setup",
  question "Install Folio `<version>`?", a custom **Install** button (default) and the system **Cancel** button (also Esc
  and the close box). Text in `ConfirmScreen.For`: for you only, no administrator rights; copies Folio to the real
  install folder (`%LOCALAPPDATA%\FolioApp`, or `--installto`); Start menu; WebView2 Runtime if missing; starts Folio;
  nothing else changes now, PATH and Markdown/HTML files are chosen when Folio first starts; updates from GitHub Releases,
  asked before installing, can be turned off in Settings; uninstall from Windows Settings > Apps > Installed apps.
  Folio's icon is the main icon and the title bar icon.
- **Payload:** Velopack's `FolioApp-win-Setup.exe` is a managed resource of `Folio-Setup.exe`
  (`-p:FolioSetupPayload=<path>`); MSBuild's `GetFileHash` records its SHA-256 in an assembly attribute. On Install it is
  written to a new folder `%TEMP%\Folio-Setup-<random>\FolioApp-win-Setup.exe`, closed, reopened read-only with a share
  mode that refuses writers, rename and delete (reopening fails if anyone else got a write handle), hashed through that
  handle, run with `CreateProcessW`, waited for, and the folder is deleted (retried for about 5 s; if it still fails the
  path is reported on stderr). Nothing is written before Install.
- **Switches and exit codes** (`Folio-Setup.exe --help`): `--yes`/`-y` (no screen; Velopack's progress window still
  shows), `--silent`/`-s`/`/S` (no screen, Velopack `--silent`: no window, Folio not started), `--installto DIR`,
  `--log FILE` (passed to Velopack's Setup), `--dry-run` (shows and installs nothing: prints the screen text, checks the
  task dialog export and icon, extracts and verifies the payload, prints the Setup command, deletes it). Exit code: Setup's
  own, passed through; 1602 Cancel; 1603 payload missing or damaged, cannot write, cannot start, dialog failed; 87 bad
  arguments. Errors also show an error dialog unless the run is unattended (`--yes`, `--silent`, `--dry-run`).
- **Packaging:** after `vpk pack`, `Pack-Folio.ps1` moves Velopack's Setup to `artifacts\velopack-setup\` (not
  released), publishes `Folio-Setup.exe` with it embedded into the release folder, signs it when signing is configured,
  changes the one `Installer` entry of `assets.win.json` to `Folio-Setup.exe`, and runs `Folio-Setup.exe --dry-run`,
  failing the pack unless the version, the dialog check, the payload size and hash, and the cleanup are all reported. The
  release workflow and the CI package job check that `Folio-Setup.exe` is offered and Velopack's Setup is not.
  `releases.win.json`, the nupkg packages and `RELEASES` are unchanged, so updates work as before.
- **Signing (ADR 0704):** the same `-SignParams` or `-AzureTrustedSignFile` that vpk uses sign `Folio-Setup.exe` too, with
  vpk's bundled `signtool.exe` and, for Azure, the same parameters and dlib vpk uses. The embedded Setup is signed by vpk
  before it is embedded.

## Consequences

- One more download step for the user (the screen), and two progress stages (screen, then Velopack's splash).
- The release offers `Folio-Setup.exe` (about 1 MB larger than Velopack's Setup); the portable zip is still offered.
- The SHA-256 check detects a damaged payload or a changed temp copy; it is not an authenticity check (the hash travels in
  the same file). Authenticity comes from code signing, which is still off (ADR 0704). Unsigned, SmartScreen now warns
  about `Folio-Setup.exe`; Velopack's Setup runs as a child and is not downloaded, so it gets no Mark of the Web.
- Not verified: the dialog as shown (agents never show it on the owner's machine), Install running the real Setup,
  `--silent` and `--installto` end to end, cleanup after a real install, and both signing paths (no certificate). These
  are manual checks in Windows Sandbox (RELEASING.md section 8).
- Velopack's Setup may change its options or output names in a later version; the pack fails loudly (asset check,
  dry run) rather than releasing the wrong file.

## Alternatives considered

- **Velopack's Setup alone, with a notice on the release page:** what the owner rejected (q15).
- **MSI (`vpk --msi`) with its own UI:** a different install technology with per-machine options; more change than asked.
- **Appending the payload after the PE (overlay) instead of a resource:** no rebuild per release, but a signature appended
  by signtool would sit after the payload and the reader would have to parse the certificate table; a resource is simpler.
- **A WPF or WinForms window:** needs the .NET runtime before install, or a self-contained ~70 MB bootstrapper.
- **Showing the screen from the app's first run:** too late; the owner wants the question before anything is installed.
- **Releasing both installers:** a no-questions path would remain one click away.

## References

- SPEC 5.9, 7 (M7); ADR 0009, 0010, 0700, 0701, 0704, 0705, 0722, 0730; Beads folio-4x5.13; owner decision q15
- https://learn.microsoft.com/windows/win32/api/commctrl/nf-commctrl-taskdialogindirect
- https://docs.velopack.io/reference/cli (Setup.exe options)

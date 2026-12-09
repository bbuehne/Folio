# 0009. Installer and updates: Velopack

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 2 says "Velopack unless you find a concrete blocker; record the decision
either way as an ADR." Checked on 2026-12-09:

- **License:** MIT (GitHub repo and NuGet license expression). Allowed by the
  SPEC 2 license rule.
- **Maintenance:** latest stable 1.2.161 (2026-09-29); prerelease 1.3.x on
  2026-10-17; repo pushed 2026-12-07. Active.
- **.NET 10:** the `Velopack` 1.2.161 NuGet package has a `net10.0` target
  (also net8.0, net9.0, netstandard2.0, net472).
- **WPF:** documented. Call `VelopackApp.Build().Run()` first in `Main`; the
  docs recommend a custom `[STAThread] Main` (App.xaml as `Page`,
  `StartupObject` set) to avoid WPF overhead while hooks run.
- **Packaging:** `vpk pack --packId ... --packVersion ... --packDir ... --mainExe ...`
  after `dotnet publish`; `vpk` is a .NET tool whose version should match the
  NuGet package.
- **Install model:** `Setup.exe` installs per user to `%LocalAppData%\{packId}`
  with `current\` replaced on update and a stable stub exe at the root.
  Uninstall deletes the whole `%LocalAppData%\{packId}` folder (ADR 0010).
- **Hooks:** `OnAfterInstallFastCallback` (30 s), `OnBeforeUpdateFastCallback`
  and `OnAfterUpdateFastCallback` (15 s), `OnBeforeUninstallFastCallback`
  (30 s); no UI, cannot cancel. `OnFirstRun`/`OnRestarted` via env vars.
- **Signing:** "very recommended (but not required)"; SPEC M7 allows a
  documented unsigned build.

No concrete blocker found.

## Decision

Use Velopack for the M7 installer and updates. Pin the `Velopack` NuGet package
and the `vpk` tool to the same exact version when folio-4x5.* adds them.

## Consequences

- Per-user install, no elevation; fits SPEC 5.9 (per-user associations).
- The Windows packaging page does not mention file associations or shell
  extensions. Folio registers its HKCU associations, "Open with" entry and the
  preview handler itself, from the install/update hooks or settings, and
  removes them in the uninstall hook (within the 30 s limit).
- The updater tries to kill processes running from `current\`. The
  out-of-process preview handler (M7) runs from there and may be hosted for
  Explorer; folio-4x5.* must test update while a preview is open.
- Update feed hosting for a private repo is open (ADR 0002).

## Alternatives considered

The points below are general knowledge and were not re-checked against
current docs for this ADR; they did not decide it (SPEC 2 already prefers
Velopack absent a blocker).

- **MSIX:** per-user and clean, but packaged-app restrictions (virtualized
  AppData, file-type registration through the manifest) complicate the
  data layout and shell integration; needs signing to install.
- **WiX/MSI or Inno Setup:** no built-in delta updates; more custom code.
- **Squirrel.Windows / Clowd.Squirrel:** Velopack's predecessors, no longer the
  maintained path.

## References

- SPEC 2, 5.9, 7 (M7)
- ARCHITECTURE 8; ADR 0002, 0010
- Beads: folio-4x5 (M7 epic)
- Velopack repo (MIT, releases): https://github.com/velopack/velopack
- NuGet package 1.2.161 (targets, license): https://www.nuget.org/packages/Velopack
- C# getting started: https://docs.velopack.io/getting-started/csharp
- Windows packaging: https://docs.velopack.io/packaging/operating-systems/windows
- Hooks: https://docs.velopack.io/integrating/hooks
- Uninstalling: https://docs.velopack.io/integrating/uninstalling

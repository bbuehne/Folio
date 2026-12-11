# 0700. Velopack lives in the shell; Run() first in Main, only for installs and hooks

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

ADR 0009 chose Velopack; folio-4x5.1 adds it. Facts (Velopack 1.2.161, checked 2026-12-11 with Context7 and the
package's own XML docs): `VelopackApp.Build()...Run()` must be the first code in `Main`; for a hook argument
(`--veloapp-install`, `-updated`, `-obsolete`, `-uninstall`) it runs the hook and exits inside `Run()`. `vpk pack`
inspects the exe and warns when `Run()` is not in the entry point. `SetAutoApplyOnStartup` is on by default.
The net10.0 build of the package has no dependencies.

Measured here: a non-installed exe that calls `VelopackApp.Build().Run()` creates `%LOCALAPPDATA%\velopack\velopack.log`
("Failed to initialize WindowsVelopackLocator"). Every test and Folio.Snap run starts `bin\...\Folio.exe`, so calling
`Run()` unconditionally would write outside the test's data folder on every run. A probe with the gated pattern below
created nothing (the probe's own log folder from the first, ungated run was deleted).

## Decision

- The `Velopack` package is referenced only by `Folio.App.Wpf`. Core holds the rules as plain code
  (`Folio.Core.Updates`: `UpdateFeed`, `UpdatePolicy`, `InstallLayout`, `UninstallCleanup`), ViewModels the
  `IUpdateService` seam and `UpdateCoordinator`. `Folio.Architecture.Tests` denies `Velopack*` in Core and ViewModels.
- `Program.Main` starts with `if (VelopackStartup.ShouldRun(args)) VelopackStartup.Configure(VelopackApp.Build(), args).Run();`
  before the command line parser, logging, the single-instance election, WPF and WebView2. `ShouldRun` is true for an exe
  in `<root>\current\` next to `<root>\Update.exe` (Setup install or portable zip) and for any `--veloapp-*` argument
  (so hooks and vpk's check always run); false for dev and test builds, which never touch Velopack.
- `SetAutoApplyOnStartup(false)` (ADR 0703). Hooks: only `OnBeforeUninstallFastCallback`, which deletes
  `%LOCALAPPDATA%\Folio\Cache` within 10 s and never throws (ADR 0010). No hook opens a window.
- The Velopack Rust binaries in every package (Setup.exe, Update.exe, stub) are governed by the velopack repo's
  cargo-deny allowlist at tag 1.2.161 (MIT, Apache-2.0, BSD, ISC, Unicode-3.0, Zlib, MPL-2.0, 0BSD, Unlicense,
  CDLA-Permissive-2.0): treated as "similarly permissive" (SPEC 2). Crates were not audited one by one.

## Consequences

- Dev and test runs behave exactly as before; nothing is written outside their data folder by Velopack.
- folio-4x5.2 (associations, "Open with") and 4x5.3 (PATH) add their install/update/uninstall work to
  `VelopackStartup.Configure` (30 s / 15 s limits, no UI).
- Not verified: the hooks inside a real install (needs an install; see RELEASING.md "Testing an install").

## Alternatives considered

- **Unconditional `Run()`:** writes `%LOCALAPPDATA%\velopack` on every test run.
- **`Run()` inside a helper method:** worked, but vpk warns it is not in the entry point; moved into `Main`.
- **Velopack behind a Core abstraction:** Core would need Velopack types or a wrapper of its whole API for nothing.

## References

- SPEC 2, 3, 5.9, 7 (M7); ADR 0009, 0010, 0029, 0070; Beads folio-4x5.1
- https://docs.velopack.io/integrating/overview , https://docs.velopack.io/integrating/hooks
- https://github.com/velopack/velopack/blob/1.2.161/deny.toml

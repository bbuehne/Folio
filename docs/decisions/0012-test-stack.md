# 0012. Test stack: xUnit v3 on MTP, Vitest, Playwright, FlaUI

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 2 fixes the frameworks: xUnit for .NET, Vitest for the web layer,
Playwright (against the web bundle in a browser) for render snapshots, FlaUI for
WPF UI automation. SPEC 8.1 makes all four suites a gate for every milestone.
What the spec leaves open is versions and runner wiring; those were set in M0
(folio-53h.2, folio-53h.3) and are recorded here.

## Decision

- **.NET: xUnit v3 on Microsoft.Testing.Platform (MTP) v2.**
  - Package `xunit.v3.mtp-v2` 4.0.4 (Apache-2.0), pinned in
    `Directory.Packages.props`. xUnit 4.x supports only MTP v2.
  - `global.json` has `"test": { "runner": "Microsoft.Testing.Platform" }`, the
    .NET 10 SDK switch that makes `dotnet test` use MTP (ADR 0004).
  - `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk` are not referenced;
    xUnit's docs say they are only needed for VSTest mode.
  - Test projects are `OutputType=Exe`. Command: `dotnet test --solution Folio.slnx`
    (`.slnx` is the .NET 10 default solution format).
  - MTP fails a test module that discovers zero tests (exit code 8). An empty
    test project is therefore not kept around: `Folio.ViewModels.Tests` was
    removed until M1 adds ViewModels code (folio-72m.7). We do **not** pass
    `--ignore-exit-code 8`, which would also hide a project whose tests silently
    stopped being discovered.
- **Web units: Vitest** 5.1.2 (MIT), `node` environment for the Markdown module
  (ADR 0030), `happy-dom` where a DOM is needed.
- **Render snapshots: Playwright** (`@playwright/test` 1.65.2, Apache-2.0),
  Chromium, against the built bundle with a `TestTransport` host (ARCHITECTURE 10).
- **Shell smoke tests: FlaUI** (`FlaUI.Core`/`FlaUI.UIA3` 5.0.0, MIT) in
  `tests/Folio.UiTests` (`net10.0-windows`); the app is launched as a process
  with `--data-dir <temp>`.
- **Architecture tests** are plain xUnit (ADR 0029).

## Consequences

- One `dotnet test` command covers Core, architecture and UI tests; the web
  suites run through `pnpm` scripts (`test`, `test:e2e`).
- Each new .NET test project must contain at least one real test before it is
  added to the solution.
- Not verified on CI yet: FlaUI needs an interactive desktop; if
  `windows-latest` runners do not provide one, FlaUI runs locally at gates and
  the gap is recorded in its own ADR (EXECUTION_PLAN 7).
- Not verified: whether the .NET 10 SDK aggregates zero-test results across
  modules. Microsoft's docs say the whole-run zero-test verdict needs the .NET 11
  SDK, so on SDK 10 a single empty module fails the run.

## Amendment 2026-12-23: the shared libraries are tested on a Mac too (folio-kgc.11)

CI has a job of its own, `macos` on `macos-latest`, that builds and runs `Folio.Core.Tests` (with the real Tectonic tests),
`Folio.ViewModels.Tests` and `Folio.Architecture.Tests`. The Windows job is unchanged and does not wait for it. The programs for
Windows, their tests and the web suites are not run there.

- A test that needs Windows is skipped elsewhere with `Assert.SkipUnless` and a reason; everything else has to pass on both.
- A test of a write that fails uses `HeldFile`: a Mac replaces a file whoever has it open, so there the folder refuses instead.
- First runs on GitHub's runner: 51535793679 and 51603608540, green, about 3 minutes.

## Alternatives considered

- **xUnit v3 on VSTest:** works, but needs the two extra packages and the
  older runner; MTP is the direction for .NET 10.
- **MSTest/NUnit, Jest, Cypress, WinAppDriver:** ruled out by SPEC 2.

## References

- SPEC 2, 8.1; ARCHITECTURE 10; EXECUTION_PLAN 7; ADR 0004, 0029, 0030
- Beads: folio-53h.2, folio-53h.3, folio-72m.7, folio-72m.13, folio-7aq.18
- xUnit v3 on MTP (mtp-v2 package, optional VSTest packages, global.json runner):
  https://xunit.net/docs/getting-started/v3/microsoft-testing-platform
- MTP exit codes (8 = zero tests; `--ignore-exit-code`; .NET 11 whole-run verdict):
  https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-troubleshooting
- global.json `test.runner`: https://learn.microsoft.com/en-us/dotnet/core/tools/global-json
- xUnit (Apache-2.0): https://github.com/xunit/xunit
- Vitest: https://vitest.dev/ ; Playwright: https://playwright.dev/ ;
  FlaUI (MIT): https://github.com/FlaUI/FlaUI

# 0029. Layering is enforced by target frameworks and a reflection test

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 3.1 and 3.2: Core has no WPF references; anything a WinUI 3 port would
rewrite stays in `Folio.App.Wpf`. These rules must be checked automatically,
not by review. ARCHITECTURE first proposed three checks: target frameworks, a
reflection test, and a graphify path query at every gate.

In M0 the graphify check was tried and dropped: `graphify path "Folio.Core"
"System.Windows"` reported an ambiguous source match, and the graph has no
`System.Windows` node at all, so "no path found" proves nothing.

## Decision

1. **Compile time:** `Folio.Core` and `Folio.ViewModels` target `net10.0`
   (not `net10.0-windows`), so WPF types do not resolve there.
2. **Architecture test** (`tests/Folio.Architecture.Tests`, xUnit, plain
   reflection, no third-party architecture library). It loads each Folio
   assembly **by path from `bin/`** and checks `GetReferencedAssemblies()`:
   - `Folio.Core` references no `Folio.*` assembly and nothing from the deny
     list (`PresentationFramework`, `PresentationCore`, `WindowsBase`,
     `System.Xaml`, `Microsoft.Web.WebView2.*`, `Microsoft.WindowsAppSDK*`).
   - `Folio.ViewModels` references only `Folio.Core` among Folio assemblies,
     nothing from the deny list (rule activates when the project exists, M1).
   - `Folio.PreviewHandler` (M7) does not reference `Folio.App.Wpf` or
     `Folio.ViewModels`.
   Loading by path means a violation shows up as a failing test, not as a
   build error that might be "fixed" by dropping a project reference.
   The orchestrator verified in M0 that the test fails on an injected WPF
   reference.
3. **graphify is not a gate.** `graphify path` remains a manual aid for
   structure questions. Graph scope is controlled by `.graphifyignore`.

## Consequences

- Two independent checks, both deterministic and run by `dotnet test`.
- The reflection test sees only direct assembly references; a transitive WPF
  dependency through a NuGet package referenced by Core would be caught only if
  that package's assembly is itself on the deny list. Reviewers check new Core
  packages.

## Alternatives considered

- **NetArchTest / ArchUnitNET:** more expressive rules, but a third-party
  dependency for a few simple checks.
- **graphify path gate:** cannot prove absence (above).

## References

- SPEC 3.1, 3.2, 8.1
- ARCHITECTURE 1.2, section 11 item 17; EXECUTION_PLAN 2
- Beads: folio-53h.2, folio-53h.12 (M0 gate)
- `Assembly.GetReferencedAssemblies`: https://learn.microsoft.com/en-us/dotnet/api/system.reflection.assembly.getreferencedassemblies

# 0004. Pin the .NET SDK with global.json (10.0.405 since 2026-12-20, latestPatch, no prerelease)

> **Amendment 2026-12-20 (owner decision): the pin moves to 10.0.405**, the newest .NET 10 SDK (feature band 4xx, released
> 2026-12-08). 10.0.302 was chosen only because it was the SDK on the machine that built M0, not for a reason. Every band
> builds the same .NET 10 runtime; the bands differ in tooling (compiler, analyzers, Apple and Android workloads). The macOS
> spike (ADR 0850) found that Apple builds need the 4xx band: workload set 10.405.1 is the one for Xcode 27.2, while the newest
> 3xx workloads need Xcode 26.6. One SDK for the whole repo keeps Core and ViewModels built the same way on every platform.
> `rollForward` stays `latestPatch` (now: the highest installed 10.0.4xx >= 10.0.405); CI installs it through
> `actions/setup-dotnet` from `global.json` as before. The rest of this ADR is the original decision, with 302/3xx read as
> 405/4xx. Releases from 0.9.13 on are built with it.

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 2 fixes .NET 10 and asks for pinned versions; SPEC 8.1 requires a
zero-warning build with warnings as errors. A different SDK can bring different
analyzers and compiler warnings, so local builds and CI (`windows-latest`) must
use the same SDK feature band. The machine that built M0 has SDK 10.0.302
(`dotnet --version`, recorded when folio-53h.1 closed).

## Decision

`global.json`:

```json
{
  "sdk": { "version": "10.0.302", "rollForward": "latestPatch", "allowPrerelease": false },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

- `latestPatch` uses the highest installed patch in the 10.0.3xx feature band
  that is >= 10.0.302, and fails if there is none. It never moves to 10.0.4xx
  or 11.x.
- `allowPrerelease: false` because outside Visual Studio the default is `true`.
- The `test` section selects Microsoft.Testing.Platform for `dotnet test`
  (.NET 10 SDK feature); see ADR 0012.

## Consequences

- Security patches in the same band are picked up without editing the file.
- A machine or runner without any 10.0.3xx SDK fails fast with a clear error;
  CI must install the SDK from `global.json` (for example
  `actions/setup-dotnet` with `global-json-file`) rather than rely on whatever
  the image has.
- Moving to a new feature band (10.0.4xx) is a deliberate edit, done together
  with fixing any new analyzer warnings (see ADR 0005).
- Not verified: whether analyzer rule sets can change between patch releases
  within a band. If a patch update breaks the zero-warning build, switch to
  `"rollForward": "disable"` and bump the patch by hand.

## Alternatives considered

- **`disable` (exact match):** most reproducible, but every machine and runner
  must have exactly 10.0.302 installed, and it blocks security patches.
- **`latestFeature`/`latestMajor`:** lets new feature bands (and with them new
  analyzers and warnings) in silently.
- **No global.json:** highest installed SDK, including previews.

## References

- SPEC 2, 8.1
- Beads: folio-53h.1 (close note: "dotnet --version 10.0.302"), folio-53h.2
- global.json reference (rollForward table, allowPrerelease default, `test.runner`):
  https://learn.microsoft.com/en-us/dotnet/core/tools/global-json

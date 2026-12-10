# 0133. One build id, stamped into Folio.exe and the editor bundle

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.22. Implements ARCHITECTURE 6.3.

## Decision

**How the id is computed**

`src/Folio.App.Wpf/build/FolioBuildId.targets` computes `FolioBuildId` once per build:

- `$(Version)+<first 12 hex of git HEAD>`, for example `1.0.0+208285f07603`;
- `$(Version)+local` when git is not available;
- `-p:FolioBuildId=...` overrides it, for release packaging.

**Where it goes**

- Into the assembly, as `AssemblyMetadata("FolioBuildId")`. `BuildInfo.Id` reads it, and it is the default for `EditorWebViewOptions.BuildId`, the hello reply and the page URL.
- Into the Vite build, as the `FOLIO_BUILD_ID` environment variable. `vite.config.ts` uses `define` to set `__FOLIO_BUILD_ID__`, and `buildInfo.ts` exports it as `PAGE_BUILD_ID`.
- Into `obj/folio-build-id.txt`. The file is an input of the incremental web build, so a new commit rebuilds the bundle (about 1 s).
- Into `dist/folio-build-id.txt`. Vite writes the id it stamped there. Before each build, MSBuild compares that file with `FolioBuildId` and rebuilds the bundle when they differ. So a `dist` built by hand (`pnpm run build` or `ci`, id `dev`) is never shipped beside a stamped Folio.exe.

**Other web builds**

Standalone web builds, Vitest and Playwright use `dev`.

## Consequences

- If the page's id differs from the host's, a stale `web\` folder is the cause. The bridge logs it as a warning (ADR 0090).
- `TabEditorTests` asserts that the stamped id is not `dev`, that it is in the page URL, and that no mismatch was reported.

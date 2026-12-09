# 0011. pnpm as the package manager for Folio.Web

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 2 fixes TypeScript and Vite for the web layer and requires pinned
versions, but does not name a package manager; ARCHITECTURE 1 chose pnpm.
So this is an agent judgment call, not a spec requirement. Facts checked
2026-12-09:

- pnpm is MIT licensed; current version 12.28.0 (npm registry).
- pnpm links only a project's direct dependencies into the root
  `node_modules`; everything else sits under `node_modules/.pnpm`, so code can
  import only what it declares.
- Packages live once in a content-addressable store and are hard-linked or
  cloned into projects.
- On Windows the pnpm docs currently recommend installing pnpm via npm
  (`npm install -g pnpm@...`) because Windows Defender may block the standalone
  executable.

## Decision

- Use pnpm with a committed `src/Folio.Web/pnpm-lock.yaml`. The pnpm version
  is pinned in `package.json` (`"packageManager": "pnpm@12.18.0"`, set by
  folio-53h.3); CI installs the same version.
- CI runs `pnpm install --frozen-lockfile`.
- Exact dependency versions in `package.json` (no `^`/`~`), per SPEC 2;
  `src/Folio.Web/.npmrc` has `save-exact=true` so `pnpm add` keeps it that way.

## Consequences

- Undeclared ("phantom") imports fail at build time instead of working by
  accident. This also backs the Markdown-module import rules (ADR 0030).
- Every developer machine and CI runner needs pnpm; folio-53h.3 and the CI task
  document the install step.
- Not verified here: the exact GitHub Actions setup (for example
  `pnpm/action-setup` or `npm install -g pnpm@<pin>`) and store caching; the CI
  task picks and documents one.

## Alternatives considered

- **npm:** always available with Node, but flat `node_modules` allows phantom
  dependencies. Acceptable fallback if pnpm causes CI trouble.
- **Yarn:** no advantage for a single small package here.

## References

- SPEC 2
- ARCHITECTURE 1 (project map)
- Beads: folio-53h.3 (web scaffold), M0 CI task
- pnpm motivation (store, non-flat node_modules): https://pnpm.io/motivation
- pnpm installation (Windows note): https://pnpm.io/installation
- Version and license: `npm view pnpm version license` (2026-12-09)

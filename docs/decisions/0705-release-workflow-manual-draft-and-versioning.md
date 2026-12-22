# 0705. Releases: manual workflow, draft first, SemVer from the workflow input

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Publishing a GitHub release is public and reaches every installed copy that checks for updates; the owner must approve
it. `vpk upload github` creates a draft unless `--publish`; installed copies only see published releases. `vpk download
github` fetches the latest release so `vpk pack` can build a delta. Velopack versions are SemVer 2 and must be at
least 0.0.1. The repo had no app version (`$(Version)` defaulted to 1.0.0).

## Decision

- `.github/workflows/release.yml` runs only on `workflow_dispatch` (inputs: `version`, `prerelease`), in a `release`
  environment (the owner can add required reviewers), with the workflow's own `GITHUB_TOKEN` (contents: write). It
  refuses a malformed version or one that is already tagged or released, builds and runs Core, ViewModels and
  Architecture tests, downloads the previous release for deltas, runs `Pack-Folio.ps1`, keeps the files as a workflow
  artifact and uploads a **draft** release `Folio <version>`, tag `v<version>` at the workflow's commit. The owner
  publishes the draft by hand.
- *(2026-12-22, folio-9qg)* The base of the delta is the release GitHub marks as latest (`tools/packaging/Get-PreviousRelease.ps1`).
  `vpk download github` with the workflow's token also sees drafts, so 0.9.16's delta was built from the 0.9.15 draft. A delta that does
  not match what is installed makes Velopack download the full package: a larger download, not a failed update.
- *(2026-12-22, folio-dum, owner decision)* The version follows from the changelog: Added, Removed or Deprecated raise the middle
  number, Changed, Fixed or Security the last one; from 1.0.0 on Removed raises the first. 1.0.0 itself is the owner's word.
  `tools/release/next-version.mjs` works it out and the workflow refuses another number before it builds, unless the input
  `version-reason` says why. An agent skill or a written rule alone was not enough: the changelog named SemVer all along and the last
  number was raised regardless.
- `ci.yml` gains a `package` job (pushes to main and manual runs, after the tests): version `0.0.1-ci.<run>`, artifact
  only, no release, no `contents: write`.
- The version comes only from the workflow input (`-p:Version=` in the publish); no version is stored in the repo.
  Local packages default to `0.0.1-local.<UTC timestamp>`.
- Release notes: `docs/release-notes/<version>.md` if present.

## Consequences

- Two human steps (run the workflow, publish the draft) before users get an update. Rollback is "publish a higher
  version" (RELEASING.md); deleting a release does not downgrade installed copies.
- `ReleaseConfigurationTests` fail if the workflow gains another trigger or `--publish`, or if pack id, channel, feed or
  the Velopack/vpk versions drift apart.
- Not run: the release workflow itself (it would create a public draft); the CI package job runs on the next push.

## Alternatives considered

- **Release on tag push:** a pushed tag would publish without the draft review.
- **Version in Directory.Build.props:** a commit per release for one number; the input is enough while releases are rare.

## References

- SPEC 7 (M7), 9.6; ADR 0033, 0700, 0704; Beads folio-4x5.1
- `vpk upload github -H`, `vpk download github -H`, `vpk pack -H` (vpk 1.2.161, read 2026-12-11)

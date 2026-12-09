# 0002. Repository: GitHub bbuehne/Folio, private, MIT license

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

M0 needs a remote for CI (GitHub Actions on `windows-latest`) and for the
milestone tags and pushes required by SPEC 7. The repository owner, visibility
and license had to be chosen by the owner; the agent queued the question as
`q1` on 2026-12-09.

## Decision

The owner answered `q1` on 2026-12-09:

- Host: GitHub, repository **bbuehne/Folio**.
- Visibility: **private**.
- License: **MIT** (`LICENSE` at the repo root, copyright "2026 bbuehne").
- Default branch `main`; one tag per milestone (`m1`, `m2`, ...).

SPEC section 10 records the same decision.

## Consequences

- Third-party dependencies must stay compatible with shipping an MIT app; the
  license rule in SPEC 2 (permissive only, no GPL/AGPL in the shipped app)
  applies, tracked in `THIRD_PARTY_NOTICES.md`.
- A private repo means GitHub Actions minutes come from the owner's account
  quota. CI on Windows runners costs more minutes than Linux; keep the
  workflow lean (caching, no redundant matrix).
- Private repos cannot be fetched anonymously, so release artifacts for
  Velopack updates need a separate decision in M7 (folio-4x5.*): for example a
  public release feed or an authenticated source. Not decided here.

## Alternatives considered

None: this was the owner's call.

## References

- SPEC 7, 10
- Owner answer to queued question q1, 2026-12-09
- Beads: folio-53h.1 (LICENSE), folio-53h.5
- MIT license text: https://choosealicense.com/licenses/mit/

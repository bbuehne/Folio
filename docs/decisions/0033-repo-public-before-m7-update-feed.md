# 0033. Make bbuehne/Folio public before M7; Velopack updates from its GitHub Releases

- **Status:** Accepted
- **Date:** 2026-12-09

## Context
ADR 0002 made the repository private. Velopack (ADR 0009) needs an update feed the installed app can read without credentials; a private repo's releases cannot be read without a token embedded in the app, which is unsafe. Owner question q3 offered: a public releases-only repo, another static host, no auto-update in v1, or making the main repo public.

## Decision
Owner answer to q3 (2026-12-09): make `bbuehne/Folio` public before M7. The Velopack update feed will be the repo's own GitHub Releases. This amends ADR 0002 (visibility only; MIT license unchanged).

## Consequences
- Before the visibility change, the full git history is audited for secrets and personal data (Beads task under M7, runs first in M7). The visibility change itself is done only after the owner confirms in chat at that time, since it publishes content.
- Everything committed is effectively future-public: no credentials, tokens, private emails or personal paths in commits, fixtures, logs or screenshots. Commits already use the GitHub noreply email.
- No separate releases repo or hosting account is needed.

## Alternatives considered
Public releases-only repo; another static host; no auto-update in v1 (all offered in q3, not chosen).

## References
SPEC 5.9, 7 (M7), 10; ADR 0002, 0009, 0010; Beads folio-4x5.1.

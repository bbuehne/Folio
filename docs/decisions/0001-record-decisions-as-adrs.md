# 0001. Record decisions as ADRs in docs/decisions

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

Folio is built mostly unattended. The agent's context can be compacted or
restarted at any time, so decisions must live in the repository (SPEC 9.2).
When something is ambiguous the agent must not stop to ask; it picks the option
most consistent with the spec and records it as an ADR with status
"Accepted (revisit)" so the owner can review it later (SPEC 9.3).

## Decision

- One Markdown file per decision in `docs/decisions/`, named
  `NNNN-kebab-title.md`, using `0000-adr-template.md`.
- Sections: Title, Status, Date, Context, Decision, Consequences,
  Alternatives considered, References.
- Status values:
  - **Accepted**: the owner made the decision, or SPEC.md fixes it.
  - **Accepted (revisit)**: an agent's judgment call; the owner reviews it.
  - **Proposed**: deliberately deferred to a named Beads task.
  - **Superseded by NNNN**: replaced; the old file stays, only its status changes.
- `README.md` in this folder keeps an index table (number, title, status, date)
  and a map from ARCHITECTURE.md section 11 items to ADR numbers.
- Every library or tool fact in an ADR cites the documentation it was checked
  against. Anything not verified is labelled as such.
- When an implementation task changes a decision, it updates ARCHITECTURE.md
  and writes a new ADR in the same commit.

## Consequences

- An agent resuming from the repo alone can find why things are the way they
  are by reading this folder's index.
- The owner can review all judgment calls by filtering the index for
  "Accepted (revisit)".
- Small cost per decision: one short file and one index row.

## Alternatives considered

- **Decisions only inside ARCHITECTURE.md:** hard to review one at a time and
  no per-decision status or history.
- **Decisions only in Beads issues:** Beads tracks work, not rationale; closed
  issues are not a good place to look up "why".

## References

- SPEC 9.2, 9.3, 7 (M0 requires `docs/decisions/`)
- ARCHITECTURE.md header and section 11
- Beads: folio-53h.5

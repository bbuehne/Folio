# 0235. Content policy bridge messages and the page's typed `request()`

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.5

## Context

ARCHITECTURE 6 listed `link.open` and `content.requestRemote` / `content.remoteAllowed` for M2, and the
page had no typed page-to-host request helper (ADR 0048 deferred it to the first such message).

## Decision

- **`BridgeClient.request(type, payload)`** (page): typed by `ProtocolMap`, with the catalogue's timeout,
  rejecting with the host's error. The host side registers handlers with `BridgeEndpoint.HandleRequest`.
- **`ContentPolicy {resourceBase?, remoteAllowed}`**: `resourceBase` must match
  `^https://doc-[0-9a-f]{16}\.folio\.invalid/$` or the page ignores it (no folder).
- **`doc.open.contentPolicy`** (optional, H->W): the policy for the document being opened. Absent means
  no folder and no remote content.
- **`content.policy {docId, policy}`** (H->W event): a changed policy (Save As, Load, setting). Replaces
  the planned `content.remoteAllowed`, because the folder can change too.
- **`content.requestRemote {docId}` -> `{allowed}`** (W->H request): the user clicked Load. The host
  sends `content.policy` before the answer.
- **`link.open {docId, href}` -> `{opened, outcome}`** (W->H request), `outcome` one of `external`,
  `document`, `refused`, `notFound` (ADR 0232).
- A `docId` that is not the session's document is a `not_found` error.

Generated through `pnpm --dir src/Folio.Web run gen:bridge`; goldens in `tests/bridge-contract/valid/`.

## Consequences

- The host applies a policy to the web host before the page can act on it, so the page never asks for
  something the filter will not yet serve.
- Additive to protocol v1 (optional field, new message types); no version bump.

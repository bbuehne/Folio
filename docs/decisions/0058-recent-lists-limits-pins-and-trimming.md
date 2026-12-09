# 0058. Recent lists: 20 files, 10 folders, pins are exempt from the limit

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.1 wants recent files and folders in the File menu and the Windows jump list. The brief left the
limits and pinning open ("optional, only if cheap and tested"). Windows jump lists default to showing 10
recent items per category, so a longer list is only useful in the File menu.

## Decision

- Two independent MRU lists in `RecentStore` (`Folio.Core.Recent`): files and folders.
- Limits: 20 files and 10 folders, as `RecentStoreOptions.DefaultMaxFiles` / `DefaultMaxFolders`.
  They are constructor options, not user settings in M1 (no settings key was specified; adding one later is
  a small change in the composition root). Values below 1 are raised to 1. A lower limit is applied on load.
- Adding an existing path promotes it to the front and refreshes its timestamp. Adding is the only thing
  that changes recency; pinning does not.
- Pinning is included because it is cheap: a `Pinned` flag per entry. Listing order is pinned entries
  first (in recency order), then the rest by recency. The limit counts unpinned entries only, so a pin is
  never evicted by new opens; unpinning re-applies the limit. There is no cap on pins.
- `Clear(kind)` keeps pinned entries unless `includePinned: true`. `Remove` removes an entry whether or not it is pinned.
- Pruning removes pinned entries too: a target that is known not to exist cannot be opened.

## Consequences

- The File menu shows up to 20 files; the jump list consumer (folio-72m.11) can take the first N it wants.
- A user can pin an unbounded number of entries; acceptable for a hand-curated list.
- Pin UI is not part of this task; the API is `SetPinned`.

## Alternatives considered

- **Limits as settings:** needs a schema change owned by the settings task; deferred.
- **Pinned entries count toward the limit:** a full list of pins would make new opens vanish.

## References

- SPEC 5.1; ARCHITECTURE 8; Beads folio-72m.3, folio-72m.11

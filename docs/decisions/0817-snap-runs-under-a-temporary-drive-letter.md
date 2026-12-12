# 0817. Snap runs under a temporary drive letter

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-a3w (owner decision q31). Related: ADR 0113 (Snap), 0735, SPEC 5.3.

## Context

Folio prints the paths it works with: the settings file on the About page, a tab tooltip, the restore and crash notices.
Snap used `%TEMP%\folio-snap\<guid>`, so screenshots in a public repo showed the Windows user name and a random GUID.
Every user-name-free real location is outside the repo, temp and app data, or needs a product change (owner note, 2026-12-10).

## Decision

- Each Snap run maps a free drive letter to its unique run folder with `DefineDosDevice` (the API behind `subst`): per
  user session, no registry, no persistent drive. The letter is the first free one of S, R, Q, P, O, N, M, L, K, J, I, H,
  G, Z ... T. "In use" means a DOS device definition, an existing root, or a listed drive; an existing mapping is never touched.
- Every data directory and input folder Folio is given is under that root (`S:\data-<shot>-<theme>\...`, `S:\inputs\...`),
  with stable per-shot names and no GUID. The unique run folder stays behind the letter.
- The mapping is removed in the run's `finally` (success, failure, Ctrl+C, which Program turns into a cancellation) and in a
  `ProcessExit` backstop. Removal is exact-match: it only removes a mapping that still points at this run's folder.
- If no letter is free or Windows refuses the mapping, the run fails with a message. There is no fallback to the user path.
- A `PathGuard` records every path handed to Folio and, after each capture, fails the run if the Windows user name
  (`Environment.UserName`, case-insensitive substring) is in any of them. It checks paths, not pixels (no OCR).

## Consequences

- Screenshots show `S:\...` paths and are reproducible byte-for-byte where nothing else varies.
- A hard kill of Snap (not Ctrl+C) can leave the letter mapped until sign-out or `subst S: /d`.
- Folio is started by Snap in the same session and elevation, so it sees the mapping; an elevated Folio would not.
- A very short user name could make the guard report false positives; it fails loudly, which is the safe direction.

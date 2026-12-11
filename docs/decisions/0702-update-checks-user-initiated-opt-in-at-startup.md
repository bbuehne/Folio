# 0702. Update checks: on request, opt-in at startup, never in test or automation runs

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

ADR 0033 (owner q3): the feed is the GitHub Releases of the public `bbuehne/Folio`. Velopack's `GithubSource` reads
releases without a token (60 unauthenticated requests per hour per IP). SPEC 2 says the app works fully offline; SPEC 9
and the test rules say tests and automation never touch the user's real state. A check is a network request to GitHub
that reveals the user's IP address and that Folio is in use.

## Decision

- Feed: `https://github.com/bbuehne/Folio`, Velopack channel `win`, stable releases only, no token
  (`UpdateFeed.Default`; `UpdateFeed.Create` accepts only plain https GitHub repository URLs).
- **File > Check for Updates...** (`app.checkForUpdates`, also in the command palette) checks on request and reports
  every outcome (update found, up to date, unavailable and why, error).
- **Startup check is on by default** (owner decision q14, 2026-12-11; this ADR first chose off): setting
  `updates.checkOnStartup`, default **true**, a checkbox in Settings. When on, the
  primary checks once after the session, command-line files and restore notices; it stays silent unless an update is
  found. Never for a `--wait` background primary.
- Nothing is downloaded until the user picks "Restart and Update" or "Install When Folio Closes" (ADR 0703).
- `UpdatePolicy.Evaluate` blocks every check, download and apply when the data directory is overridden
  (`--data-dir`, `FOLIO_DATA_DIR`), with `--automation`, with `FOLIO_DISABLE_UPDATES=1|true`, or when the exe does not
  run from a Velopack install layout. The shell then never creates an `UpdateManager`.

## Consequences

- Without the setting, a user who never uses the command never gets updates. Revisit: the owner may prefer the startup
  check on by default (one-line default change in `UpdateSettings`; the dialog still asks before downloading).
- No progress UI for the download yet (the dialog returns, the download runs, then the restart or schedule happens);
  large downloads look idle. Follow-up: folio-4x5.7.

## Alternatives considered

- **Check on every start by default:** network traffic without the user's action, against the offline-first stance.
- **Silent background download and apply:** Velopack's default flow; rejected because of unsaved work (ADR 0703).

## References

- SPEC 2, 5.1, 5.9, 9; ADR 0033, 0700, 0703; Beads folio-4x5.1
- https://docs.velopack.io/integrating/update-sources (GithubSource), https://docs.velopack.io/integrating/switching-channels

# 0082. Turning hot exit off keeps existing buffers until the next clean exit

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.2 requires a setting to disable hot exit (`hotExit`, ADR 0050). The setting can change while tabs are dirty and
buffers already exist. Deleting those buffers the moment the setting flips would turn a preference change into data loss
if the app then crashed; keeping them forever would ignore the user's choice.

## Decision

- With `hotExit` off the session still restores windows and tabs of files (from disk), view modes and view state. No new
  buffer files are written. Untitled tabs without an existing buffer are not persisted. Every dirty tab is reported in `UnprotectedTabIds`.
- When the setting is turned off while running, a tab that is still open and dirty keeps referencing the buffer it
  already has (older text is better than none after a crash). Buffers of tabs that are saved or closed are deleted by the
  next write, as always.
- On a clean exit (`ExitAsync`) with hot exit off, no buffer is referenced and every buffer file is deleted. The shell
  must run the normal close prompt (save / don't save) before calling `ExitAsync`; that prompt is the user's explicit
  decision about the unsaved text.
- Turning hot exit on again starts writing buffers at the next update.

## Consequences

- Flipping the setting never deletes unsaved work by itself.
- After a crash while the setting is off, a still-dirty tab may come back with the text it had when hot exit was turned
  off, not its latest text. The restored tab is marked dirty, so the user sees it is not saved.

## Alternatives considered

- **Delete all buffers when the setting is turned off:** a crash right after would lose work the user never discarded.
- **Ask the user when the setting changes:** a dialog from a settings change (possibly from an external edit of
  settings.json, ADR 0052) is surprising; the exit prompt already asks.

## References

- SPEC 5.1, 5.2; ADR 0050, 0052, 0063, 0080
- Beads: folio-72m.4

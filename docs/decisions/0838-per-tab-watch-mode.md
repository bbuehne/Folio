# 0838. Per-tab watch mode: Static, Monitored or Live

- **Status:** Accepted (owner decisions q47 to q50, 2026-12-18; the rest is the orchestrator's)
- **Date:** 2026-12-18
- **Tasks:** folio-q81 (folio-q81.1 core, folio-q81.2 UI)
- **Builds on:** [ADR 0340](0340-file-change-monitor-design.md) (the monitor), [ADR 0343](0343-per-document-change-state-machine.md)
  (per-document change state machine, notices, `RequiresOverwriteConfirmation`), [ADR 0347](0347-reload-never-discards-input.md)
  (a reload never discards input), [ADR 0833](0833-local-history.md), [ADR 0834](0834-change-highlights.md),
  [ADR 0835](0835-activity-feed-and-follow-mode.md)

## Context

The owner (2026-12-18): each open file should be settable as **Static** (does not check for updates), **Monitored** (checks,
and shows that a newer version is available, loaded on the user's command) or **Live** (changes show up automatically).

Today this is one global switch, `autoReloadWhenClean` (Settings > Files > Reload automatically, default on):

- on = **Live**: a clean buffer reloads by itself (with change marks); a dirty buffer never loses input and gets the Diverged
  notice (ADR 0347);
- off = **Monitored**: the state machine shows the "Changed on disk" notice with Reload, Show changes and Keep mine.

**Static** does not exist: every open file is watched.

## Decision

### Decided (orchestrator)

- **One mode per tab**, `WatchMode { Static, Monitored, Live }`, owned by the tab's view model and fed to its change state
  machine (which already has `SetAutoReload`). Live and Monitored are today's two behaviours, per tab instead of global.
- **Static** stops the file watch for that tab (`FileChangeMonitor` watch disposed), so nothing is read or reported while
  Static. To keep Folio's data-safety rule (a user file changes only on an explicit save, and never over someone else's
  newer version without asking), **Save in a Static tab first compares the file on disk with the last version Folio read or
  wrote** (one hash read at save time) and, if it differs, shows the existing "File changed on disk … Overwrite?" prompt.
  Autosave never overwrites a Static tab's file that changed on disk; it pauses with the existing notice instead.
- **Switching a tab's mode** takes effect at once:
  - Static → Monitored or Live: the watch resumes and the file is checked immediately; a difference is handled by the new
    mode (Monitored shows the notice; Live reloads a clean buffer, or shows Diverged for a dirty one).
  - Live → Monitored: pending automatic reloads stop; a change arriving later shows the notice.
  - Any → Static: an open notice stays until dismissed; nothing new arrives.
- **What depends on watching:**
  - Local history (ADR 0833) records outside writes only while the tab is Monitored or Live (Static reads nothing).
  - Change marks (ADR 0834) come with reloads, so Live gets them automatically and Monitored when the user chooses Reload.
  - The activity feed (ADR 0835) still lists the file from the folder watch, which is not per tab; its row shows the tab's
    mode. Follow mode never switches to a Static tab and never reloads a Monitored one (it may select it; the notice is
    there).
- **The default for new tabs** replaces the boolean setting: `watchMode.default` = `live` | `monitored` | `static`
  (migration: `autoReloadWhenClean` true → `live`, false → `monitored`; the old key keeps being read for one release).
- **Accessibility:** the mode is in the tab's accessible description ("Static: not watching for changes"), the status bar
  item has a name and value, and switching is possible from the keyboard (menu, palette).

### Owner decisions (q47 to q50, 2026-12-18)

1. **Default for new tabs** (q47): **Live**, as today. `watchMode.default` defaults to `live`.
2. **How Monitored shows a newer version** (q48): the existing "Changed on disk" **banner** above the document **plus a dot
   on the tab**, so the change is visible while another tab is selected. The dot clears when the notice is resolved (Reload,
   Keep mine, or the file returns to what the tab shows).
3. **Where a tab's mode is set** (q49): the tab's **right-click menu**, a **status-bar item** (click to choose), **View menu**
   entries (and the command palette, which lists menu commands), plus a **small icon on the tab** when its mode differs from
   the default.
4. **Is the mode remembered** (q50): **per tab for the session**: saved with the session and restored after a restart, like
   the view mode. Not remembered per file path; a newly opened tab starts with the default.

## Consequences

- A Static tab can show text that is out of date with the file on disk; the tab marks it as Static so this is not a surprise,
  and Save checks before writing.
- The global setting becomes a default; tests that toggle `autoReloadWhenClean` move to the per-tab mode or the default.
- Tests: state machine transitions between modes (Core), Static save check with a changed file (Core/ViewModels), autosave
  pause in Static, history/feed/follow interactions (ViewModels), the setting migration, UI test switching a tab's mode and
  an outside write in each mode, screenshots.

## Addendum 2026-12-19: write the new key once (owner decision q59, folio-q81.4)

On start the primary instance calls `SettingsStore.MigrateLegacyWatchMode()` right after the first load. If settings.json has
`autoReloadWhenClean` (a boolean) and no `watchMode.default`, it writes `watchMode.default` (true: `live`, false: `monitored`)
through the store's atomic write with the optimistic check, so other keys, unknown keys and their order are kept. The old key
stays in the file; folio-q81.3 (0.9.13) stops reading it. No old key, an already present new key, a missing file or a non-boolean
old value: nothing is written and the file's timestamp is untouched. A file that cannot be read, written or used is left as it is,
one warning is logged, and nothing retries (the read fallback still gives the right value). Only the primary migrates; secondary
instances forward to it. Calling it again is a no-op.

**Platforms:** same everywhere. It is a JSON edit through the settings store (OS-neutral data, no platform service); a macOS or
iOS port keeps the same key, values and rule.

## Addendum 2026-12-20: the legacy read is gone (owner decision q59, folio-q81.3, 0.9.13)

Removed: `SettingsSchema.ReadLegacyAutoReload`, the fallback that gave `watchMode.default` its value from `autoReloadWhenClean` when the new
key was absent (and the warning under the old key's name for an invalid old value). Reading settings no longer consults the old key; a
file with only the old key now gives the default (`live`) until the start-up migration has run.

Kept on purpose:
- `SettingsStore.MigrateLegacyWatchMode()` (called from `PrimaryShell.Run` right after the store is created, before anything reads
  the setting), so a user going 0.9.11 to 0.9.13 still keeps their choice. The store's commit applies the written value to `Current`, so
  the first read after it is right.
- `SettingsSchema.LegacyKeys`: `ResetToDefault("watchMode.default")` still removes the old key. Without that, the reset would leave the
  old key in the file, the new key would be absent, and the migration would bring the old value back at the next start.

Callers moved: Folio.Snap manifests write `"watchMode.default": "monitored"` (new setting kind `watchMode`: live, monitored or static) and
the UI tests write `{ "watchMode": { "default": "monitored" } }`; both meant "old false" before.

**Platforms:** unchanged (JSON key in OS-neutral settings).

## Addendum 2026-12-21: the check before a save is for every mode (ADR 0853, folio-yzu.1)

Live and Monitored compare the file on disk before writing too, not only Static. What stays different: a manual save in a Static tab asks before it
recreates a deleted file.

## Addendum 2026-12-21: a tab that cannot be watched says so (folio-yzu.4)

Status: Accepted (revisit).

The mode is what the user chose; it is not a promise that watching works. While a Live or Monitored tab's file cannot be watched, because the
change monitor stopped (ADR 0340 amendment) or watching this file could not start, the tab says so in the same places as the mode: the status
bar item reads "Not watching" (accessible name "Watch mode: Live, not watching"), and the tooltip, the help text and the tab's accessible
description say why. The mode itself does not change, is saved with the session as before, and takes effect again when watching works. A Static tab
never says it: it does not watch on purpose.

Watching one file that could not start is tried again after 1 s, doubling to 60 s, with the last hash seen, so a change made meanwhile is
reported. Before, the failure was only logged and the tab kept saying Live until it was closed. The retry stops when the tab is closed, moved to
another file or made Static. No banner for a single file: the status bar and the tab carry it; the notice bar is for the whole app.

**Platforms:** ViewModels only (`ExternalChangeViewModel.WatchProblem`, `DocumentTabViewModel.WatchModeLabel` and the other words); the shell's
bindings did not change, and a macOS shell binds the same properties. Nothing stored, no protocol change.

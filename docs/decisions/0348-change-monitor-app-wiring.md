# 0348. One change monitor per app; tabs watch through ExternalChangeService

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3

## Context

The monitor (ADR 0340) existed only in Core. Tabs did not watch their files and saves did not announce themselves.
The banner (folio-e33.5) needs a view-model surface to bind to.

## Decision

- `PrimaryShell` creates one `FileChangeMonitor`, declared before the `AppViewModel` so it is disposed after it, and calls
  `AppViewModel.AttachChangeMonitor(monitor, logger)` after `AttachSettings` (the "Auto-reload when clean" setting is read
  from the settings store; without one it is on).
- Core gets a seam, `IFileChangeSource : ISelfSaveRegistry` (`Events`, `WatchFile`), implemented by `FileChangeMonitor`.
- `ExternalChangeService` reads `Events` on the thread pool, decodes the snapshot there (`DiskContent.Decode`), and hands
  it to the tab watching that normalized path on the UI thread. `AppViewModel` tracks a tab when it enters a window and
  untracks it when it leaves one or its window closes, like autosave.
- Each tab has an `ExternalChangeViewModel` (`DocumentTabViewModel.ExternalChange`): it owns the tab's state machine, its
  watch (`WatchFile(path, hash the buffer was loaded from)`), and a timer for `NextDue`. Saves and Save As pass the
  monitor as `ISelfSaveRegistry`. Save As disposes the old watch and watches the new path with a fresh machine. A tab
  moved between windows keeps its machine and notice and is watched again with the last hash it saw. A restored tab
  marked `IsExternallyChanged` (ADR 0100) starts diverged.
- Surface for the banner: `Notice`, `Kind`, `Message`, `Detail`, `HasNotice`, `IsMarked` (background-tab marker),
  `IsDiverged`, `IsWatching`, the `NoticeChanged` event, and commands `ReloadCommand`, `ShowChangesCommand`
  (`BridgeSession.OpenDiffAsync` with the disk text and "On disk, changed HH:mm"), `KeepMineCommand`,
  `KeepOpenAsUnsavedCommand`, `CloseCommand` (the window's close, which asks about unsaved edits) and `DismissCommand`,
  each enabled only when the notice offers it.

## Consequences

Wiring is tested with a fake source and a fake clock (`ExternalChangeServiceTests`). The shell wiring in `PrimaryShell`
compiles but was not run here (no WPF or UI tests in this task). No XAML yet: the banner and tab marker are folio-e33.5.
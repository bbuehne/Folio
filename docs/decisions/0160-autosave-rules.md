# 0160. Autosave: quiet delay, same save path, never over disk changes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.14. Implements SPEC 5.3 (autosave off by default).

## Decision

**When it saves**

- `AutosaveService` (ViewModels) is off unless `autosave.enabled` is true. It reads `autosave.delayMs` (250 to 600000, default 1000).
- Each tab has one quiet timer. Every edit restarts it, so a save never lands in the middle of typing. When the timer fires, the tab is saved if it is still eligible.
- A tab is eligible when it is dirty, file-backed, not read-only, and nothing blocks it (see below).
- The timers use `TimeProvider`, so tests drive them with a fake clock.

**Which save**

- The save is `DocumentTabViewModel.AutosaveAsync`. It shares the code of `SaveAsync` (`doc.flush` and hash check from ADR 0132, then the atomic write from ADR 0031), so encoding, BOM and line endings are preserved exactly.
- It never asks the user anything.

**What it never saves**

| Tab | Behaviour |
| --- | --- |
| Untitled | Never. Autosave does not open Save As. |
| Read-only | Never. |
| `IsExternallyChanged` (the file changed on disk) | Skipped, `AutosaveBlock.ExternalChange`. The state is re-checked after the editor round trip, because the flag can arrive during `doc.flush`. When the flag clears, the quiet period starts again. |
| Restored buffer with no known disk baseline | Skipped, `AutosaveBlock.UnknownBaseline`, until the user saves or reverts. |
| Failed last time | Paused, `AutosaveBlock.SaveFailed` (next section). |

**Failure**

- A failed autosave shows the same error dialog as a failed manual save, once. The tab is then marked `SaveFailed` and no timer is scheduled.
- Autosave resumes for that tab only after a manual save or a revert works. This keeps one failure from becoming a retry loop or a stream of dialogs.
- An unexpected exception (for example from the editor bridge) is shown once the same way.

**Other interactions**

- While `Pause()` is in effect nothing is written. `ExitAsync` pauses autosave while its prompts decide the fate of dirty tabs. A save that came due during the pause starts a fresh quiet period afterwards.
- Hot exit is unchanged. A saved tab is simply clean when hot exit looks at it. Hot exit also never needed autosave: it snapshots dirty buffers itself.
- `AppViewModel` tracks tabs through each window's tab collection, so tabs added by session restore, opened, or moved between windows are covered, and closed tabs and windows are untracked.
- `AutosaveBlock` is a property of the tab so the shell can show why a tab is not being saved.

## Consequences

- With autosave off, the app behaves exactly as before: no user file is written except by an explicit save.
- With autosave on, an agent that rewrites an open file is never overwritten silently: the tab is marked and left alone.
  **Correction 2026-12-21 (folio-yzu.1):** this was not true until [ADR 0853](0853-a-save-never-destroys-a-version-it-did-not-see.md). Autosave relied on the
  change monitor's flag, which comes late or, when watching failed, never. Now every save reads the file first, and a version written during
  the save itself is kept and reported rather than prevented.
- Deferred: showing `AutosaveBlock` in the status bar. The property and its notifications exist; the status bar belongs to the shell task that owns `MainWindow.xaml`.
- Tests: `AutosaveTests` (fake clock) cover timing, restart on edit, all skip rules, failure without a loop, settings changes, tab and window lifetime, pause, and byte-exact output.

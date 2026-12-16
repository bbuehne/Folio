# 0826. Update download progress: a bar under the menu, with Cancel

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-4x5.7. Follow-up named in ADR 0702 (consequences). Amends ADR 0821 (window banner region).

## Context

After the user picks **Restart and Update** or **Install When Folio Closes** (ADR 0703), `UpdateCoordinator` downloaded the
package (70 to 80 MB) with no UI: the modal question closed and Folio looked idle until the restart or, for "when Folio
closes", showed nothing at all. Velopack 1.2.161's `UpdateManager.DownloadUpdatesAsync(info, Action<int> progress,
CancellationToken)` reports progress "with values from 0-100" (Velopack docs, `UpdateManager.DownloadUpdatesAsync`); the docs
do not say on which thread, so the callback is treated as arriving on any thread. The method takes a global update lock while
it runs.

The existing update UI is modal `PickChoice` dialogs plus non-modal bars under the menu of every main window (the default-app
offer, ADR 0735; the recovery and "What's new" notice, ADR 0800/0822). The status bar is per window and follows the active
tab (encoding, line endings, autosave), and has no room for a bar plus a button.

## Decision

- **Placement:** a non-modal bar under the menu (`UpdateDownloadBar`, AutomationId `UpdateDownloadBar`), below the
  recovery notice, in every main window, bound to the app-wide `AppViewModel.UpdateDownload`. It never takes focus when it
  appears. It is part of the window banner F6 region (ADR 0821: default-app offer, then recovery notice, then this bar).
- **While downloading:** "Downloading Folio X (N MB)", a determinate `ProgressBar` 0 to 100 (UI Automation RangeValue, name
  "Update download progress"), the percent as text, and a **Cancel download** button (a normal tab stop).
- **Cancel** cancels the token passed to the updater and shows "Cancelling the download of Folio X" until the updater's task
  ends: the coordinator waits for it (no `WaitAsync` shortcut), so Velopack's update lock is released before Check for Updates
  is enabled again. Then nothing is scheduled (`ApplyAfterExit` is not called), `Pending` stays null, the exit flow is not
  started, and the bar says "Update download cancelled. Nothing was installed; ..." with **Dismiss**. A cancel wins even if
  the updater completes anyway. Whatever Velopack left in its packages folder is its own (unverified: whether a cancelled
  partial download is removed at once or on the next download).
- **Failure:** the bar says "The update to Folio X could not be downloaded: <reason>" (with Dismiss) and the existing error
  dialog is still shown. A cancellation nobody asked for (an HTTP timeout surfaces as `TaskCanceledException`) is a failure,
  never a success.
- **Finish:** "Install When Folio Closes" ends with "Folio X is downloaded and will be installed when Folio closes." (new: the
  user used to get no confirmation). "Restart and Update" shows "Folio X is downloaded. Closing Folio to install it." and runs
  the exit flow unchanged (folio-uls: the restart flag is still set in `ExitAsync`'s `onConfirmed`); if the user cancels at an
  unsaved-changes prompt the bar switches to the "installed when Folio closes" message.
- **Closing Folio during a download** (Exit, last window): `ShutdownRequested` cancels the download quietly; nothing is
  scheduled after the windows closed.
- **Threading and throttling:** `UpdateDownloadViewModel.Report` (any thread) stores the newest percent and posts one UI
  update only when none is queued; the queued update reads the newest value. A burst of callbacks costs one UI update, a
  repeated value no change notification, and a callback after the download ended (a generation counter) is ignored. Posting
  never blocks, so there is no wait on the UI thread that the exit flow could deadlock with.
- **Announcements:** the bar is a polite live region whose name is the message, and the message changes only with the state
  (start, cancelling, cancelled, failed, finished): screen readers hear those, never each percent (the percent is the
  progress bar's RangeValue). The event is raised from the active window only, so several windows do not announce it twice.
- **Layers:** state, cancel and throttling in `Folio.ViewModels/Updates/UpdateDownloadViewModel.cs`; WPF only in
  `Folio.App.Wpf/Controls/UpdateDownloadBar.xaml(.cs)`.
- **Test hook:** `FOLIO_TEST_UPDATE_OFFER=<version>` (optional `FOLIO_TEST_UPDATE_HOLD_AT=<0..100>`,
  `FOLIO_TEST_UPDATE_FAIL=1`) replaces Velopack with `TestUpdateService` **only with an overridden data folder**, like every
  `FOLIO_TEST_*` hook. It reports itself available (also with `--automation`), never touches the network or the disk, and its
  "apply" only logs. Used by the FlaUI smoke test `UpdateDownloadTests`.

## Consequences

- A user sees that a download is happening, how far it is, and can stop it; a cancel or failure leaves Folio as it was.
- The bar shows in every main window; Cancel in any of them stops the one download.
- No speed or remaining-time estimate: Velopack only reports a percent.
- Revisit: if Velopack's progress jumps backwards (a delta that falls back to the full package), the bar shows what is
  reported; it is not forced to be monotonic.

## Alternatives considered

- **Status bar item:** per window and tied to the active tab; no room for a bar and Cancel without crowding it.
- **A small non-modal window:** another top-level window to place, focus and keep in front, for one progress bar.
- **Keep the modal dialog open with a progress bar:** blocks the user's work for a minute or more.

## References

- SPEC 5.9, 8 (accessibility); ADR 0702, 0703, 0735, 0800, 0815, 0821, 0822; Beads folio-4x5.7, folio-uls
- https://docs.velopack.io (reference: `UpdateManager.DownloadUpdatesAsync`)

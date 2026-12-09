# 0070. Shell startup, open-request routing and `--wait` in the WPF shell

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

folio-72m.8 wires the Core pieces from folio-72m.5 (CLI parser, `SingleInstance`, ADR 0040/0041) into the WPF
executable. WPF's default `App.Main` creates the `Application` before any of that can run, the exe is a GUI-subsystem
binary (so `--help` has no console of its own), and several behaviours were left to the shell: what "accepted"
means for an open request, when a `--wait` client is released, and what a first launch with `--wait` does.

## Decision

- **Own `Main`.** `Folio.App.Wpf.Program` (`StartupObject`) runs, in order: `CommandLineParser.Parse`; help,
  version and usage errors are written to the console and return their `ExitCodes` without creating any app data,
  logging or WPF objects. Then `AppPaths.FromEnvironment(--data-dir)` (bad path: exit 2; unusable: exit 1),
  `FolioLogging.Create`, `SingleInstance.StartAsync`. A secondary calls `AllowSetForegroundWindow(ServerProcessId)`,
  forwards, prints a message for exit 3/4/5 and exits with the forwarded code. The primary runs `PrimaryShell`.
- **Console output.** If stdout/stderr are valid handles (redirected, as in tests and scripts) they are used as is;
  otherwise the process attaches to the parent console (`AttachConsole(ATTACH_PARENT_PROCESS)`). A shell prompt may
  print before the text because the shell does not wait for a GUI exe; that is the known limitation of a single
  GUI-subsystem binary and is accepted until a separate console shim is warranted.
- **Ordering.** The instance server starts before the WPF `Application` exists. `PrimaryShell.HandleOpenRequestAsync`
  awaits a ready signal set once the app view model exists and the initial targets have started opening, so a
  second launch racing the first is queued, not lost.
- **Accepted = queued on the UI thread.** The handler returns once the request has been posted to the dispatcher;
  the client then exits 0. Failures opening individual files are shown in the app (`IDialogService.ShowErrorAsync`),
  not reported back as exit codes: the protocol has no per-file result and the user is looking at the app.
- **Routing.** Files open in the most recently activated window (`--new-window`: a new one) via
  `AppViewModel.OpenPathsAsync`, which activates the window. `--line N` is stored on the tab as
  `DocumentTabViewModel.PendingRevealLine` for the editor to consume (folio-7aq.3). A request with no paths activates
  (or with `--new-window` creates) a window. Folders are not openable yet (Explorer pane is later work); a folder
  target shows an error and is skipped.
- **`--wait`.** `WaitTracker` records the tabs a request opened and calls `Completion.Complete()` once none of them
  is open in any window (closing the tab, closing its window, or exit). If no tab opened (all targets failed or were
  folders) the request completes at once, exit 0. `ClientDisconnected` drops the tracking. On shutdown all pending
  waits complete before the server is disposed. A tab that was already open before the `--wait` request counts as
  "opened for it": the client waits for that tab to close.
- **First launch with `--wait`** (this process becomes the primary): there is no other process to release, so the
  wait is satisfied only when this process exits, i.e. when the user closes every window. folio-72m.18 owns the real
  behaviour (release when the requested tabs close, while the app keeps running).
- **Shutdown.** `AppViewModel.ShutdownRequested` -> complete waits -> `Application.Shutdown(0)`; after `Run`
  returns: dispose the instance server, flush recents and logging, dispose the settings store.

## Consequences

- `--help`, `--version` and usage errors are fast and side-effect free (a UI test asserts no log folder appears).
- A second launch's exit code says the request was delivered, not that every file opened.
- Revisit when folio-72m.18 lands, when folders become openable, and if a console shim (`folio.com`) is added.

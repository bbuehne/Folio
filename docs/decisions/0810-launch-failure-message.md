# 0810. A launch that cannot reach or become the primary says why when nobody can see stderr

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-lt8 (M8); amends ADR 0041 (single instance, exit 3 on a foreign pipe/mutex or election deadline)

## Context

ADR 0041 and its amendment end a launch that cannot reach or become the primary (foreign pipe or mutex, election deadline,
the primary vanishing before it answers) with exit code 3 and a line on stderr. Folio.exe is a GUI-subsystem program: started
from Explorer, a shortcut or a file association there is no console, so the line goes nowhere and the user sees nothing.
`AutomationClient` also let the identity check's `UnauthorizedAccessException` escape raw.

## Decision

- `ConsoleOutput.ReachesUser` is true when stdout or stderr is a redirected handle or the parent's console (after the
  attach `WriteError` already did). `LaunchFailure.Report` always writes stderr (unchanged text, so the CLI contract and its
  tests stay as they are) and, only when stderr reaches nobody, shows one error through `ShellActivation.ShowError`.
  Covered: exit 3 (including `--wait`), 4 (the primary refused) and 5 (the primary left before the documents closed).
  The message says what happened, the reason Core gave, advice (wait and retry), and the log folder.
- Scripts, git and test harnesses capture output, so they get stderr and the exit code and never wait on a dialog.
  `ShowError` keeps its existing rule: a MessageBox normally, the shell's own dialog (shown without activation, with an
  `OkButton`) in no-activate or quiet-start mode.
- `AutomationClient` maps `UnauthorizedAccessException` from the connect to the new `AutomationConnectionRefusedException`
  (an `IpcException`, inner = the original), so Snap and Perf report it like any other IPC error.

## Consequences

- The dialog is shown before any WPF `Application` exists: a MessageBox needs none; the shell dialog is then unthemed.
  Not run on a desktop yet.
- A test cannot start Folio without inherited output handles, so the "no output target" branch is tested through the
  seam (`LaunchFailureTests`); `ForeignPipeLaunchTests` (UI tests project) checks the redirected branch end to end: exit 3, stderr, no dialog.

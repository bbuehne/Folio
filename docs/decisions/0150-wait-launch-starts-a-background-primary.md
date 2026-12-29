# 0150. A `--wait` launch never becomes the primary: it starts a background primary and waits as a client

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

`folio --wait file` must work as git's `core.editor` (SPEC 5.9): block until that file's tab is closed, exit 0, and
never end or steal the user's other Folio work. ADR 0041 and 0070 left a gap: when no Folio was running, the `--wait`
launch became the primary itself, so its wait could only end when the whole app exited. As git's editor that means
"close every Folio window to finish the commit", and every later `folio x.md` would join a process that git is
waiting on.

Two designs were weighed (folio-72m.18 brief):

- **(a)** The `--wait` launch starts a detached primary (same exe, same data directory, no `--wait`), then acts as an
  ordinary second launch that forwards with `--wait`.
- **(b)** The `--wait` launch is the primary; its own request completes when its tabs close, but the process keeps
  running. The launching shell (git) would then stay blocked until Folio exits unless the waiting part were split
  off into another process, which is (a) again with the roles swapped.

## Decision

Design (a).

- **Never primary.** `Program` routes every `--wait` launch to `SingleInstance.ConnectOrStartPrimaryAsync` (Core).
  It looks at the identity's mutex with `Mutex.TryOpenExisting` (never owning it, so it cannot disturb an election
  or consume an abandoned state). No mutex: it starts a primary once through a delegate. Then it connects
  (1 s attempts) to whichever primary wins, until a 30 s deadline (`StartedPrimaryTimeout`; a cold start includes
  session restore). The usual forward follows, so a first `--wait` behaves exactly like one made while Folio runs:
  same routing (most recent window), same "a tab already open counts as opened for it" rule, same exit codes.
- **Background primary.** Hidden option `--background-primary` (only with `--data-dir`/`--automation`; not with
  paths, `--wait`, `--new-window`). It is passed with the launch's `--data-dir`; `FOLIO_DATA_DIR` and
  `FOLIO_NO_ACTIVATE` arrive through the environment. As primary it restores the session as on any start
  (ADR 0100) but opens no empty window of its own; the forwarded request creates or reuses one. If it loses the
  election (a concurrent launch won), it exits 0 without forwarding anything. A background primary that still has
  no window 60 s after startup and no request in flight exits (the launcher died before forwarding), so no
  invisible Folio stays behind. After its first window it is an ordinary primary.
- **Process creation (`Interop/BackgroundPrimaryProcess`).** `CreateProcessW` with `bInheritHandles = FALSE`.
  `Process.Start` always lets the child inherit every inheritable handle, including the stdout/stderr pipe the
  launch got from git; git waits for that pipe to reach end-of-file, so a long-lived primary holding it would keep
  git waiting after the launch exited. Also `DETACHED_PROCESS`, `CREATE_NEW_PROCESS_GROUP`, and
  `CREATE_BREAKAWAY_FROM_JOB` (retried without it when the caller's job forbids breakaway). Working directory: the
  exe's folder, so the primary never pins the caller's folder. Environment: the caller's, minus git's
  command-scoped variables (`GIT_INDEX_FILE`, `GIT_DIR`, `GIT_WORK_TREE`, `GIT_PREFIX`, `GIT_COMMON_DIR`,
  `GIT_OBJECT_DIRECTORY`, `GIT_ALTERNATE_OBJECT_DIRECTORIES`, `GIT_REFLOG_ACTION`). Command line quoted per
  `CommandLineToArgvW` rules (`Core.CommandLine.WindowsCommandLine`).
- **Races.** Concurrent `--wait` launches may each start a background primary; the mutex election (ADR 0041) leaves
  exactly one, the others exit 0, and every launch connects to the winner. A started process that ends while no
  primary exists fails the launch fast (exit 3) instead of retrying in a loop.
- **Exit codes** (ADR 0040, extended): 0 the waited-for tabs were closed; 3 no primary could be started or reached
  (including `CreateProcess` failure); 4 rejected; 5 the primary exited, crashed or shut down during the wait;
  new **6**: the wait was cancelled with Ctrl+C or Ctrl+Break. The documents stay open; only the wait ends.
- **Ctrl+C.** Folio.exe is a GUI-subsystem program and is not attached to the console it was started from, while git
  ignores SIGINT during the editor and expects the editor to end. A `--wait` launch therefore calls
  `AttachConsole(ATTACH_PARENT_PROCESS)` (harmless without a console) and handles `Console.CancelKeyPress`:
  cancel, close the pipe (the primary stops tracking the request; tabs stay open), print a line, exit 6.

## Consequences

- `git commit` with `core.editor = 'C:/.../Folio.exe' --wait` finishes when the message tab is closed, whether or
  not Folio was running, and Folio stays open afterwards with the user's other tabs. Verified end to end by a UI
  test that runs a real `git commit` (isolated from the machine's git config) with redirected output.
- The primary started this way is the user's normal Folio: later launches join it; session restore happens in it.
- One extra short-lived process (the waiting launch) per `--wait`, as before for the already-running case.
- `ShellSession`, `WaitTracker` and the open-request routing are unchanged; `PrimaryShell` only gains the
  no-initial-window start and the idle exit, guarded by a lock against requests in flight.

## Amendment (2026-12-10, folio-72m.33): the started primary's token

The background primary inherits the token of whoever ran the `--wait` launch. When git runs the editor
through its MSYS2 `sh.exe`, that token's default owner has been changed to the user SID (MSYS2 does this at
startup); a process started otherwise by the same elevated user has BUILTIN\Administrators. With
`PipeOptions.CurrentUserOnly` that made the primary's pipe unusable for other processes of the same user
and elevation (CI failure in the git editor test). Starting the primary with a different token was not
chosen: the launch cannot obtain a "normal" token without privileges, and any other launcher (scripts, other
shells) could change the default owner too. Instead the pipe security no longer depends on the default
owner (ADR 0041 amendment): owner and ACE are the user SID, the server checks each client's user and
elevation.

## Not verified

- Ctrl+C / Ctrl+Break in a real console: generating console control events from a test would hit the test runner
  itself. The cancellation path below the handler (token -> pipe closed -> exit 6) is exercised by code review
  only; the Core-level cancellation of the connect phase is unit tested.
- Whether `AttachConsole` leaves redirected standard handles alone on every Windows version: the UI tests redirect
  stderr and check the exit-5 message arrives there (Windows 11 26200 only).
- Breakaway from a job that forbids it, and the normal activating path (tests run in no-activate mode, ADR 0114).

## Alternatives considered

- **(b) waiting primary:** blocks git until Folio exits, or needs the split that (a) already is.
- **Probing by taking the mutex briefly:** would race with elections and swallow an abandoned-mutex signal.
- **Start the primary with the files (no `--wait`) and forward again with `--wait`:** no empty window, but
  folders/errors would be reported twice and `--new-window` would open two windows.
- **`Process.Start` and clearing `HANDLE_FLAG_INHERIT` on our std handles first:** misses any other inheritable
  handle and mutates process-wide state; `bInheritHandles = FALSE` is exact.

## References

- SPEC 5.9; ADR 0040, 0041, 0070, 0100, 0114
- CreateProcessW: https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw
- Process creation flags: https://learn.microsoft.com/en-us/windows/win32/procthread/process-creation-flags
- AttachConsole: https://learn.microsoft.com/en-us/windows/console/attachconsole
- Beads: folio-72m.18

## Amendment (2026-12-11, folio-cat): `folio mcp`'s background primary starts quietly

`folio mcp` starts the background primary the same way, with `--quiet-start` added (`BackgroundPrimaryLaunch.Arguments` for a
launch with `Mcp`): nothing it shows takes the foreground until the person activates Folio (ADR 0714 amendment). The `--wait`
launch's background primary is unchanged.

## Amendment (2026-12-28, folio-9pbd): the started primary's environment

This replaces "Environment: the caller's, minus git's command-scoped variables" above. A background primary lives longer
than the terminal, git command or Claude session that started it, and it is the person's normal Folio from then on. So it
starts like one from the Start menu: with the environment Windows builds for the user (`CreateEnvironmentBlock` for the
process's own token, `bInherit = FALSE`). Of the caller it gets only

- `FOLIO_*`: the data folder and the test variables, which are meant for Folio;
- `DOTNET_ROOT*`: a development build brings no runtime and may need it to start at all.

Consequences: programs Folio starts, such as LaTeX, are found on the user's own `PATH`. A tool that is only on the `PATH`
of one terminal is not found by a Folio started from there in the background, just as it is not by one from the Start menu.
If Windows cannot build the block, the caller's environment is used as before, still without git's variables.

An ordinary launch (`folio file.md` with no Folio running) becomes the primary itself and keeps the environment it was
started with, as any program does.

**Platforms:** macOS has the same rule by its own means: the bridge starts Folio through `/usr/bin/open` with an empty
environment, and macOS supplies the user's (ADR 0902). Linux: to be decided with the port.

Reference: https://learn.microsoft.com/en-us/windows/win32/api/userenv/nf-userenv-createenvironmentblock

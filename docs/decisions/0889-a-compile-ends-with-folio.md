# 0889. A LaTeX compile ends with Folio

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Folio ends a compile when it is cancelled, when it takes too long, and when Folio quits (ADR 0202). All three are done by Folio.
- When Folio itself was ended by force, the LaTeX program went on without it. Seen with a compile on the Mac, and on Windows with the
  runner and a stand-in program.

## Decision

- **Windows:** `ExternalProcessRunner` puts each program it starts in a job object of its own with "kill on job close"
  (`ProcessLifetimeJob`). Folio holds the only handle, and it is not inherited. Windows closes it however Folio ends, and then ends the
  program and everything that program started. The job closes at the normal end of a run too.
- Without the job (Windows refuses it, or the program has already ended) a compile works as before.
- **macOS** has nothing like a job. There the program runs under a guard, a short shell script (`MacProcessGuard`). The guard's standard
  input is a pipe that only Folio holds and never writes to. However Folio ends, macOS closes the pipe. The guard then ends the program's
  process group, which holds the program and what it started. It also ends the group at the normal end of a run, as the job does.
- Cancelling closes the same pipe. If the guard has not ended after two seconds, the runner ends the process tree itself, as before.
- The guard is run by `/bin/bash -p`, by its full path. `-p` makes it ignore start-up files and functions from the environment. The program
  and its arguments are handed over as arguments and are never part of the script. The program's own input is empty.
- A file that is missing or not executable is started without the guard, so that the error says why it could not be started.

## Consequences

- Folio itself is never in the job, so other programs it opens, such as the browser, are not affected.
- The program runs for a moment before the job has it. Folio being ended in that moment, or a program started by it that early, is not covered.
- On macOS a program that puts itself in another process group or session leaves the guard's reach when Folio is ended by force. Tectonic
  was not seen to start one.
- On macOS a process group is ended by its number. Between the end of the last process in the group and the end of the guard's own watcher,
  that number is free. macOS hands numbers out in turn, so another program would have to get this very one within that moment.
- On macOS a file that is executable but that the system cannot run gives an exit code and a line of output, not an exception.
- `ExternalProcessRunnerTests` ends a real parent process by force and checks that the program and its child are gone. It failed before
  the change on both systems. Other tests there cover another program Folio started, what a program leaves running, arguments with
  characters that mean something to a shell, output, exit code, and a file that cannot be started. They use a stand-in program.
- Tried on a Mac with Folio and Tectonic: a compile, a document that never ends with Folio ended by force (all gone within about a tenth
  of a second), and the same with Folio quit. Windows was tried with the stand-in program only.

## Platforms

- **Logic:** Core, behind `IExternalProcessRunner`.
- **Platform services:** Windows job objects; on macOS `/bin/bash`, pipes and process groups.
- **macOS:** see above.
- **iOS companion (iPhone, iPad):** not applicable, it starts no programs.
- **Data and protocol:** nothing.
- **Web layer:** nothing.
- **Linux (later):** needs its own way; the kernel can send a signal when the parent ends.

## Alternatives considered

- **Folio in one job with all its programs:** would also end the browser and other programs it opens.
- **Clean up at the next start:** the program runs on until then, and Folio would have to recognise a process it no longer knows.

- **`/bin/sh` for the macOS guard:** the shell behind it can be changed. With `dash` the program ran on; `zsh` did not start it.
- **A helper program of Folio's own on macOS:** one more program to build, sign and ship for what a few lines of shell do.

## References

- SPEC 5.5, ADR 0202, 0842; folio-swex, folio-kgc.34
- https://learn.microsoft.com/windows/win32/procthread/job-objects

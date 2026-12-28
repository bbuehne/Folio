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
- **macOS:** open in folio-swex. A guard program that ends the compile when a pipe from Folio closes is being tried.

## Consequences

- Folio itself is never in the job, so other programs it opens, such as the browser, are not affected.
- The program runs for a moment before the job has it. Folio being ended in that moment, or a program started by it that early, is not covered.
- `ExternalProcessRunnerTests` ends a real parent process by force and checks that the program and its child are gone. It failed before
  the change. It uses a stand-in program, not Tectonic.

## Platforms

- **Logic:** Core, behind `IExternalProcessRunner`.
- **Platform services:** Windows job objects.
- **macOS:** see above; until then as before.
- **iOS companion (iPhone, iPad):** not applicable, it starts no programs.
- **Data and protocol:** nothing.
- **Web layer:** nothing.
- **Linux (later):** needs its own way; the kernel can send a signal when the parent ends.

## Alternatives considered

- **Folio in one job with all its programs:** would also end the browser and other programs it opens.
- **Clean up at the next start:** the program runs on until then, and Folio would have to recognise a process it no longer knows.

## References

- SPEC 5.5, ADR 0202, 0842; folio-swex, folio-kgc.34
- https://learn.microsoft.com/windows/win32/procthread/job-objects

# 0843. Every wait in the shell tests is bounded; CI dumps a test host that hangs

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18

## Context

CI run 50186209225 attempt 1 (commit ab2ae92): `Folio.App.Wpf.Tests` started at 23:57:14 and printed nothing until the
45-minute job timeout cancelled it at 00:31:33; normal is 7 to 8 minutes. MTP prints nothing while tests pass, so the log
cannot tell a hang in a test from a hang at teardown, and it names no test. Attempt 2 and the sibling run passed. In the 58
completed CI runs from 49852091375 to 50354464311 (27 of them after the hang; latest attempts only) no unit-test step took
more than 11 minutes: it has not recurred (folio-04g).

The project runs its tests one at a time (`ParallelMode.None`) on one shared UI thread, so one stuck wait stops the whole run.
Before this change the test infrastructure had unbounded waits: `Sta.Run` joined its STA thread without a limit;
`WpfUiThread.RunAsync` awaited the test body without a limit (WebView2 creation, `doc.open`, DevTools calls, disposal);
`WpfUiThread.Dispose` called `Dispatcher.InvokeShutdown`, which from another thread waits without a limit for the UI thread;
`BrowserFreezer`, `UiLatencyProbe` and `UiStallSampler` joined their threads without a limit.

## Decision

1. **Every wait that holds a test is bounded** and fails the test with a message that says where: `TestTimeouts` in
   `tests/Folio.App.Wpf.Tests/Infrastructure/TestTimeouts.cs` holds the bounds (UI-thread test body 5 min, STA body 2 min,
   helper thread start/stop 30 s), each far above the slowest passing case on CI (about 70 s and 2 s). A timed-out UI-thread
   test says whether the UI thread still answers; if it does not, the message carries its native stack and every later test
   on that thread fails at once, naming the test that blocked it. New waits in shell tests use a bound from `TestTimeouts` or
   an explicit timeout of their own.
2. **CI runs every test project with MTP hang dumps** (`Microsoft.Testing.Extensions.HangDump` 2.5.3, MIT, test only):
   `--hangdump --hangdump-timeout 8m --hangdump-type Heap`. The timeout counts time without test activity, so it is above
   every in-test bound and far above the slowest single test, and it fires early enough that the rest of the job still runs
   inside the 45-minute job timeout. A step prints the `*_hang.log` (the tests running when the dump was taken) as an error
   annotation; the dump and log are uploaded as the `hang-dumps` artifact. Local runs are unchanged unless `--hangdump` is
   passed.

## Consequences

- A hang inside a bounded wait fails one test in at most 5 minutes with a reason; a hang anywhere else (xUnit, a fixture,
  process exit) produces a dump and the test name in at most 8 minutes plus the dump time.
- The STA threads of `Sta.Run` are background threads now, so a stuck one cannot keep the test host from exiting.
- The cause of the hang in run 50186209225 is not known (folio-04g); the next occurrence will name it.

## Platforms

Not applicable: test infrastructure and CI.

## Alternatives considered

- **xUnit `Timeout` on every test:** one attribute per test (about 470), easy to forget on new tests, and it does not cover
  fixture disposal. The bound in `RunAsync` and `Sta.Run` covers every test that uses them.
- **xUnit `--long-running` with `--xunit-diagnostics on`:** tried with a deliberately hanging scratch test; under
  `dotnet test` on MTP its message did not appear in the console output, so it would not have named the test.
- **A 20-minute hang dump timeout:** with App.Wpf first in the unit step, a late hang would push the job past its 45-minute
  timeout, and a cancelled job uploads no artifacts.

## References

- folio-04g, folio-iwe; CI runs 50186209225, 50186205072.
- HangDump: https://github.com/microsoft/testfx/blob/main/src/MTP/Microsoft.Testing.Extensions.HangDump/PACKAGE.md and
  DESIGN.md (activity-based timeout, in-progress tests requested on timeout); options checked with `dotnet test --help`.
- xUnit MTP options: https://xunit.net/docs/getting-started/v3/microsoft-testing-platform

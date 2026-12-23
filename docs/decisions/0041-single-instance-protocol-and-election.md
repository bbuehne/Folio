# 0041. Single-instance election by mutex; pipe protocol v1 with hello/welcome

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0027 proposed "connect first, else create the pipe with
`FirstPipeInstance`, loop on failure", with the mutex only as a liveness marker.
Implementing folio-72m.5 showed two gaps: a pipe server that hands its only
listening instance to a client has a moment with no listening instance, and a
launch cannot tell "primary still starting" from "no primary". The protocol also
needed a version negotiation and room for the Snap automation messages
(ADR 0028, folio-72m.12) without a v2.

Docs facts used: `PipeOptions.CurrentUserOnly` checks user and elevation on
Windows; with `NamedPipeServerStreamAcl.Create` a `PipeSecurity` is ignored when
`CurrentUserOnly` is set (so no custom ACL is needed or used); a mutex is owned
by a thread and is abandoned (`AbandonedMutexException`) when the owner dies.
`FirstPipeInstance` was confirmed by test: a second first instance throws.

## Decision

- **Election:** each launch tries to take the identity's named mutex without
  waiting (`WaitOne(0)` on a dedicated thread that holds it until disposal). The
  winner starts the pipe server and is the primary; a loser connects for up to
  1 s, then retries the election, until a 10 s deadline (exit 3). An abandoned
  mutex counts as acquired. Shutdown order: server first, then mutex.
- **Server:** `FirstPipeInstance | CurrentUserOnly | Asynchronous` for the first
  instance (superseded for pipe security by the amendment below: user-SID owner/DACL, no `CurrentUserOnly`); it always creates the next listening instance before handing a
  connected one off, so the name never disappears. Each connection is handled
  independently with a 10 s handshake timeout; malformed input ends only that
  connection. Handlers run under the shutdown token and cannot block shutdown.
- **Framing:** 4-byte little-endian length + UTF-8 JSON, 1..1 MiB.
  Envelope `{v, type, payload}`, frozen for all versions, System.Text.Json
  source-generated, unknown properties ignored, missing required ones rejected.
- **Conversation v1:** `hello {minVersion, maxVersion, clientProcessId}` ->
  `welcome {version, serverProcessId, capabilities}` (highest common version) or
  `error unsupportedVersion {supportedMin/MaxVersion}`; then
  `open {workingDirectory, targets[{path, line?}], newWindow, wait}` ->
  `opened {requestId}` or `error`; with `wait`, later `completed {requestId}` or
  `error shuttingDown`. Error codes: malformed, messageTooLarge, unknownType,
  protocolViolation, unsupportedVersion, invalidRequest, rejected, timeout,
  shuttingDown. Every message after `welcome` must carry the negotiated `v`.
- **Extension rule:** new request types (e.g. Snap's `openFixture`,
  `waitRendered`) are new `type` values listed in `welcome.capabilities` (only
  when the primary runs with `--automation`). Old servers answer unknown types
  with `error unknownType`, so v1 stays compatible.
- Clients send absolute paths **and** their working directory; the server
  re-validates and resolves any relative path against that directory, never its
  own.
- The server sends the ack even if shutdown has begun once the shell accepted,
  and lingers up to 2 s for the client to hang up before closing, so the last
  message is not lost.
- Core exposes `OpenRequestHandler(OpenRequest, CancellationToken)`; returning
  means accepted. `OpenRequest.Completion` (`--wait` only) is completed by the
  shell when the tab(s) close; `OpenRequest.ClientDisconnected` fires if the
  waiting client goes away.

## Consequences

- Exactly one primary for any number of simultaneous launches (tested with 12
  in-process and 6 real processes); a crashed primary never blocks the next one.
- `--wait` clients never hang on a dead primary: a broken pipe returns exit 5.
  They do wait indefinitely on a live primary whose shell never completes.
- A `--wait` launch never becomes the primary (ADR 0150): `SingleInstance.ConnectOrStartPrimaryAsync` starts a
  background primary when none runs and connects to it.
- `AllowSetForegroundWindow` is not called in Core; `InstanceClient.ServerProcessId`
  gives the shell what it needs (folio-72m.8).

## Amendment (2026-12-10, folio-72m.33): pipe security by user SID, not `PipeOptions.CurrentUserOnly`

The "docs facts" above were wrong in two ways, found when the git `core.editor` UI test failed on the
elevated GitHub runner with "Could not connect to the pipe because it was not owned by the current user":

- In .NET 10, `PipeOptions.CurrentUserOnly` does not compare users. The server makes
  `WindowsIdentity.GetCurrent().Owner` (the token's *default owner*, TokenOwner) the pipe's owner and only
  ACE; the client compares the pipe's owner with its own default owner (`NamedPipeServerStream.Windows.cs`
  `Create`, `NamedPipeClientStream.Windows.cs` `ValidateRemotePipeUser`, release/10.0). For an elevated
  administrator the default owner is normally BUILTIN\Administrators, but a process may set it to its user
  SID, and the MSYS2 runtime does so at startup (`winsup/cygwin/uinfo.cc`, `cygheap_user::init`:
  `NtSetInformationToken(hProcToken, TokenOwner, <TokenUser>)`); children inherit the token. git runs
  `core.editor` through its MSYS2 `sh.exe`, so the `--wait` launch and the background primary it starts
  (ADR 0150) had default owner = user SID, while the elevated test process had Administrators: same user,
  elevation, session and pipe name, but the owner check failed. Locally (not elevated) both default owners
  are the user SID, which is why it passed there. A real elevated user running git from Git Bash next to
  an elevated Folio would hit the same failure.
- Passing a `PipeSecurity` together with `CurrentUserOnly` is not ignored: .NET 10 throws `ArgumentException`.

Decision (`Core.Ipc.CurrentUserPipe`):

- **Server:** `NamedPipeServerStreamAcl.Create` with `FirstPipeInstance | Asynchronous` (no
  `CurrentUserOnly`) and an explicit `PipeSecurity`: owner = token **user** SID, protected DACL with a single
  allow ACE (full control, needed for further instances) for that SID.
- **Client:** opens with `TokenImpersonationLevel.Identification` and, right after connecting and before
  sending anything, requires owner = its user SID and every allow ACE to be for that SID (the rule .NET's
  `NamedWaitHandleOptions.CurrentUserOnly` already applies to the primary's mutex); else
  `UnauthorizedAccessException`.
- **Server checks the client:** the user-SID ACE alone would admit a non-elevated process of the same user
  into an elevated Folio's pipe (both tokens contain the user SID). `CurrentUserOnly` only prevented that as a
  side effect of the Administrators default owner. After the first message (`hello`) the server impersonates
  the client at identification level and requires the same user SID and the same `TokenElevation` as its
  own; otherwise it drops the connection without answering and reports an `UnauthorizedAccessException`
  through `ConnectionError`. An anonymous client (token cannot be opened) fails closed.
- Net effect against the old behaviour: no longer admits *other* elevated administrators (old ACE was
  BUILTIN\Administrators), and no longer depends on the default owner. A mandatory High label on the
  elevated pipe was tried first: `PipeSecurity` drops the label ACE and the empty SACL left behind needs
  SeSecurityPrivilege, so it was not usable.

Verification: Core tests check the created pipe's owner/DACL, the owner/ACE rule with descriptors a test
cannot create (Administrators owner, extra ACEs), client refusal of an over-permissive pipe, and the server
dropping an unidentifiable client. Locally the owner test cannot tell old from new code (default owner =
user when not elevated); on the elevated CI runner it can, and the CI run of the git test is the real
end-to-end verification. A client of another elevation could not be produced locally (no UAC changes).

## Amendment (2026-12-10, folio-72m.34): a foreign pipe or mutex ends the launch with exit 3

Status of this amendment: Accepted (revisit).

Problem: `SingleInstance.StartAsync` and `ConnectOrStartPrimaryAsync` did not catch the
`UnauthorizedAccessException` from `CurrentUserPipe.ConnectAsync`, and `StartAsync` did not catch the
`WaitHandleCannotBeOpenedException` / `UnauthorizedAccessException` the mutex constructor throws when the name is
held by an object this user may not use (or of another type). The launch fell through to `Program`'s catch-all and
exited 1 with "unexpected error".

When it happens. The identity hashes user SID, data directory, **elevation** and session (ADR 0027, 0042), so an
elevated and a non-elevated Folio of the same user have different pipe and mutex names and never meet; nor do two
users. A foreign object under Folio's name therefore means: another account's process (or anything else) created
`\\.\pipe\Folio.<id>` first (the name is derivable from public inputs and pipe names are machine-wide); an older
Folio build whose pipe has another owner (pre-folio-72m.33, elevated: BUILTIN\Administrators); or a different object
type squatting the mutex name in the session namespace.

Decision:

- Both entry points turn an `UnauthorizedAccessException` from connecting (access denied at open, or
  `VerifyServer` refusing owner/DACL) into `InstanceUnavailableException` **at once**, with the access failure as
  inner exception and a message naming the pipe. `StartAsync` does the same for the mutex exceptions. No retry until
  the deadline: Folio's own pipe gets its security atomically at creation, so a foreign pipe is not a passing state.
- `Program` already maps `InstanceUnavailableException` to: log the error with the exception, print `folio: <message>`
  on stderr, exit **3** (ADR 0040) for both a normal launch and `--wait` (ADR 0150). No `Program` change was needed.
- Never a second primary: `StartAsync` only becomes primary after creating the pipe with `FirstPipeInstance`, which
  fails while the foreign pipe exists, and it releases the mutex before trying to connect. A `--wait` launch never
  owns the mutex; the background primary it may have started hits the same failure in its own `StartAsync`, logs it
  and exits 3.
- Security unchanged: nothing is written to a pipe that fails `VerifyServer`; the server DACL is not widened.
- **Interactive launch (no console):** it exits 3 too, after logging; stderr goes nowhere when there is no parent
  console, so the user sees nothing beyond the log. Chosen over running an independent, non-single-instance shell,
  which would break SPEC 5.9 and let two shells share one data directory's session and hot-exit files, and over
  connecting anyway, which the security model forbids. A message box for interactive exit-3 launches (this case
  and the existing deadline case alike, never in automation or no-activate mode) is a reasonable follow-up but
  is shell UI that needs its own FlaUI coverage; it is not part of this change. The condition needs a squatter or a
  stale old build, so it is rare.

Mutex analysis (from `PrimaryMutex` and the .NET docs for `NamedWaitHandleOptions`): the mutex is created with
`CurrentUserOnly = true, CurrentSessionOnly = true`. Per the docs, creating limits access to the calling user; opening
an existing object verifies its access controls for the calling user, and an incompatible object makes the
constructor throw `WaitHandleCannotBeOpenedException` (`TryOpenExisting` returns false or throws
`UnauthorizedAccessException`, which `PrimaryMutex.Exists` already treats as "present"). The election never waits
(`WaitOne(0)`), and every loop is bounded by a deadline, so nothing blocks forever. An elevated and a non-elevated
Folio of the same user each own their own mutex (different identity names) and are both, correctly, primary of
their own identity; they do not contend for one name.

Known gap, not addressed here: the client checks the pipe's owner and DACL against the user SID but not the
server's elevation. A non-elevated process of the same user could pre-create the elevated identity's pipe (owner =
user SID passes `VerifyServer`) and receive an elevated launch's `hello` and `open` paths. Closing it needs a
client-side check of the server process's token elevation (e.g. `GetNamedPipeServerProcessId` and
`TokenElevation`); to be tracked separately. (Closed by the folio-6rf amendment below.)

Verification: `ForeignPipeTests` (Core) create a same-name pipe with `CurrentUserPipe.CreateSecurity` plus an
Everyone allow entry (connects, `VerifyServer` refuses) and one whose only allow entry is LocalSystem (access denied
at open), and an event under the mutex's `Local\` name. `StartAsync` and `ConnectOrStartPrimaryAsync` throw
`InstanceUnavailableException` well under the 20 s deadline, the squatter reads end of stream (nothing sent), and
after the squatter goes the next `StartAsync` becomes primary. All five tests failed against the previous code
with the raw exceptions. Not verified: a real other account's or older build's pipe, and the exit-3 path through
`Program`/Folio.exe end to end (no UI test).

## Amendment (2026-12-10, folio-6rf): the client checks the server process's user and elevation

Status of this amendment: Accepted (revisit).

Problem: the owner/DACL check cannot tell elevation levels apart. A non-elevated process of the same user can create
the elevated identity's pipe with the user SID as owner and only ACE (it passes the check), or add its own instance to
a running elevated Folio's pipe (the user-SID ACE grants `FILE_CREATE_PIPE_INSTANCE`; an instance takes the pipe's
existing security). An elevated launch would then send it `hello` and the `open` paths: information disclosure across
the elevation boundary.

Decision (`CurrentUserPipe.VerifyServer`, called by `ConnectAsync` right after connecting, before anything is sent):

- After the owner/DACL check, read the process that created the server end of *this* pipe instance:
  `GetNamedPipeServerProcessId`, then `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)`, `OpenProcessToken(TOKEN_QUERY)`,
  `GetTokenInformation(TokenUser)` and `(TokenElevation)`. Require token user = our user SID and `TokenIsElevated` =
  ours (`Environment.IsPrivilegedProcess`, the input `InstanceIdentity` uses). The rule is the pure
  `IsServerSameUserAndElevation(serverUser, serverElevated, ourUser, ourElevated)`.
- Fail closed: if anything cannot be read (the process exited, access denied, any other exception from the reader),
  or the rule fails, `UnauthorizedAccessException`. `SingleInstance` already maps that to `InstanceUnavailableException`
  at once (exit 3, amendment for folio-72m.34). No new exit path, nothing sent, server DACL unchanged.
- Least access: per the Win32 docs, `OpenProcessToken` needs only `PROCESS_QUERY_LIMITED_INFORMATION`, and a
  non-elevated process may open an elevated process's token if both run as the same account. The case where that
  read could fail (a non-elevated client, an elevated server) is a refusal in any case.
- Session is not checked: a server of the same user and elevation in another session is not across a privilege
  boundary.

TOCTOU analysis. The check binds a process id, not a kernel object, to the pipe:

- Both token reads go through one process handle, so they describe one process; a process id is not reused while a
  handle to the process is open. The window is between `GetNamedPipeServerProcessId` and `OpenProcess`, plus any time
  before the connection if the creator had already exited.
- `GetNamedPipeServerProcessId` names the process that created the server end. Our client handle keeps the
  connection's server end alive only while some process still holds the server handle; if the creator exits without
  having passed that handle on, the pipe breaks and our first write fails. So the attack needs the squatter to duplicate
  its server handle into a helper, exit, and have its process id reused by an **elevated process of the same user**
  inside that window. A non-elevated process cannot start an elevated one without a UAC prompt, except through an
  auto-elevation path, which is a UAC bypass in its own right (and Microsoft does not treat the same-user UAC split as
  a security boundary). We judged the residual risk acceptable for M1.
- Not added: a "process created before we connected" check (`GetProcessTimes`). It only narrows the window after
  connect, and a backwards system-clock jump (e.g. a time sync after resume) would refuse the real primary for as long
  as the jump, which is an availability cost in the common case for a marginal gain.
- Possible later hardening that closes the window at the object level: give the elevated primary's pipe a High
  mandatory label (`SetSecurityInfo` with `LABEL_SECURITY_INFORMATION` after creation, not `PipeSecurity`, which drops
  the label; see the folio-72m.33 amendment) and have the client require it. A medium-integrity squatter cannot set a
  High label, and No-Write-Up would also stop it adding instances. Not done here; it needs its own verification in an
  elevated run.

Mutex analysis. A non-elevated process of the same user can create, and hold, the elevated identity's mutex: the name is
derivable, and `NamedWaitHandleOptions.CurrentUserOnly` on open only checks that the object is the user's, which it is.
Effects on the elevated launch: (a) `WaitOne(0)` fails, so it does not become primary and tries the pipe; with no pipe
it retries until the deadline and exits 3; with a squatted pipe the new client check refuses it and it exits 3 at once.
(b) A `--wait` launch sees the mutex, starts no primary, and times out with exit 3. (c) If the squatter abandons the
mutex instead, the elevated launch becomes primary with `PreviousPrimaryCrashed = true`, which today is only logged;
hot-exit recovery reads the elevated Folio's data directory, which that same user can already write without the mutex.
The mutex carries no data and never makes the launch send anything to anyone: the only path from the mutex to data is
the pipe connection, which is now checked. So the mutex is a denial of service only, not fixed here; the mutex API
gives no way to learn its creator's elevation, and a label-based fix would follow the pipe's (above).

Verification (Core, `CurrentUserPipeTests`): the real reader, against a server in the test process, returns this
process id, the user SID and `Environment.IsPrivilegedProcess`; `VerifyServer` accepts that server; the pure rule
accepts same user and elevation and refuses each elevation mismatch and another user; `VerifyServerProcess` with a
stubbed reader refuses a server of the other elevation and fails closed with `UnauthorizedAccessException` (inner
exception kept) when the reader throws an access-denied `Win32Exception` or an "exited" exception. All IPC tests,
including the real-process ones (`ProcessSingleInstanceTests`), pass, five runs in a row. Not verified: a real elevated
client against a real non-elevated squatter (needs UAC, not done), the elevated-reads-elevated case (the CI runner is
elevated, so CI covers it), and the PID-reuse race (not reproducible on purpose).

## Amendment (2026-12-12, folio-sp0): an elevated Folio's pipe carries a High integrity label the client requires

Status of this amendment: Accepted (revisit, until the elevated CI run has confirmed it).

Problem: the folio-6rf check binds a process id, not the pipe object, to the server, leaving the window between
`GetNamedPipeServerProcessId` and `OpenProcess` (see its TOCTOU analysis).

Decision (`CurrentUserPipe.Integrity.cs`):

- **Server, elevated only:** the pipe is created by `CreateNamedPipeW` directly, with a security descriptor converted from
  SDDL: Folio's usual owner and protected DACL (`CreateSecurity(user)`'s SDDL) plus `S:(ML;;NW;;;S-1-16-12288)`, i.e. a
  High mandatory label with `SYSTEM_MANDATORY_LABEL_NO_WRITE_UP`. Set at creation, so the pipe never exists without it
  and no elevated client can see an unlabelled Folio pipe. Not `SetSecurityInfo` afterwards (it would leave that window
  and need `WRITE_OWNER` on the handle) and not `PipeSecurity` (drops the label, folio-72m.33). A SACL holding only a label
  entry at or below the creator's integrity level needs no SeSecurityPrivilege. Open and pipe modes match what
  `NamedPipeServerStream` uses (duplex, overlapped, byte, first-instance flag, 255 for unlimited); the handle is wrapped in
  `NamedPipeServerStream(PipeDirection, isAsync, isConnected, SafePipeHandle)`.
- **Client, elevated only:** after the owner/DACL check and before the process check, read the label with
  `GetSecurityInfo(SE_KERNEL_OBJECT, LABEL_SECURITY_INFORMATION)`, which needs only READ_CONTROL (the client handle
  already has it). Accept only integrity High or above with No-Write-Up (pure rule `IsServerLabelAcceptable`). No label
  counts as Medium (Win32 docs: objects without a label are treated as Medium). Like the kernel, the parser uses the first
  label entry and skips inherit-only entries; a label naming a non-integrity SID is malformed.
- **Why it closes the window:** a Medium process cannot create an object labelled above its own level (it would need
  SeRelabelPrivilege), so the pipe object itself shows it came from a High process, independent of any process id; and
  No-Write-Up denies a Medium process `FILE_CREATE_PIPE_INSTANCE` (a write right) on the elevated pipe, so it cannot add a
  squatting instance to it either. The folio-6rf process check stays as a second layer.
- **Non-elevated:** no label is written and none is checked; the old `NamedPipeServerStreamAcl` path is unchanged.
- **Fail closed, defined error:** `PipeIntegrityException`, derived from `UnauthorizedAccessException` so every existing
  foreign-pipe path applies. Client: label refused or unreadable. Server: the process's token integrity is below High
  (checked before creating, so this is never confused with "name taken"), or the creation fails with
  `ERROR_INVALID_LABEL` / `ERROR_PRIVILEGE_NOT_HELD`. `SingleInstance.StartAsync` releases the mutex and throws
  `InstanceUnavailableException` at once for the server case; for the client case the existing foreign-pipe mapping
  applies with a label-specific message. `Program` logs and exits 3 (ADR 0040), as for any `InstanceUnavailableException`.
  Known limit: a failure to label a *further* instance in the accept loop faults `InstanceServer.Completion`, which the
  shell does not observe today (pre-existing for any failure there); it cannot normally happen once the first labelled
  instance was created with the same token.
- **Level choice:** High is used for every elevated process; a process running at System integrity labels High too
  (allowed, lower than its own) and its clients accept it (High or above).

Verification and the elevation precondition: `PipeIntegrityLabelTests` (Core). Pure parser and rule tests run everywhere,
as do real pipes created with Low and Medium labels (real reader, elevated rule refuses), an unreadable label (fails
closed), a non-elevated pipe being unlabelled and still accepted, and creating a High label below High failing with the
defined error (`SkipWhen` the process is at High). Five tests need an elevated process: only a High process can create
a High label, and the product only labels and checks when elevated. They use xUnit v3's declarative
`[Fact(SkipUnless = nameof(Elevated), Skip = <reason>)]`: they run on the GitHub windows runner, which is elevated, and are
reported as skipped with the reason in a non-elevated local run. This is an environment precondition, not a weakened
test: nothing fakes elevation or the result. Not verified: the five tests on CI at the time of writing, and a real
non-elevated squatter against a real elevated client (needs UAC on a dev machine).

## Alternatives considered

- **Connect-first with `FirstPipeInstance` as the only arbiter (ADR 0027):** works
  for the race itself but cannot distinguish a starting primary from none and
  needs a gap-free pipe anyway.
- **Version only in the envelope, no handshake:** a client could not learn the
  server's range or capabilities before sending a request.

## References

- SPEC 5.9; ARCHITECTURE 9; ADR 0027, 0028, 0040, 0042
- Beads: folio-72m.5, folio-72m.8, folio-72m.12, folio-72m.33, folio-72m.34, folio-6rf, folio-sp0
- GetNamedPipeServerProcessId: https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeserverprocessid
- OpenProcessToken: https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-openprocesstoken
- GetTokenInformation: https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-gettokeninformation
- NamedWaitHandleOptions.CurrentUserOnly: https://learn.microsoft.com/en-us/dotnet/api/system.threading.namedwaithandleoptions.currentuseronly
- PipeOptions: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions
- Mandatory Integrity Control: https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control
- SECURITY_INFORMATION (LABEL_SECURITY_INFORMATION rights): https://learn.microsoft.com/en-us/windows/win32/secauthz/security-information
- NamedPipeServerStreamAcl.Create: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.namedpipeserverstreamacl.create
- Mutex: https://learn.microsoft.com/en-us/dotnet/api/system.threading.mutex

## Amendment (2026-12-21, folio-927.10): the next pipe instance is tried again

Creating the next listening instance could fail once (short of memory or handles) and end the accept loop: Folio kept running, but no
launch could reach it. Now the client that just connected is served, and the instance is tried again after 50 ms, doubling up to 2 s,
until it works or the server is disposed. A launch waits up to 10 s, so it sees several attempts. When no instance of the server is
left, only a first instance (`FirstPipeInstance`) is accepted, because another program could have taken the name meanwhile. Failures
are logged by type and code, without the exception's text, at the 1st, 2nd, 4th, 8th... in a row.

The message that tells a `--wait` client that its documents were closed has a limit of 2 s, like the other last messages: a client that
does not read (suspended) is disconnected instead of holding up Folio's exit. When it runs again it finds the connection gone and exits with 5.

## Amendment (2026-12-23, folio-kgc.5): macOS

The protocol, the election and their time limits are the same on macOS. What Windows gives through a named mutex and a named pipe comes
from a lock file and a Unix domain socket. `CurrentUserPipe` and `PrimaryMutex` choose by platform; their callers did not change, so the
`ICurrentUserChannel` interface that ADR 0842 expected was not needed.

- **Lock** (`PrimaryLockFile`): an exclusive lock on `State/Folio.<id>.lock` in the data folder. The system releases it when the process
  ends, however it ends. The file is never deleted, because a launch that had opened the old file and one that created a new one could then
  both hold a lock. It has content only while a primary runs, so content found when taking the lock means that the last one crashed.
  Not a .NET named mutex: outside Windows it is .NET's own construction, and it was not checked in a Mac Catalyst app.
- **Socket:** .NET's named pipes are Unix sockets on macOS, and take a full path as the name. The path is `Folio/Folio.<id>` in the cache
  folder that macOS gives each user (`confstr`, `_CS_DARWIN_USER_CACHE_DIR`), in a folder with mode 0700.
  - Not `TMPDIR` (.NET's default): it can differ between a terminal and the Dock, and the launches would not find each other. Not the
    temporary folder: macOS may remove files there that were not used for three days. Not the data folder: a socket's path is limited to 103
    bytes.
  - A crashed primary leaves its socket behind, and then no first instance could be created. A first instance therefore tries to connect;
    only a socket that refuses is removed. A file that is no socket is kept, and the launch fails with exit code 3.
- **Who is on the other side:** both sides ask the kernel for the other's user id (`getpeereid`). It must be the own effective user id.
  A process started with `sudo` has another one, so there is no separate check for elevation. Not `PipeOptions.CurrentUserOnly`: its check
  on the server throws where the accept loop waits.
- **Connecting:** one attempt, then the usual pause. A socket answers at once, and .NET would otherwise spin on the thread for the whole
  time limit, which starved the thread pool (the test for folio-n1f failed on macOS).
- **Difference:** all instances of the server share one socket. A client that waits while the server shuts down is disconnected, not timed
  out. A launch tries again in both cases.

Verified on Apple silicon with real processes: simultaneous launches, a killed primary, another `TMPDIR`. Not verified: refusing another
user's process (needs a second account), a Mac Catalyst app, and a sandboxed app, where macOS may name another cache folder than for a
command-line tool.

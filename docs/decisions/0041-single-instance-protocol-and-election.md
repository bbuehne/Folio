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

## Alternatives considered

- **Connect-first with `FirstPipeInstance` as the only arbiter (ADR 0027):** works
  for the race itself but cannot distinguish a starting primary from none and
  needs a gap-free pipe anyway.
- **Version only in the envelope, no handshake:** a client could not learn the
  server's range or capabilities before sending a request.

## References

- SPEC 5.9; ARCHITECTURE 9; ADR 0027, 0028, 0040, 0042
- Beads: folio-72m.5, folio-72m.8, folio-72m.12
- PipeOptions: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions
- NamedPipeServerStreamAcl.Create: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.namedpipeserverstreamacl.create
- Mutex: https://learn.microsoft.com/en-us/dotnet/api/system.threading.mutex

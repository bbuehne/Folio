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
  instance; it always creates the next listening instance before handing a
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
- A first launch with `--wait` (no primary running) becomes the primary itself;
  how it then behaves as an editor (e.g. exit when its documents close, or start
  a detached primary and act as client) is shell startup glue for folio-72m.8.
- `AllowSetForegroundWindow` is not called in Core; `InstanceClient.ServerProcessId`
  gives the shell what it needs (folio-72m.8).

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

# 0027. Single-instance identity includes user, data dir and elevation

- **Status:** Accepted (revisit); refined by 0041 (election by mutex, protocol v1) and 0042 (session in the identity)
- **Date:** 2026-12-09

## Context

SPEC 5.9: one instance per user; a second launch (or `folio <paths>`) sends its
paths to the running instance over a named pipe; flags `--new-window`,
`--line N`, `--wait`. Two complications:

- Tests and Folio.Snap run Folio with `--data-dir <temp>` (ADR 0026); they must
  not hand their paths to the user's real running Folio.
- `PipeOptions.CurrentUserOnly`: "On Windows, it verifies both the user account
  and elevation level", so an elevated and a non-elevated process cannot talk
  over such a pipe anyway.

`PipeOptions.FirstPipeInstance` exists but its doc entry has no description;
its semantics are to be confirmed by test.

## Decision

- `id = hash(user SID + data-dir root + elevation)`. Mutex `Local\Folio.<id>`,
  pipe `Folio.<id>`.
- Startup: try to connect as client with a short timeout; if connected, send
  `open {paths, newWindow, line, wait}` and exit (or stay connected for
  `--wait`). Otherwise create the server with
  `FirstPipeInstance | CurrentUserOnly | Asynchronous`; if that fails because
  another process just won the race, go back to connecting.
- Clients resolve relative paths before sending. Frames are length-prefixed
  UTF-8 JSON `{v:1, type, payload}`, versioned like the bridge, Core-only.
- The client calls `AllowSetForegroundWindow` for the primary so it can come
  to the front (intent; to be tested).

## Consequences

- Test instances, Snap runs and the user's own Folio never collide.
- An elevated Folio is a separate instance from a normal one. That is a
  visible behavior ("two Folios") but unavoidable with `CurrentUserOnly`.
- Race and framing logic is unit tested in Core (folio-72m.5).

## Alternatives considered

- **Identity by user only:** tests would hijack the user's instance.
- **Pipe without `CurrentUserOnly`:** other users on the machine could send
  open requests; rejected for security.

## References

- SPEC 5.9
- ARCHITECTURE 9, section 11 item 15; ADR 0026, 0028
- Beads: folio-72m.5
- PipeOptions: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions

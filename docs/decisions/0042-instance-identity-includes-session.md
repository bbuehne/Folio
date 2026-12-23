# 0042. Instance identity also includes the logon session; mutex scoped by options

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0027 sets `id = hash(user SID + data-dir root + elevation)`, mutex
`Local\Folio.<id>`, pipe `Folio.<id>`. `Local\` mutexes are per session, but
pipe names are machine-wide. The same user signed in twice (console plus RDP)
would get two mutex owners fighting over one pipe name: the second primary's
`FirstPipeInstance` would fail and its launches would be sent to the other
session's window. .NET 10 adds `NamedWaitHandleOptions` (`CurrentUserOnly`,
`CurrentSessionOnly`) for named mutexes; elevation is available as
`Environment.IsPrivilegedProcess` (TokenElevation in the runtime source).

## Decision

- `id` = first 128 bits (32 lowercase hex) of SHA-256 over
  `folio-instance-identity-v1`, the SID (upper-cased), the data key, `elevated`
  or `standard`, and the session id, newline-separated.
- Data key: `override:<root>` when `AppPaths.OverrideRoot` is set, else
  `default:<roaming root>|<local root>`; each path full, without trailing
  separator, upper-cased (Windows paths are case-insensitive).
- Mutex name `Folio.<id>` created with `NamedWaitHandleOptions { CurrentUserOnly =
  true, CurrentSessionOnly = true }` instead of a `Local\` prefix (same scope plus
  an ACL limited to the user); pipe name `Folio.<id>`.

## Consequences

- Two sessions of the same user each get their own Folio, matching the window
  the user is looking at.
- Exotic paths that NTFS case-folds differently from `ToUpperInvariant` would at
  worst yield two separate instances, never a collision.

## Alternatives considered

- **Session in the pipe name only:** same effect, but one hash is simpler to
  reason about and to test.
- **`Global\` mutex:** would make a second session's launches open in a window on
  another session's desktop.

## References

- ADR 0027 (refined here), 0041; ARCHITECTURE 9
- Beads: folio-72m.5
- NamedWaitHandleOptions: https://learn.microsoft.com/en-us/dotnet/api/system.threading.namedwaithandleoptions
- Environment.IsPrivilegedProcess: https://learn.microsoft.com/en-us/dotnet/api/system.environment.isprivilegedprocess

## Amendment (2026-12-23, folio-kgc.5): macOS

The user is `uid:<effective user id>` and the session id is always 0. macOS has one desktop per user, and .NET's `Process.SessionId` is the
POSIX session there, which differs in every terminal window: each would have started its own Folio. A launch over SSH therefore opens in the
Folio on that user's desktop. `MutexName` and `PipeName` are full paths (ADR 0041, macOS amendment).

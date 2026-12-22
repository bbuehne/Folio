# 0855. Hot-exit buffers that cannot be read are kept, and a failed backup is retried and shown

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-yzu.3
- **Builds on:** [ADR 0080](0080-session-and-hot-exit-store.md), [ADR 0082](0082-hot-exit-setting-off.md), [ADR 0800](0800-crash-handler-preserving-unsaved-buffers.md)

## Context

Hot exit is the only copy of unsaved text while Folio is closed. At a restore, any failure to read a buffer (also a virus scanner holding it
for a moment, or a buffer written by a newer Folio) opened the tab without the text, and the next session write deleted the buffer as
unreferenced.

While Folio runs, a buffer that could not be written still counted as written when session.json was saved, so nothing tried again until the
next change. A failed session.json was not tried again either. The user learned nothing.

## Decision

**At a restore**

1. A session file or buffer that another program holds is read again after 50, 100, 200 and 400 ms; one restore waits at most 3 s in all.
2. A buffer that still cannot be loaded, for any reason, is moved to `HotExit\Unreadable` in Folio's data folder. The notice about the tab
   names the file. That includes a buffer of a newer format, which is intact.
3. A file that cannot be moved either stays where it is, with a marker file. No write deletes it; each cleanup tries the move again.
4. The folder keeps files for 30 days, at most 100 files and 1 GiB, oldest first. The age counts from the move. The newest is never removed.
5. If Folio ends before it writes the next session, the old session still names the buffer, and the next restore finds it in that folder.

**While Folio runs**

6. A write is complete only when session.json and the buffer of every tab that hot exit covers are on disk. An incomplete one is tried again
   after 2 s, then 4, 8, 16 and 32 s, then every minute. A new change is still written after its usual 1 s.
7. After three failures in a row (about 6 s) the bar under the menu says which tabs hold unsaved text that is not protected. It never takes
   the focus (ADR 0114), is announced once, and goes away when a write works. Dismissing it lasts until then.
8. Tabs over the size limits, or with hot exit off, are not part of this: trying again cannot help them, and exit asks about them.

## Consequences

- The bar has one place. This notice replaces any other, and none replaces it.

- Restoring can take up to 3 s longer when files are blocked.
- Kept buffers hold unsaved text for up to 30 days. They are in the same per-user data folder as the live ones.
- There is no command that opens a kept buffer. The text is plain UTF-8 after a short header.

## Platforms

- **Logic:** Core (`SessionStore`, `UnreadableBufferStore`); ViewModels word the notices and decide when to show them.
- **Platform services:** files only.
- **macOS:** same; a blocked file is rare there, the rest applies.
- **iOS companion (iPhone, iPad):** desktop only.
- **Data and protocol:** file names are a UTC time and the buffer's name; no Windows-only types.
- **Web layer:** not involved.
- **Linux (later):** same.

## Alternatives considered

- **A dialog when a backup fails:** it interrupts typing for something Folio may fix by itself a second later.
- **Leave the buffer in place and referenced:** the session would have to describe a tab that is clean and has unsaved text at once.
- **Offer the buffer again at the next start:** the tab may have been edited since, and older text would replace newer.

## References

- SPEC 5.1, 5.3; folio-yzu.3

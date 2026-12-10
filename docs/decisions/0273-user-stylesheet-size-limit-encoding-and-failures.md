# 0273. The user's stylesheet: 256 KiB limit, UTF-8, and what a bad file does

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.11

## Context

The stylesheet travels in one bridge message to every open page and is re-parsed by each on every change. A file
could be pasted-minified-framework size, binary, locked by its editor or deleted mid-save.

## Decision

- **Limit 256 KiB** (`UserStyleStoreOptions.MaxBytes`, default 262,144 bytes; a judgment call, hand-written CSS is a few
  KiB and a full GitHub Markdown stylesheet is about 30 KiB). The store reads at most one byte more than the limit, so a
  huge file is never loaded whole. A file over the limit is **not applied** (not truncated: a cut stylesheet could cut
  a rule or a declaration in half); the snapshot's status is `TooLarge` with a message that goes to the log as a warning.
  A file of exactly the limit is applied. 256 KiB stays well under the bridge's 1 MiB message cap (ADR 0024, 0045)
  and would be chunked above it anyway.
- **Encoding:** UTF-8, a BOM dropped, invalid bytes become U+FFFD (a stray byte in a comment must not disable the file).
- **Failures keep the last good stylesheet:** a locked file is retried one debounce apart up to 8 times, then reported
  `Unreadable` with the previous CSS still applied; the next successful read applies. Only a missing file or a file over
  the limit removes the stylesheet. An empty file is a valid, empty stylesheet.
- **Invalid CSS** is the engine's business: it drops what it cannot parse. Folio does not validate.
- **Not configurable** in the settings window; `UserStyleStoreOptions.MaxBytes` is the seam if that is wanted.

## Consequences

- Core tests (`UserStyleStoreTests`, 21) cover the limit boundary, BOM, missing, empty, each save pattern, delete and
  re-create, growing past the limit, ignored sibling files, no-op rewrites, a locked file, a throwing subscriber and
  dispose.
- No in-app indication yet when the file is rejected for size; the log has it.

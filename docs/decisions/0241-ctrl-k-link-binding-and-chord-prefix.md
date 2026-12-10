# 0241. Ctrl+K link binding and the Monaco chord prefix

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- Ctrl+K inserts or creates a link (`[text](url)` with `url` selected). Monaco uses Ctrl+K as a chord prefix (ADR 0123), so a single-key binding
  makes those chords unreachable while it is registered.
- Chosen: register the single binding only while the language is Markdown and the editor is writable. Other languages and read-only documents keep
  Monaco's Ctrl+K chords. In Markdown, Ctrl+K chords (for example the fold commands) are traded for the link helper.
- Revisit: if users miss the chords, move the link helper to another gesture or a chord (Ctrl+K Ctrl+L).
- Ctrl+K is not a Folio command and the shell never sees it (ADR 0136).

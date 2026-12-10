# 0512. Inventory of host edits and how each meets a racing keystroke

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-4mr

## Decision

Every `DocumentChangeCause` and every other way the host changes the page's text:

| Host edit | Path | A keystroke that races it |
|---|---|---|
| Automatic reload (`ExternalReload`) | Page first (ADR 0347, now `ReplaceThroughPageAsync`) | Kept; reload abandoned, Diverged notice |
| Explicit Reload from the notice (ADR 0131 action) | Page first, confirmed snapshot (ADR 0511) | Kept; reload cancelled, notice says why |
| Revert (`Reverted`) | Page first, confirmed snapshot | Kept; "Revert cancelled" |
| Reopen with Encoding (`Reopened`) | Page first, snapshot at the call | Kept; "Reopen with Encoding cancelled" |
| Change Line Endings (`LineEndingsChanged`) | No page edit: the LF view does not change; only `doc.setOptions.eol` | Kept; Core applies it on the converted text, a typed break takes the new ending |
| Change encoding / adopt disk / Save / Save As (`EncodingChanged`, `Saved`, `SavedAs`) | Same text, nothing sent | Not affected |
| Core-first change while a page is open (`ApplyReload` on an open tab, text received while the page was opening) | Converge loop (ADR 0510) | Rebased; on overlap the user wins with a message |
| Task-list toggle, Format, editor actions, paste image | Made in the page | Ordinary user `doc.changed`, in order |
| Hot exit, autosave | No text change | Not affected |

Format Markdown Table is not a host-side edit in this codebase (it runs in the page).

## Known gap

Reopening the page from Core (`ReopenFromCoreAsync`) is now used only for faults, not for races. While it runs, a
`doc.changed` from the old page model is still dropped (now logged at Warning). Follow-up: `folio-ea2`.

**Amendment 2026-12-10 (folio-ea2, ADR 0513):** gap closed. The reopen reads the page's text (`doc.getText`) first, folds
what the page has and Core lacks into Core as a user edit, and applies edits made on the old model while `doc.open` is on its
way. After a page error Core's text is still shown, but keystrokes typed meanwhile are kept. Only a page that cannot report its
text can leave typing missing, and then a dialog says so.

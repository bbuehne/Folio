# 0872. A tab can hold updates while you read

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-d64.4. Builds on ADR 0838 (watch modes), 0343 to 0347 (change state machine), 0360 (banner), 0853 (check before a save), 0846
  (growing logs), 0833 (history), 0835 (Follow Changes).

## Context

A person reads a page in a Live tab while an agent keeps rewriting the file, and the text moves under them. Monitored already keeps the
text and loads on Reload. What it lacks for this:

1. It is a lasting mode, saved with the session, with no way back to "as it was" but remembering it.
2. It does not say how much is waiting.
3. Its banner appears above the page, which moves the page, and it is read out again for each write.
4. A LaTeX tab's PDF is still replaced when the file on disk is compiled again.
5. Follow Changes can still take the reader to another tab.
6. An agent that asks Folio about the tab is not told that it shows older text.

## Decision

**A hold is a flag on top of Live, and the tab is handled as Monitored while it is on** (`DocumentTabViewModel.IsOnHold`,
`EffectiveWatchMode`). The change state machine has no rule of its own for a hold, so a hold cannot weaken one.

- **One command:** `view.holdUpdates`, Changes > **Hold Updates**, checked while on; in the palette; no shortcut. It is off for Monitored and Static
  tabs, which never move by themselves, and for a tab without a file.
- **Ending it** (the same command, or **Resume updates** in the bar) returns to Live: a tab without unsaved edits loads the newest version once,
  with the usual change marks. Unsaved text stays, with its notice. Choosing any watch mode ends the hold too; the flag and the mode change
  together, so going to Monitored or Static never loads anything on the way.
- **Reload** in the bar shows the newest version and the hold goes on. Saving does not end it either.
- **Not saved.** After a restart the tab reads the file anyway, so there is no older text left to hold. It moves with a tab to another window.
- **The bar** is the existing banner. It is there from the start of the hold and below the page, so text above it does not move when it changes.
- **The count is a lower bound and says so:** "changed on disk at least 3 times". It counts how often the monitor reported other content than
  the time before (`ChangesSeen`). Writes that follow each other quickly are joined, so the true number may be higher. It starts again when the
  tab matches the file or the user answered the notice.
- **Announcements:** the start of the hold, the first waiting change, and then only a notice of another kind (a conflict, a deletion). Never each write.
- **Saving:** as in Monitored. A tab with unsaved text is told at once; a save asks, autosave waits; the file is read before every save. Deleted,
  renamed and replaced files are told as always; the notice adds that the tab's text is older than the last version, when it is.
- **A growing log:** every version is recorded in local history on its own. The shortcut of ADR 0846 (keep only the newest of several appends) needs each
  version to contain the one before; on hold all are compared with the same shown text, which does not prove that. Follow End rests, as nothing arrives.
- **Show What Changed** on hold compares with the waiting version on disk: the last outside write is not in the text yet.
- **Follow Changes:** while the window's shown tab is on hold nothing is switched to, and the write is dropped, not kept for later. A tab on hold in the
  background can be selected; it is not reloaded.
- **An HTML page's own files** wait as in Monitored, with its notice. **A LaTeX tab** keeps its PDF: results of compiles the user did not ask for wait, the
  newest is shown on resume. Saving, Build and Reload are asked for, so their PDF is shown. Export and print refuse while a newer result waits.
- **Agents:** the MCP `tab` object gets `updates_on_hold`, and `render_report` adds a note when the tab shows an older version than the file (Monitored too).
  Both are additive (ADR 0711, 0712).

## Consequences

- The page moves once when the hold starts only if a banner was already above it.
- "Keep mine" on hold leaves the tab different from the file, so ending the hold loads nothing, as in every mode.
- Review comments (folio-d64.6) place themselves on the shown text, which a hold keeps, and again on the newest version when it ends.

## Platforms

- **Logic:** Core (`ChangesSeen`) and ViewModels; the shell has a menu item, the bar's place and an icon.
- **Platform services:** none new.
- **macOS:** same.
- **iOS companion (iPhone, iPad):** useful there as well; the flag, count and words come from the ViewModels.
- **Data and protocol:** nothing stored; one optional boolean in the display protocol, OS-neutral.
- **Web layer:** no change.
- **Linux (later):** same.

## Alternatives considered

- **A fourth watch mode:** it would be saved, offered as a default for new tabs, and need its own rules in the state machine.
- **Only telling people to use Monitored:** leaves all six points open.
- **Freezing the page in the web layer:** the text in Core would move on while the user reads and edits another one; that is how data gets lost.
- **An exact count:** Folio does not see every write.
- **Holding the whole window:** the reader reads one page; other tabs may go on.

## References

- SPEC 5.3, 5.4; tests `HoldUpdatesTests`, `ChangesSeenTests`, `LatexPreviewSessionTests`, `HtmlServedFilesTests`, `ActivityFeedWindowTests`.

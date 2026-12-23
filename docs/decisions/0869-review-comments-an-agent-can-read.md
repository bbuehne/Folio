# 0869. Review comments on a passage, which an agent can read and answer

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-d64.6 (epic folio-d64; concept `docs/design/claude-session-bridge.md`, question 6)

## Context

Folio shows what an agent changed, takes single changes back and carries answers to a session's questions. A person still cannot point at a
passage and say what should change. The comment must survive the agent rewriting the text around it, must not alter the file (SPEC 5.3), and an
agent must be able to list comments, answer them and mark them done.

## Decision

**Where comments live.** In Folio's local data folder, never in or beside the document: `<LocalRoot>\Comments\<file key>.json`, one file for
each document, with the same file key as local history. Written whole with `AtomicFile` under that document's lock file, because Folio and
`folio mcp` both write. A file that cannot be read, or was written by a newer version, is left as it is and reported; it is never replaced by
an empty one. No sidecar file for now: it would put private remarks into repositories by accident. Files that local history excludes because
they usually hold secrets (`HistoryExclusions`) take no comments, since a comment stores a copy of its passage.

**What a comment is.** An id Folio makes, the text, its time, its anchor, open or resolved (and by whom), and replies in order. Each reply is
by *you* or by *an agent* (with the MCP client's name, as it gives it, shown as a claim). Limits: text and reply 4,000 characters, quote 2,000,
200 comments for a document, 50 replies for a comment. A longer selection keeps the first and last part and its length is still found by both ends.

**The anchor** is the passage's own text (line ends as `\n`), up to 200 characters before and after it, and its lines. To find it in a text:

1. *Found:* the passage occurs. With several, the one whose surroundings fit best, then the nearest to the old line. A tie that nothing breaks
   is not decided silently: the nearest is used and the result is *uncertain*.
2. *Changed:* the passage is gone but text before and after it is still there, in order and unambiguous: the anchor is what now stands between.
   This is the normal result of an agent doing what the comment asked.
3. *Lost:* neither. The comment stays in the list with its quote and shows no place. It is never moved to a guess and never deleted.

The search is a pure function in Core with a bound on its work. The stored anchor changes only when the person's own Folio finds the passage in
*saved* text as *found*; a *changed* or *lost* comment keeps the original quote, so it is found again if the text comes back.

**What an agent can do.** Two tools in `folio mcp`: `list_comments` (`path`: a file, or a folder for every commented file below it;
`include_resolved`, default false) and `reply_to_comment` (`path`, `id`, `text`, `resolve`, default false). They read and write the store
directly, so they work when Folio is not running, and report the places in the file **as it is on disk**. There is no call for "everything":
a path is required, so a session does not see other projects' comments by accident. An agent cannot create, edit, delete or reopen a comment.
The person can reopen and delete. A comment is a request from the person about the document; it approves nothing.

**All agent text is untrusted.** Shown as plain text, with no links; control, direction and invisible characters are refused.

**In Folio.** *Add Comment* (Edit menu, editor context menu, palette; a shortcut in the free set) works on the selection in the source view, and
in the rendered view on the source lines of the selected blocks. A **Comments** panel, in the same place as History and Activity, lists the
document's comments in document order, open ones first, with quote, state, replies, and Go to, Reply, Resolve or Reopen, Delete (asks). Commented
passages have a quiet mark in the source view and beside rendered blocks. *Copy open comments* puts them on the clipboard as text with file and
lines, for an agent without the MCP server. When `folio mcp` writes, the open panel follows (the comments folder is watched); a reply is
announced through the status mechanism (ADR 0860) and never takes focus.

**Moves.** Save As and rename outside Folio do not carry comments along in this version; the comments stay with the old path. Known limit, said
in the guide.

## Consequences

- Bridge: one request for the selection as source positions and one message with the ranges to mark. Both additive. Core finds the ranges, so the
  page never decides where a comment belongs. User HTML gets nothing.
- Settings > Data (where local history is cleared) gets *Delete all comments*, which asks. Comments are the person's own text: no retention limit.
- HTML documents: comments in the source view only; the isolated view is not inspected.

## Platforms

- **Logic, data and protocol:** Core only, JSON with `/`-free keys and UTC times; nothing Windows-specific. The file key follows `PathIdentity`.
- **Platform services:** folder watching and the lock file, both existing abstractions.
- **macOS, Linux:** the panel is rewritten with the shell; store, search, tools and web marks are reused.
- **iOS companion:** reading and answering comments through a hub is a natural later use of the same model.

## Alternatives considered

- **A sidecar file or comments in the document:** visible to every tool, but changes the user's folder or file. Can be added later as an opt-in.
- **Sending each comment to the session over the bridge:** works only with folio-link and a running session. It can be added on top.
- **Positions only (line and column):** wrong after the first outside write.
- **Nearest similar text (fuzzy search):** puts a comment on the wrong passage without saying so.

## Addendum (2026-12-23, folio-d64.6.1): the Core part as built

Status: **Accepted (revisit)**. `Folio.Core.Comments` (`CommentStore`, `CommentAnchors`, `CommentText`) and `FolioMcpTools.Comments.cs`.

**Finding a passage.** The three rules above, made exact:

- *The passage's own surroundings come before a copy elsewhere (changes rule 1).* "The passage occurs" is not enough for short passages: when
  one of two `TODO` items is done, the comment on it would move to the other one. When an occurrence has less than all of its old surroundings,
  the old surroundings are looked up too. If they still stand and the passage is not between them, the result is *changed*. Exception: a
  passage of 32 characters or more that occurs once is *found* wherever it is (it was moved).
- *A tie* is several occurrences with equally good surroundings. The nearest to the old line is used and is *uncertain*, unless exactly one
  is still on the old line. A place whose surroundings fit less than half is also uncertain, unless rule 1's exception applies.
- *Changed* accepts shortened surroundings: a piece of at least 24 characters (12 of them not white space) on each side, nearest to the
  passage first, then further away. Each piece must occur exactly once in the text and the two must be in order; otherwise *lost*. At the
  start or end of the document the surroundings are short: there they count when they still start or end the document. So a comment on the
  whole document is never lost. The range is *uncertain* when far more stands there than the passage did.
- *A deleted passage* is *changed* with an empty range, at the start of what follows.
- *Only line ends are ignored.* A reflowed paragraph is *changed*, not *found*.
- *Long passages* keep 1,000 characters of each end and also a SHA-256 of the whole, so a change in the middle is noticed.
- *Cost* grows with the length of the text. After about 400 million compared characters for one passage (5 MB of one character) the
  nearest occurrence is used and is uncertain. The search can be cancelled.

**Store.** The format has a version. Any change to it, an added field included, needs a new version, because a Folio that meets an unknown field
leaves the file alone. `<key>.lock` is the document's lock. On Windows it is removed with the last comment; elsewhere the empty file stays, since
there a held lock file could be deleted. A change waits at most 10 seconds for the lock. A reader compares `Revision` (a hash of the file) to
see a change. No comment is added once a document's comments take 8 MiB. *Delete all* also removes damaged files and those of a newer version:
the person asked for all of them. A file whose path does not match its name is reported as unreadable and left. The user's `history.exclude`
patterns count too; replies to comments made before a pattern was added still work.

**Text.** A person's text: only control characters (other than line break and tab) and broken characters are refused. An agent's text: every
character that shows nothing is refused with its code, so the agent can send it again, with two exceptions that real languages and emoji need:
one zero-width joiner or non-joiner between two visible non-ASCII characters, and one variation selector after a visible character. The
agent's name is cleaned as for screenshots (`ScreenshotConsent.CleanClientName`), not refused: the agent cannot change it.

**Tools.** Shapes in [ADR 0712](0712-mcp-tool-schemas-and-error-shapes.md). A whole drive as `path` is refused, since that would be the call for "everything". A folder that
no longer exists still lists its comments. One answer holds about 60,000 characters of comments, and of each comment the newest 20 replies at
most; it says how much was left out. There is no paging: the way to the rest is one document at a time, or resolving what is done. Documents
over 20 MB, not text, missing, locked, or not on a local drive are listed without places, with the reason.

## Addendum (2026-12-23, folio-d64.6.2): the passage and the marks as built

Status: **Accepted (revisit)**. Three messages, protocol version unchanged: `comments.passage`, `comments.marks`, `comments.activated`
([ARCHITECTURE](../ARCHITECTURE.md) 6.6). On the host: `BridgeSession.GetCommentPassageAsync`, `SetCommentMarks`, `CommentsActivated`.

**The passage.**

- *Which view* is decided as for the Edit menu and Find: in Split mode the pane used last.
- *Source view:* the exact selection, a line break at its end included. A mark for a range that ends at column 1 of a line counts as
  ending on the line before, so a line that does not look selected gets no mark. With several cursors, the main one counts. Without a selection: the caret's line without its line break.
- *Rendered view:* whole source lines, from the first to the last block or line the selection touches. Rendered text has no exact place in the
  source, and a guess would put the comment on other words than the person chose.
- *No passage* comes with a reason (nothing selected, empty line, no source, view without passages, diff open, older version open, isolated
  view), and `CommentPassage.Message` says it in plain words.
- The host returns the passage together with the text it is in, and asks again for up to 3 seconds while the person types or the page renders.

**The marks.**

- The host sends a whole set for one version of the text. The page moves the marks with typing and with outside changes until the next set. The
  page ignores a set for another version; the host does not send one for a text that the tab no longer holds, and sends the last set again after
  the page was loaded again if the text is the same. At most 200; a mark outside the text is left out.
- *Look:* a speech bubble. Filled: the passage is found. With a wave: the text there has changed. With a question mark: the place is not
  certain. So the shape tells them apart, not only the colour, and nothing resembles the bar of a change mark. In the source view the passage has
  a light tint and an underline, dotted when found, otherwise dashed. In forced colours the bubbles and underlines use system colours.
- *Source view:* the bubble is in Monaco's glyph margin, which is there only while the document has comments. So the text moves right by about
  one character when the first comment appears, and back when the last one goes. A permanent margin would take that room from everyone.
- *Rendered view:* one button beside the block, or the list item or table row, with a count when there are several. A comment over several blocks
  has a dotted line down to its last block. The buttons are in a layer beside the document, not in it: export, print, copying, the outline, Find
  and scroll sync do not see them.
- *Keyboard:* the layer is one toolbar, "Comments", so it is one Tab stop; the arrow keys, Home and End move between marks, Enter or Space opens.
  The bubble in the source view is for the mouse, as all of Monaco's margin; the way from the keyboard is the panel (folio-d64.6.3).

**Revealing a comment** uses `view.reveal`, which fits the source view and Split. In Rendered mode the tab first changes to
Split (`ShowEditorForReveal`), as for the Problems panel; going to a block without leaving the rendered view would need an addition.

**Platforms:** web and `Folio.ViewModels` only; nothing here depends on Windows.

## Addendum (2026-12-23, folio-d64.6.3): the panel and the commands as built

Status: **Accepted (revisit)**. `Folio.ViewModels.Comments` (`CommentHub`, `CommentsPanelViewModel`), `Controls/CommentsPanel.xaml`.

**One model for each tab, one panel for each window.** The model exists with the panel closed, so the marks show and a reply is announced. What the
person writes is in the model: it survives a tab switch, a closed panel, a change of the store and a failed write, but not closing the tab.
One new comment at a time: a second Add Comment while the first has text keeps the first and says so. The panel is closed at start, as its siblings are.

**Commands.** *Add Comment* has **Ctrl+Shift+Y**, which no command, Monaco or WebView2 binding used. *Comments* (View) and *Copy Open Comments*
have no default shortcut. The page may call only Add Comment, for its two context menus; it sends the command and no text, and the host then asks
for the passage. Without a passage, on an untitled document and for an excluded file the status bar says why and the panel stays as it was.

**Following the store.** The hub watches the comments folder with the file monitor. When the watch has its first listing, every open document's
comments are read once more, because what was written before that is never reported. A tab reads its document's file again after a short pause and
does something only when `Revision` changed. Rows keep their identity, so the keyboard, the caret, the scroll position and a reply being written
stay. A comment that was deleted elsewhere while a reply to it is being written stays, marked as deleted, so the text can be copied. When the stored
comments cannot be read, the panel says so and keeps the rows it had.

**Places.** Computed off the UI thread on a snapshot, 400 ms after the last change; a newer text cancels the work. `RefreshAnchorsAsync` runs only
when the tab is clean and its text is the saved one (opened, saved, reloaded). Only open comments have marks: a resolved one is done, and its
mark would call for attention.

**Focus.** Add Comment and a mark move the keyboard into the panel, because the person asked for it. Everything else moves it only when it was already in
the panel or its element went away: after Resolve or Delete to the next comment, else the one before, else the list. Go to in the
Rendered view changes to Split, as decided above.

**Announcements.** An agent's reply is one polite message in the status bar (ADR 0860), with the agent's name as a claim; several at once are one
message with a count. It stays until the person opens the panel or acts on a comment. The first load and the person's own replies are not announced.
A comment that an agent resolved without a reply is not announced: `folio mcp` cannot do that.

**Deleting all** is in Settings > Files, a group of its own after Local history (there is no page "Data"). It asks, and says that open
documents lose their marks.

**Known.** The first comment ever, written by another process while the folder does not exist, is noticed by the monitor's polling, so after some seconds.

**Platforms:** everything but `CommentsPanel.xaml`, `MainWindow.Comments.cs` and the settings card is in `Folio.ViewModels` and the web layer and has no
Windows code. A port draws the panel again and uses the same model; the focus rules are events (`CommentFocusEventArgs`), not WPF. The clipboard and
the question before deleting go through the existing interfaces. Ctrl+Shift+Y follows the shortcut table, so macOS gets its own key there. iOS can
use the same model to read and answer.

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

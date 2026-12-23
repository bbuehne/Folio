# 0880. Issue ids in documents, explained from a list the person chooses

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-7f1.1 (the repository's file), folio-7f1.2 (Eponine, [ADR 0882](0882-issue-lists-from-eponine.md)). Builds on ADR 0841 (connectors), 0842 (platforms), 0869 (marks beside
  the article), 0824 (find without touching the document), 0523 (watching). Talks with Minuit: [minuit-integration.md](../design/minuit-integration.md).

## Context

Documents written by agents name issues by id (`folio-d64.6`). `docs/PROGRESS.md` alone has more than 300 different ones. A reader has to look each
up elsewhere. The owner decided (q75, 2026-12-23): Folio shows them, from the repository's own file and from Eponine's list, each chosen in Settings.

Beads writes `.beads/issues.jsonl` into the repository: one JSON object on a line, with `id`, `title` and `status`. It is as new as the last export or pull.
A repository can come from anyone, so the file is untrusted.

## Decision

**A list, looked up on this computer.** `IssueList` holds id, title and state and does not know where they come from. A source is an `IIssueSource`;
today there is one, `RepositoryIssueSource`. Setting `issues.source`: `off` (default) or `repositoryfile`. A source that does not exist yet is not in Settings.

**Reading the file**

- The nearest `.beads/issues.jsonl` in the folders above the document, not above the folder that holds `.git`. Documents without a file have none.
- Only read, on the thread pool, one at a time, shared for writing and deleting. No process, no network. Not read: network drives, links, files whose content is
  only in the cloud.
- At most 64 MB and 100,000 issues. Titles are cut to one line of 300 characters without control or direction characters. Damaged lines are skipped.
- It is read again when it changes, for the shown tab of each window, at most once a second.

**What an id is:** ASCII letters, digits, `_` and `-`, in parts joined by single dots, and the whole word must be in the list, in the same case. So
`folio-d64` is not found in `folio-d64.6` or `folio-d64.md`, and there is no guess about prefixes. The host and the page have the same rule, each with its own tests for it.

**The bridge:** the host looks for ids in the document's source and sends only those issues (`issues.marks`, at most 500), never the whole list. It sends no places and no
version: the page looks for the ids in the rendered text, again whenever that changes, in slices so that a long document does not stop the page.

**In the rendered view** (Markdown and notebooks)

- **The document's HTML is not changed.** The dotted lines are ranges painted by the browser (CSS Custom Highlight API); the card and the keyboard's frame are a layer beside the
  article. So copy, export, print, find and the patcher cannot pick them up.
- Pointing at an id shows id, state, title, and where and from when the list is. The card can be pointed at, and Escape closes it. All of it is set as text.
- **No link.** An address from a list in a repository would be an address chosen by whoever wrote the file.
- **Keyboard and screen readers:** one tab stop before the document's links, a list box "Issues in this document". The arrow keys, Home and End go from id to id;
  each is read as "id, state: title".
- At most 2,000 places are marked.

## Consequences

- An id the list does not have looks like plain text, also when only the list is old. The card says how old it is.
- Any word in the list can be marked, also a title that lies. The card only claims what the list says and names the list.
- The source view has no marks yet.
- For Eponine (folio-7f1.2): an amendment of ADR 0841, a read-only key of its own, privacy text the owner approves, and a way to know the project where there is no
  repository.

## Platforms

- **Logic:** Core (list, reader), ViewModels (`IssueMarksService`), web layer (marks). The shell only connects them.
- **Platform services:** the change monitor for the folder of the list.
- **macOS:** same. Which drives are local follows the change monitor.
- **iOS companion (iPhone, iPad):** it has no repositories, so it needs the second source; the page's part is the same. Without a pointer the card needs a tap (to do there).
- **Data and protocol:** nothing is stored but the setting. The bridge event is additive.
- **Web layer:** the Custom Highlight API is in WebKit since Safari 17.2; `caretPositionFromPoint` must be checked there.
- **Linux (later):** same.

## Alternatives considered

- **Asking Minuit on the same computer:** does not work on a phone, and needs Minuit running.
- **Running `bd`:** opening a document must not start a program because of something in its folder (ADR 0873).
- **Recognising ids by their prefix:** marks words that are no issues.
- **Elements around the ids:** the patcher, copy and export would have to know them.

## References

- SPEC 5.3 (files are never altered), ARCHITECTURE 5 (bridge).
- <https://github.com/gastownhall/beads/blob/main/docs/SYNC_CONCEPTS.md>, <https://developer.mozilla.org/docs/Web/API/CSS_Custom_Highlight_API>

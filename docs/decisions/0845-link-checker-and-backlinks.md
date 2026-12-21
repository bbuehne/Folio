# 0845. Link checker and backlinks across the workspace folder

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18

## Context

folio-d64.10 asks for a Problems panel that lists broken relative links and `#anchors` in the Markdown and HTML files of the open
folder (missing file, missing anchor, missing image, a letter-case note), each opening the file at the line, and a Backlinks list for
the current document. It must never touch the network, update incrementally from the workspace watch (ADR 0523 and addenda), respect
the skipped folders and .gitignore as the tree does, stay bounded, and never hold files open (ADR 0375).

The anchors must be the preview's own heading ids. Those come from the web layer's Markdown module: remark parses, and
`collectHeadings` (`src/Folio.Web/src/markdown/outline.ts`) slugs `mdast-util-to-string` of each heading with github-slugger 2.0.0;
cross-file fragments match by `outline/fragment.ts` (exact slug, the slug behind the `user-content-` id prefix, then ignoring case,
ADR 0284). The parser is TypeScript; the index has to run in the background with no page loaded, across thousands of files.

Links resolve as the preview opens them: `Folio.Core.Preview.LinkResolver` (ADR 0232) decides what is local, external or refused.

## Decision

- **Where it runs: Core, in C#.** `Folio.Core.Links` has a small line-based Markdown link scanner (`MarkdownLinkScanner`), an HTML
  scanner on AngleSharp 1.11.1 (already shipped for HTML export, ADR 0630; `IsKeepingSourceReferences` gives each element's line and
  column, nothing is fetched or run), and `HeadingSlugger`, a port of github-slugger: its removed-character class is `regex.js`
  copied verbatim (ISC notice in the file and THIRD_PARTY_NOTICES.md); lowercasing follows JavaScript's `toLowerCase`, including the
  final sigma and U+0130 cases the invariant culture misses.
- **Same rules, checked from both sides.** `tests/link-parity/heading-slugs.json` holds 27 cases (duplicates, a suffix that collides,
  unicode, final sigma, emoji, code spans, link text, image alt, emphasis and intraword underscores, character references, setext,
  closing hashes, block quotes and lists, fenced/indented code, front matter, inline HTML, empty headings, escapes, footnotes,
  reference links, HTML comments). Vitest checks them against the preview's own `parse()` and that the C# character class equals
  the installed github-slugger's `regex.source`; Folio.Core.Tests checks them against the C# scanner. Fragment matching copies
  `fragment.ts` (exact, `user-content-` stripped, case-insensitive) plus ids and `<a name>` written in raw HTML; HTML targets match
  `id`/`name` exactly, or `top`.
- **What is checked.** Every link the preview would open locally (`LinkResolver.Resolve` gives `LocalFile`): inline links and images,
  full/collapsed/shortcut references (reported where used), `href`/`src`/`poster` in raw HTML and in HTML files, and `#fragment`
  links within a file. Not checked, never fetched: http, https, mailto, every other scheme, root-absolute and drive paths, and the
  relative links of an HTML file with a `<base href>`. A target exists if the listing has it, else if the file system has it (a
  file in a skipped or ignored folder, or outside the folder). A listed target that differs only in letter case is a note.
- **Index (`LinkIndex`).** Lists with `WorkspaceFileEnumerator` (the tree's rules), reads documents with the workspace file system's
  shared one-shot read, and publishes immutable snapshots (problems sorted by file, line, column; backlinks by target path). The
  window's `ProblemsPanelViewModel` creates it when the panel is first opened (nothing is read before), replaces it when the folder
  changes and feeds it the app's routed folder events. A content change re-reads only that document; any event that can change the
  list (create, delete, rename, folder, ignore file) re-lists and re-reads only new documents, those whose size changed and those a
  content event named. Children-only events of expanded skipped folders are ignored. Updates are coalesced (400 ms quiet, 3 s at
  most), run one at a time on the thread pool and are cancelled on dispose.
- **Caps** (`LinkIndexLimits`, said in the panel when reached): 100,000 files listed, 5,000 Markdown/HTML documents read, 1 MiB per
  document, 5,000 links per document, 5,000 problems kept.
- **Shell.** View > "Problems and Backlin_ks" (every letter of "Problems" is another View item's access key), palette commands
  Problems (Ctrl+Shift+M, as in VS Code; unused by the registry, Monaco and the editor page; WebView2 browser keys are off) and
  Backlinks (no gesture), a panel right of the Activity panel with Problems and Backlinks tabs, and an F6 region between Activity and
  the Inbox. Enter or a double click opens the file at the link (Rendered becomes Split, ADR 0733).

## Consequences

- One parse of each document in C# instead of a page per file; no bridge change. The cost is a second Markdown reader to keep in step
  with the web layer. Known gaps, all on the safe side of the shared vectors: link text that spans lines is not seen; unmatched
  underscores (`_foo`) are dropped from heading text where remark keeps them; HTML-block edge cases follow CommonMark's start rules
  only approximately; links inside indented code in a list item may be read. New syntax in the web layer that changes heading text
  needs a vector here.
- Unsaved edits are not seen: the index reads files on disk (the watch reports saves).
- Follow-ups: folio-d64.10.1 (done, see the addendum); the FlaUI smoke test is left to CI.

## Platforms

- **Logic:** Core (`Folio.Core.Links`) and ViewModels (`ProblemsPanelViewModel`); the shell only draws the panel and wires keys.
- **Platform services:** the workspace file system seam (`IWorkspaceFileSystem`) and the folder watch already behind interfaces
  (ADR 0523); nothing new.
- **macOS:** same code. Paths are compared with `PathPolicy.Comparer` (case-insensitive today); on a case-sensitive APFS volume the
  comparer must become ordinal, and the letter-case note then becomes a broken link. LinkResolver's drive and UNC rules need the
  POSIX root rule (ADR 0842).
- **iOS companion (iPhone, iPad):** desktop only; the companion could show the hub's problems list (file, line, message) read-only.
- **Data and protocol:** nothing stored or sent; snapshots are in memory. Relative paths in rows are '/'-separated.
- **Web layer:** unchanged at run time; the Vitest parity test reads the C# file.
- **Linux (later):** case-sensitive by default (as macOS above); inotify limits are the watch's (ADR 0523).

## Alternatives considered

- **Extract links in the web layer** (a hidden page or a Node worker parsing every file with the real remark pipeline): exact parity,
  but a WebView2 or Node process per index, a new bridge contract and startup cost with nothing open; rejected for now. If the C#
  scanner drifts, a headless-worker mode of the render worker is the fallback.
- **Markdig in C#:** a full CommonMark parser, but its auto-identifiers are not github-slugger's and its extensions differ from
  Folio's remark set, so anchors would differ more, not less; and a new dependency.
- **Check http(s) links:** excluded by the task (never network).

## References

- SPEC 5.7 (workspace), 5.4 (watching); ADR 0232 (LinkResolver), 0284 (fragment reveal), 0375 (no handles held), 0500/0501
  (enumeration rules), 0523 (workspace watch), 0630 (AngleSharp), 0733/0506 (line reveal), 0821 (F6 regions), 0835 (Activity
  panel), 0842 (platforms), 0844 (Inbox panel).
- Beads: folio-d64.10.
- github-slugger 2.0.0: https://github.com/Flet/github-slugger (index.js, regex.js).
- AngleSharp source references: https://github.com/anglesharp/anglesharp/blob/devel/docs/tutorials/06-Questions.md
- CommonMark 0.31.2 (block structure, link reference definitions, HTML blocks): https://spec.commonmark.org/0.31.2/

## Addendum (folio-d64.10.1): links the preview refuses are listed as notes

- **What changed.** The checker used to skip root-absolute, drive and UNC links silently, so a click that does nothing (ADR 0232) had no
  trace in the Problems panel. They are now listed as notes: `LinkProblemKind.RootAbsoluteLink`, `DrivePathLink` and `NetworkLink`.
  Messages: "Folio does not open root-absolute links (/docs/a.md). Use a path relative to this file.", "Folio does not open links to
  drive paths (C:/x.md). Use a path relative to this file." and "Folio does not open network (UNC) links (//server/share)."
- **Severity.** No new severity: the model already had notes (`LinkProblem.IsNote`, first used for the letter-case note). `IsNote` is
  now true for all four note kinds. Notes show with the "Note" label and style, are not counted as broken links (`ErrorCount`), are
  counted in `NoteCount`, and the summary reads "N notes." (it said "about letter case", which is no longer the only kind). No setting.
- **How they are found.** `LinkResolver.Resolve` is unchanged in what it opens or refuses. A refused `LinkTarget` now also carries a
  `LinkRefusal` (RootAbsolute, DrivePath, Network, Other) set where the resolver already decided, so the index does not parse reason
  strings: a leading `/` or `\` is root-absolute, two leading separators in either direction (`\\server`, `//server`) are network, a
  one-letter scheme (`C:`) is a drive path, and the same rules apply to a root-absolute path hidden behind percent-encoding. Forward and
  back slashes both count.
- **Scope is the checker's own.** The same links as before are considered: inline and reference links, images and raw HTML in Markdown,
  and HTML files; not those in code spans or fenced/indented code (the scanners skip them); not http, https, mailto or other schemes;
  not `#anchors`; not the links of an HTML file with a `<base href>`. Refused links are never looked up on disk, are not counted in
  `LinksChecked` and give no backlink.
- **Not covered.** Other refused forms (unknown schemes, a malformed percent escape, an alternate data stream, a relative link of
  an untitled document) are still not reported: they are rare or not a path form a user would write.

## Addendum (2026-12-21, folio-yzu.2): the scanners' work is bounded

- **What changed.** The documents of a folder are untrusted input, and the caps above bounded their number and size but not what one of
  them costs. `MarkdownLinkScanner` now looks into links nested at most 32 deep (`MaxNesting`; people write 2: an image in a link), and
  every search for the end of unfinished syntax is charged to a budget: 1,024 times the line's length, at most 64 Mi characters a line
  and 256 Mi a document. A line that spends it is given up; the lines after it are still read while the document has budget left.
  Reference labels over 999 characters are not looked up (CommonMark's own limit).
- **Said, not silent.** Links left out this way set `LinksTruncated`, as the 5,000-link cap does, so the panel's existing "not all links
  were checked" count covers them. A heading beyond the bounds gets a slug from its text as written.
- **HTML.** AngleSharp already limits the tree to 512 levels (deeper elements become siblings, as in Chromium), so its walk was
  bounded before; the scanner now sets the limit itself (128), so it does not rest on a library default. No link is lost by it.
- **Anchors** are looked up in sets built once per document instead of comparing every link with every heading.
- **Cancellation.** `Scan` takes the index's token, so closing the folder stops a scan inside a document (not inside AngleSharp's
  parser, which runs one document of at most 1 MiB to its end).
- **One bad document or link** does not stop the index: a document that fails to read or scan for any reason counts as unreadable, a
  link that cannot be resolved makes its document count as not fully checked, and an update always ends (ADR 0500 addendum).
- **Same results otherwise.** The old and new Markdown scanners gave identical links, positions, slugs and ids on 400,000 generated
  inputs and every Markdown file of `docs/` (a one-time comparison, not part of the suite); the shared vectors are unchanged.
- **Platforms:** Core only, the same on every platform; the depth is chosen for a 1 MB stack, the smallest default thread stack of
  the planned ports' main threads (secondary threads on Apple platforms have 512 KB, where 32 and 128 levels still fit by a wide margin;
  not measured there).

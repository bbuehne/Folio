# 0232. Preview links go to the host as `link.open`; relative links open in Folio

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.5

## Context

ARCHITECTURE 5.3 item 2: links in rendered Markdown never navigate the app page; the host validates and
opens them. The SPEC does not say what a relative link (`other.md`, `../notes/intro.md#setup`) does.

## Decision

- **Page:** every click on a preview link is prevented. `#fragment` links scroll the preview to
  `user-content-<slug>` (or the exact id). Any other `href` is sent as `link.open {docId, href}` with the
  href as written. Middle click (`auxclick`) is prevented and sends nothing. Links with a refused scheme
  have no `href` (it moves to `data-folio-blocked-href`), so they send nothing.
- **Host (`Folio.Core.Preview.LinkResolver`):** the href is cleaned the way a browser would (C0 controls
  and spaces trimmed, tab/CR/LF dropped). `http`/`https` (with a host and no user name) and `mailto` are
  external. A single-letter scheme is a drive path: refused. Any other scheme is refused. A leading `/`
  or `\` is refused. A relative href needs a saved document; its query is dropped, its fragment kept,
  it is percent-decoded and refused if any segment holds a control character, `:`, `* ? " < > |`, or the
  last segment is empty, `.` or `..`; it must resolve on the same volume as the document's folder.
- **Relative links open in Folio** (`AppViewModel.OpenLinkedDocumentAsync` through
  `IDocumentLinkOpener`): in the window of the tab the click came from, activating the tab if the file is
  already open. A missing file shows "Link target not found" and answers `notFound`; a folder or a file
  Folio refuses answers `refused`. Relative links may climb out of the document folder (`../`): opening a
  file in Folio is the same as File > Open and is shown to the user, unlike an image load.
- **External links** go to `IExternalLauncher` (`ShellExternalLauncher`: `Process.Start` with
  `UseShellExecute`, after checking again that the URI is http/https with a host and no user name, or
  mailto). Tests use recording fakes; no test opens a browser.
- The result is `{opened, outcome: external | document | refused | notFound}`.

## Consequences

- **Not built:** ~~the fragment of a relative link (`intro.md#setup`) is resolved but not revealed in the
  opened document; it opens at the top.~~ Done since (folio-dz3, ADR 0284). No confirmation prompt before opening an external link (SPEC
  names none for Markdown); revisit with the HTML viewer (M4), whose links follow the same path.
- The navigation guard still cancels any navigation that escapes the page logic (ADR 0090); new windows
  and downloads stay cancelled (tested in `ContentPolicyTests`, `LockdownTests`, Playwright
  `content.spec.ts`).

## Amendment 2026-12-23 (folio-kgc.18): a backslash separates folders on every system

A document written on Windows can link to `docs\guide.md`. On a Mac that named one file with a backslash in its name, so the link was not found
and the link checker called it broken. `LinkResolver` now reads a backslash in a relative link as `/` everywhere, as a browser does, also as
`%5C`. A file on a Mac whose name really has a backslash cannot be reached by a link; it could not be shared with Windows either.

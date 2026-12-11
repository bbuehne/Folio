# 0284. A relative link's `#fragment` reveals the heading, through `editor.action`

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-dz3 (bug: `other.md#setup` opened `other.md` at the top; ADR 0232 listed it as not built)

## Context

`LinkResolver` already carries the decoded fragment of a relative link (`LinkTarget.Fragment`), but `BridgeSession.OpenLinkAsync` dropped it
and `IDocumentLinkOpener` had no place for it. Headings and their anchors live on the page: the renderer's ids are
`user-content-` + `parse(text).headings[i].slug` (github-slugger, duplicates suffixed `-1`, `-2`), the same slugs the outline uses. The host
has no heading parser, and a second slugger in C# would drift from the renderer. Another agent was changing the bridge schema at the same
time, so a new message or field was to be avoided.

## Decision

- **Host.** `IDocumentLinkOpener` gets a default interface method `OpenLinkedDocumentAsync(from, path, fragment)` that falls back to the
  two-argument one, so existing openers (and test fakes) compile unchanged. `AppViewModel` implements it: after the document is opened or
  activated, `DocumentTabViewModel.RequestRevealFragment(fragment)` sets `PendingRevealFragment` (Markdown tabs only; for any other format
  it does nothing). `BridgeSession` sends it as the existing `editor.action` event with `action = "revealFragment:" + fragment` as soon as
  the page has the document open (immediately for an open page, after `doc.open` otherwise), then clears it. **No bridge schema change**:
  `editor.action.action` is already a free-form action name that unknown pages ignore.
- **Page.** `outline/fragment.ts` finds the heading with the Markdown module's own `parse(text).headings` and slugs: exact slug, then the
  slug with a `user-content-` prefix stripped, then a case-insensitive match (`#Setup` for `## Setup`, as GitHub resolves it). It then moves
  the views like an outline pick (`navigateToEntry`): the editor caret and top line unless the editor is hidden, the preview unless it is
  hidden. When the preview has no rendering yet (a freshly opened tab), the preview scroll is retried once after its next completed render,
  if the same document is still open.
- **No match** (or an empty fragment, or a non-Markdown tab): nothing moves and nothing is shown; the document is at the top as before.
- **Same-document `#setup` links** were already handled by the page (`LivePreview.#onLinkClick` scrolls to `user-content-<slug>`) and are
  unchanged. They do not move the editor caret.
- **HTML documents:** not changed. The isolated HTML view has no bridge and handles its own fragments in the browser; `RequestRevealFragment`
  ignores an HTML tab.

## Consequences

- Tested: Vitest `tests/unit/outline/fragment.test.ts` (slug matching incl. duplicates, non-ASCII, case, no match, retry), Playwright
  `tests/e2e/fragmentReveal.spec.ts`, Core `LinkResolverTests` (decoded fragment), ViewModels `AppViewModelTests` and
  `BridgeSessionContentTests`, FlaUI `Folio.UiTests.LinkFragmentTests`.
- A link such as `other.md#Setup` is matched case-insensitively, which a browser would not do for ids; this is deliberate (authors write
  both) and revisitable.
- If the bridge gets a typed reveal-by-heading message later, `revealFragment:` can move to it; the page function does not change.

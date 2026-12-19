# 0402. The HTML view shows Core's buffer, reloads after a pause in typing or at once on a change from disk, and keeps the scroll position

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6 asks for reload on change. Folio's main job is watching files that agents rewrite (SPEC 1). In Split mode the
user also types into the same document. Every load runs the page's scripts again.

## Decision

- `HtmlPreviewSession` (ViewModels) owns what the view shows: an `HtmlViewState` (folder, host, document URI, scripts,
  remote, revision, notice). A higher revision means "load again".
- The document URL answers with **the buffer as UTF-8** and `charset=utf-8`, so the page shows the text exactly as Folio
  decoded it, including unsaved edits. Sibling files come from disk.
- **Reload rules:** a change from disk, Revert, a save that changes the path, or a settings change reloads at once.
  Typing reloads once edits pause for 700 ms (`HtmlPreviewSessionOptions.EditDelay`), never on each keystroke.
- **Scroll:** before reloading the same document, the view reads `scrollX/scrollY` (giving up after 250 ms, so a hung page
  cannot hold the reload) and restores them after the load.
- An untitled document shows a notice ("Save this document to see it rendered") because it has no folder to serve.

## Consequences

- An agent's rewrite reaches the view through the change monitor and the tab, the same path as the editor. Tested:
  `External_change_reloads_the_view_and_keeps_the_scroll_position` (real WebView2) and `HtmlPreviewSessionTests`.
- A page that changes its own height on load may not land on exactly the same text. The restore is by pixels.

## Alternatives considered

- **Serve the file from disk:** unsaved edits would not show in Split mode, and the view could disagree with the editor.
- **Reload on every keystroke:** re-runs scripts constantly and flickers.

## References

- SPEC 1, 5.4, 5.6; ADR 0375.

## Amendment (folio-e6o, 2026-12-19): the place survives a short page and a second reload

Status: Accepted (revisit).

- **Restore while the page grows.** At `NavigationCompleted` the new page may still be too short (images, fonts, its own
  scripts), so `scrollTo` was clamped and the place lost. The restore is now `UserContentScripts.RestoreScroll(x, y)`: it scrolls
  at once; if the page is not there, it tries again on every size change of the document (`ResizeObserver`) and on `load`, for at
  most 5 s, and stops for good on the reader's wheel, key, pointer or touch, or when anything else (the page, the outline) moves
  the view away from where the restore left it. Instant, whatever the page's `scroll-behavior` (folio-y2u.7).
- **The read answers with a waiting restore's target.** `UserContentScripts.ReadScroll` returns the target (flagged) while a
  restore is still waiting and the view is where it left it, so a reload of a short page (an agent's first, partial write) does
  not turn the place into 0. Follow mode's poll treats a waiting restore as Folio's doing, not the reader's.
- **Two reloads close together.** While a load is in flight the page in the view may already be the new, unscrolled one: the
  next reload keeps the place that load carries instead of reading it again. A completion that a newer Folio load has already
  superseded (its `NavigationStarting` not yet raised) keeps the place, an outline pick and the loading state for that load, and
  reports its own revision (it used to take the newer one's).
- **Diagnostics.** The `Loading` activity says which place it carries (`keeps scroll x,y`, `of the load in flight`, `a restore
  still waiting`, or `scroll read gave up` after the 250 ms limit); a superseded `Loaded` says so.
- Scripts stay constant templates with only numbers put in (invariant culture, clamped 0..10,000,000, non-finite as 0); the page
  can read or forge the waiting restore's window property, which only changes its own scroll position.
- Tested: `UserContentScriptsTests` (templates, culture, clamping, parsing); `HtmlPreviewTests`
  `The_scroll_position_comes_back_when_the_reloaded_page_grows_tall_enough_only_after_it_loaded` and
  `A_second_external_change_while_the_first_reload_is_still_short_keeps_the_place`, both failing on the previous view (scrollY 0)
  and passing now.
- Platforms: the scripts are plain DOM and live in Core; a macOS/iOS WebKit view runs the same ones (`ResizeObserver` and
  `behavior: 'instant'` exist in WebKit). Nothing stored.

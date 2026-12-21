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

## Addendum (folio-7kw.9, 2026-12-21): reload when a file the page loaded changes on disk

Status: Accepted (revisit).

**Context.** The view reloaded for the document (edits, changes from disk) but not when a stylesheet, script, image, font,
frame document or fetched data file it served from the folder changed. Agents often rewrite those next to the page.

**Decision.**

- **What is watched: what was actually served.** The request filter (`HtmlPreviewView.ServeLocal`) reports every local file it
  answered with 200 from disk (not the document, which is the buffer) to `HtmlPreviewSession.NoteServedFile(revision, path)`,
  tagged with the revision of Folio's navigation the request belongs to. A request of the page being replaced carries the older
  revision and is ignored. Every new load (any new revision: an edit, a change from disk, Reload, scripts or remote toggles, or
  this reload) empties the set; the page fills it again as it asks for files. Remote content is out of scope.
- **How: stamps, one watch per folder.** Core's `ServedFileWatch` keeps the set (paths normalized with `PathPolicy.Normalize`,
  compared with `PathIdentity`) and opens one children-only folder watch per distinct folder through `IFolderEntryWatcher`. The
  real one, `FolderEntryWatcher`, is an app-wide `FileChangeMonitor` of its own (as the LaTeX dependency watcher, apart from the
  documents' monitor) using `WatchFolderChildren`: one non-recursive `FileSystemWatcher` per folder, the monitor's coalescing
  (75 ms quiet, 400 ms cap), a storm becomes one listing, a 30 s listing as a safety net, and **no file is opened or read**: a
  change is a different size or last write time, a creation, deletion or rename (SPEC 5.4). A change to an entry not in the set
  (the document, other siblings) is dropped.
- **Caps.** At most 256 files (`ServedFileWatch.DefaultMaxFiles`) and 16 folders (`DefaultMaxFolders`) per page load
  (`HtmlPreviewSessionOptions.MaxServedFiles`/`MaxServedFolders`); past either cap a file is not watched and the log says so once
  per load. Such a page still reloads for the document and on Reload.
- **Watch mode (ADR 0838), per tab:**
  - **Live**: the view reloads through `Recompute(reload: true)`, the same reload as Reload, so the reader's place is kept
    (this ADR and folio-e6o). Debounced: 300 ms after the last change (`ServedFileDelay`), at most 2 s after the first
    (`ServedFileMaxDelay`), so an agent writing a stylesheet and a script together costs one reload. While live reload is paused
    above the preview limit (folio-8gx.9) it behaves as Monitored.
  - **Monitored**: nothing reloads; the view's notice (beside Reload) says "`style.css`, which this page loaded, changed on disk.
    Reload shows it." Reload (or any other new load) clears it. **Not** the document's "Changed on disk" banner and tab dot: their
    Reload, Show changes and Keep mine are about the document's text, which did not change, and the state machine would have to
    treat a sibling as the document. The notice keeps Monitored's meaning (shown, loaded on the user's command) within the view.
  - **Static**: no folder is watched (the set is still collected, so switching back needs no reload to know the files).
  - Switching: Live to Monitored or Static turns a waiting reload into the notice; Monitored to Live with the notice showing
    reloads at once; Static to Live or Monitored watches the set's folders again with a fresh baseline.

**Consequences / known gaps.**

- A change between the file being read for the page and the monitor's baseline listing of its folder (milliseconds) is taken as
  the baseline and not reported; likewise a change made while the tab was Static. Reload shows it. Closing this would need stamps
  recorded at serve time and compared with the first listing; not done.
- The view may reload while hidden only in state (a new revision); a hidden view loads when shown (as before).
- Tests: Core `ServedFileWatchTests` (set, one watch per folder, caps, reset, enabled, dispose, and the real `FolderEntryWatcher`
  on a temp folder); ViewModels `HtmlServedFilesTests` (debounce and its cap, older revision and non-set files ignored, Monitored
  notice and Reload, Static, mode switches, file cap, reset on a new load, paused live reload, no watcher); App.Wpf
  `A_changed_stylesheet_restyles_the_page_while_the_document_is_unchanged_and_keeps_the_place` (real WebView2, no document
  monitor attached).

**Platforms.** The set, caps, debounce and mode rules live in Core and ViewModels and are OS-neutral; nothing is stored. The folder
watch is behind `IFolderEntryWatcher`; the real one is Core's `FileChangeMonitor`, whose `FileSystemWatcher` works on macOS
(FSEvents) and Linux (inotify) with the same stat poll behind it. A macOS or iOS WebKit view reports served files from its URL
scheme handler (`WKURLSchemeHandler`) the same way the WebView2 request filter does. iOS: a companion that does not watch folders
passes no watcher and gets the document-only behaviour.

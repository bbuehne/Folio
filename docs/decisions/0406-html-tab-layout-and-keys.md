# 0406. An HTML tab: Monaco on the left, the isolated view on the right; the editor page stays in Raw; shell keys taken from the view

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6
- **Update (2026-12-23):** Split has a divider the user can move: ADR 0877.

## Context

Every tab has one editor page (Monaco plus the page's own preview) on the app environment. The rendered view of HTML
must be a different WebView2 (ADR 0400), so it cannot live inside the editor page. The user page has no bridge, so shell
shortcuts cannot be forwarded from it the way the editor page forwards them (ADR 0123).

## Decision

- `EditorHostPanel` has two columns: every editor page in column 0, the HTML tab's `HtmlPreviewView` in column 1.
  **Raw** shows column 0 only, **Rendered** shows column 1 only, and **Split** shows both side by side at equal width.
- `BridgeSession` keeps an HTML tab's editor page in **Raw** whatever the tab's mode: the page's own preview never renders user HTML.
- The view is created when the HTML tab is first rendered and kept (hidden) when the tab goes back to Raw. It is
  disposed with the tab.
- **Keys** (`HtmlViewKeys`, from the view's `AcceleratorKeyPressed`): the command registry's chords (Ctrl+Shift+V,
  Ctrl+S, Ctrl+W, ...) run in the shell; F5/Ctrl+R reload the view; Ctrl+0 resets its zoom; repeats and releases of those
  keys are swallowed. Every other key goes to the page (forms, Ctrl+C), and browser keys are off (ADR 0400).
- UIA: the view is `HtmlPreview`, the page host `HtmlRenderedView` ("Rendered HTML document"), and the bar's controls
  are `HtmlDisableScripts`, `HtmlReload`, `HtmlRemoteBar` and `HtmlLoadRemote`.

## Consequences

- Split mode has no scroll sync between source and page (the page has no source map). Not in SPEC 5.6.
- Tested: `BridgeSessionTests.An_html_tab_keeps_its_editor_page_in_raw_whatever_the_tab_mode`, the layout and keys tests
  in `HtmlPreviewTests`, the FlaUI smoke test, and the Folio.Snap shots in `docs/screenshots/m4/`.

## References

- SPEC 5.2 (view modes), 5.6; ADR 0123, 0400.

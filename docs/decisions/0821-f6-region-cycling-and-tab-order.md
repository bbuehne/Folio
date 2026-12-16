# 0821. F6 region cycling and the Tab order

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-1nw
- **Builds on:** [ADR 0123](0123-editor-keyboard-forwarding-and-view-zoom.md) (keys forwarded from the page),
  [ADR 0136](0136-editor-keys-for-the-shell-and-focus-return.md) (focus across the WebView2),
  [ADR 0406](0406-html-tab-layout-and-keys.md) (the isolated HTML view), [ADR 0815](0815-accessibility-rules-enforced.md)
  (menu access keys)

## Context

A keyboard user (or a screen reader user) needs a quick way between the parts of a window. Tab works, but walks every
control, and inside Monaco Tab inserts a tab character until Ctrl+M (Monaco's tab-focus mode) is on. Windows apps (Explorer,
Edge, Visual Studio, Office) use F6 and Shift+F6 to move between panes. Folio had neither.

The window mixes WPF regions (folder tree, Find in Files, tab strip, banners) with two kinds of web content: the editor page
(bridge v1: Monaco, preview, outline, What changed bar) and, for HTML tabs, the isolated HTML view, which must never get the
bridge (ADR 0400, 0406).

## Decision

**Commands.** `window.focusNextRegion` "Focus Next Region" (F6) and `window.focusPreviousRegion` "Focus Previous Region"
(Shift+F6), category Window, in the registry, so they are listed in the palette with their keys and get a window key binding.
They are in the Window menu next to Next Tab and Previous Tab as "Focus Next Re_gion" and "Focus Pre_vious Region" (G and V
were free there; access keys stay unique, ADR 0815).

**Regions and order.** The order is the window's reading order, top to bottom and then left to right, which is also the order
Tab walks:

1. Window banner: the recovery notice or the default-app offer, while one is shown (its first button). Amended by ADR 0826:
   the update download bar is part of this region too (default-app offer, recovery notice, then the download bar).
2. The left pane: Find in Files while it is open (its query box), otherwise the folder tree while a folder is open (its
   selected row, else its first row). They share the pane, so only one is ever a region.
3. The tab strip: the selected tab's header.
4. The change banner of the active tab ("changed on disk", SPEC 5.4), while it is shown (its first button).
5. The editor page, in its own order: the What changed bar (ADR 0356) while shown and not hidden behind a diff (its What
   changed button); the editor (Monaco, or the diff view while it is open); the preview pane (the `role=region` "Preview",
   already a tab stop); the outline panel while it is open (the current heading, else the first, else its Hide button).
6. For an HTML tab, the isolated HTML view is the preview region. It is drawn to the right of the whole editor page, outline
   included, so it ranks last. An HTML tab's page lays out as Raw (ADR 0406); in Rendered mode the page has no width and
   its regions are not shown.

Only shown regions count; the cycle wraps at both ends. A region that was focused and closed meanwhile (a dismissed banner,
a closed outline) counts from its place in the order. The view toolbar and the status bar are not regions: they are a few
buttons each and Tab reaches them; F6 from one of them goes to the first (or, with Shift+F6, the last) region.

The order logic is pure and lives in the view models (`Folio.ViewModels.Focus.FocusRegions`: `Visible`, `Next`, `LayoutOf`),
so it is unit tested without a window. The shell (`MainWindow.Regions.cs`) only finds where the keyboard is and moves it.

**How F6 reaches the host from each place.**

- A WPF element: the window key binding made from the default gesture (ADR 0064).
- The editor page: the shell takes F6 and Shift+F6 in the page's `AcceleratorKeyPressed` handler (amendment below):
  `EditorKeyRouter` returns `KeyRoute.ShellCommand` for a command bound to them, `EditorKeyboard.CommandRequested` hands the
  id to `WindowEditorHost`, which runs it with the argument `FocusRegions.TakenFromPage` (from the page, region unknown), and
  the move asks the page with `view.regions` where its keyboard is (`focused`).
  The page-side path stays as written first, for any host where the page does see the key: the host lists every gesture
  with Ctrl or Alt, or any function key, in `bridge.hello.forwardedShortcuts` (`EditorShortcuts.FromCommands`, ADR 0123);
  the page's capture-phase router sends `command.invoke` before Monaco sees the key, and for the two region commands adds
  `args: { from: <region> }` naming the page region of `document.activeElement` (`page` when it is in none).
- The isolated HTML view: its `AcceleratorKeyPressed` handler already takes every registry gesture (ADR 0406,
  `HtmlViewKeys`) and raises `CommandRequested`. `WindowEditorHost.OnHtmlCommand` now passes the argument
  `FocusRegion.Preview` for the two region commands (and nothing for others, as before). No bridge is involved.
- The menu and the palette: no argument; the move runs at Background dispatcher priority, after the menu or palette has
  given the keyboard back (ADR 0136), and starts from WPF focus. Focus in the editor page is resolved with `view.regions`.

**Bridge (M8, additive).** Two host-to-page messages, generated from `protocol.ts` by `gen:bridge` like every message:

- `view.regions` (request, timeout 2 s) `{docId}` answers `{regions: PageRegion[], focused?: PageRegion}`, with
  `PageRegion = 'whatChanged' | 'editor' | 'preview' | 'outline'`. Without an answer (no page, an older page, a timeout,
  `not_found`) the host uses the regions the view mode implies (`DefaultPageRegions`).
- `view.focusRegion` (event) `{docId, region}`: the page focuses that region. The host first gives the page the system
  focus (`EditorWebView.FocusPage`). A region that is not shown is ignored.

An older page answers `view.regions` with `unknown_type` and ignores `view.focusRegion`: F6 then still reaches the page and
the editor, only not the page's inner regions.

**UIA.** Every target has a name: the tree "Files", the tab item (the document title), the Find in Files query box "Find",
banner buttons, the page's preview region "Preview", the outline's heading buttons in the list "Headings" inside the panel
"Outline", the What changed button, the HTML view "Rendered HTML document", and Monaco's own editor label.

**Tab order.** The status bar was declared before the content in the window's DockPanel, so Tab reached its buttons
(zoom, encoding, line endings) before the sidebar, tabs and editor, although it is drawn at the bottom. The content and the
status bar now sit in a two-row grid with the status bar second. The rest of the order follows the element tree and was
already the reading order: banners, view toolbar, sidebar header buttons, tree (or Find in Files), tab header, change
banner, editor page, HTML view, status bar. The menu bar is not in it, and the editor page needed a fix (second amendment). Inside the page: What changed bar, Monaco (Tab leaves it only
with Ctrl+M), the splitter, the preview, the outline. Tabbing into the page gives back the page element that had the keyboard
last (ADR 0136); that is unchanged.

## Consequences

- F6 / Shift+F6 work from every region, WPF or web, and the HTML view stays bridge-free.
- The region order logic has unit tests; the WPF part (finding and focusing elements) can only be checked with real focus, by
  the opt-in `RegionFocusTests` (`FOLIO_REAL_FOCUS_TESTS=1`, set only in CI's UI test step). It takes the foreground and types,
  which no default test may do on a machine someone works at (ADR 0114).
- Bridge v1 gains two M8 messages; the catalogue, schema, generated C#, golden envelopes and ARCHITECTURE 6.6 list them.

## Amendment: the shell takes F6 from the editor page (CI run 49063507856)

The first version relied on the page seeing F6. CI's real-focus test (`RegionFocusTests`) went tab header to editor (the
window key binding, then `FocusPage` and `view.focusRegion editor`), and the next F6, pressed in Monaco, left the keyboard
there. Evidence:

- The page side works without OS focus: `tests/e2e/focusRegions.spec.ts` (Edge, built page) shows F6 in Monaco sends
  `command.invoke {window.focusNextRegion, from: editor}` and inserts nothing, and `view.focusRegion preview` puts
  `document.activeElement` in the preview (also the outline and back to the editor).
- The host path the editor step used (`FocusPage`, then `view.focusRegion`) worked with real focus in the same CI run.
- WebView2 lists F6 and Shift+F6 as Focus Next/Previous Pane, "supported in windowed hosting mode" (Browser features,
  keyboard shortcuts). They are not among the keys `AreBrowserAcceleratorKeysEnabled = false` turns off. Folio hosts the page
  windowed, and `EditorKeyRouter` let the browser have the key (`KeyDecision.Page`).

So the key most likely never reached the page's `keydown` listener under real input. This is inferred from the three points
above, not seen directly: posted and CDP-sent keys do not go through the browser's accelerator handling (EditorFocusTests),
so no local test can show it. The fix does not depend on which part dropped the key. The shell now takes F6 and Shift+F6
in `AcceleratorKeyPressed` (marked `Handled`, so the page never sees them and a command never runs twice) whenever a
command is bound to them. It runs that command from the page with no region named, and the move asks the page for
`focused`. The opt-in `RegionFocusTests` on CI is the check with real keys.

## Amendment 2: Tab into the editor page; the menu bar leaves the Tab cycle (CI run 49069739111)

With real focus, Tab from the tab header skipped the selected tab's content and went to the status bar, then wrapped
through the menu bar, the view toolbar and the sidebar header buttons. The first reading of the Tab order followed the
element tree and missed two things.

- **The page was skipped.** WPF's Tab navigation reaches the editor's `WebViewHostWindow` (an `HwndHost`) and calls
  `IKeyboardInputSink.TabInto`. If that returns false, WPF moves on to the next element. `HwndHost` returns false unless
  `TabIntoCore` is overridden. The WPF WebView2 control overrides it, but our own host did not. Evidence:
  `EditorTabOrderTests` runs WPF navigation (`MoveFocus` Next from a tab header, Previous from a button below) in a tab
  control laid out like the shell. Without the override, `TabInto` returned false and navigation never entered the host.
  With it, both directions enter. `EditorFocusTests.Tab_into_the_host_window_gives_the_page_the_keyboard` shows the real
  page then has focus. Fix: `WebViewHostWindow.TabIntoCore` takes WPF focus and raises `FocusEntered`, so the page gets
  `MoveFocus(Programmatic)` and its last focused element (ADR 0136) from either direction. Leaving the page was already
  handled (`MoveFocusRequested`, Next or Previous, moves WPF focus on). folio-hi5 still tracks whether Tab and Shift+Tab
  should go to the page's first and last element instead (`MoveFocus` Next and Previous).
- **The menu bar.** Its top-level items were Tab stops. In Windows apps the menu bar is reached with Alt, F10 or an access
  key, not with Tab, and Folio supports all three, from the editor page too (ADR 0136). `MainMenu` now has
  `KeyboardNavigation.TabNavigation="None"`.
- **The toolbars stay in the cycle.** The view toolbar's mode buttons are reachable by Tab between the banners and the
  sidebar, and the sidebar header buttons (Find in Files, New File, New Folder, Refresh, Collapse All) belong to the folder
  tree region. That is how `MainWindow.ShellRegionOf` already treats them (the `Sidebar` region). The opt-in test's
  `RegionOf` now maps the `WorkspaceSidebar` automation id to FolderTree as well.
- The tab header's close button was not a stop in CI's trail either: Tab went from the tab header straight on. Why was
  not investigated. Ctrl+W and the middle click close a tab, so this stays as it is.
## Revisit

- Whether Tab into the editor page should go to its first element rather than the last focused one (as a browser does).
  ADR 0136 chose restoring; F6 now covers "go to the editor". Changing it needs real-focus checks.
- F6 from the view toolbar goes to the first region rather than the left pane; acceptable while the toolbar is not a region.

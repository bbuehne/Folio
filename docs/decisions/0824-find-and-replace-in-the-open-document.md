# 0824. Find and Replace in the open document, in every view

- **Status:** Accepted (revisit)
- **Date:** 2026-12-14
- **Task:** folio-6ov
- **Builds on:** [ADR 0025](0025-keybindings-owned-by-core.md) (commands and key bindings), [ADR 0136](0136-editor-keys-for-the-shell-and-focus-return.md)
  (editor keys for the shell), [ADR 0406](0406-html-tab-layout-and-keys.md) (keys in the HTML view), [ADR 0400](0400-html-view-own-environment-thread-and-lockdown.md),
  [ADR 0407](0407-remote-content-public-addresses-through-a-host-proxy.md) and [ADR 0820](0820-html-view-chromium-connects-nowhere.md)
  (the HTML view: no bridge, no script of Folio's in user content), [ADR 0821](0821-f6-region-cycling-and-tab-order.md)
  (regions, `args.from`), [ADR 0016](0016-non-round-trip-files-read-only.md) and [ADR 0180](0180-read-only-attribute-is-file-state.md)
  (read-only documents)

## Context

Owner request (2026-12-14): "We need search and maybe even search and replace in Folio. I just went to search for text and was
surprised that we had forgotten that."

What already worked (Playwright, `findBaseline.spec.ts`, against the build before this change): in Raw and Split, Ctrl+F and
Ctrl+H reached Monaco, which opened its own find and replace widget; Replace All was one undoable edit sent to the host as
`doc.changed`. Nothing searched the rendered view, the HTML view, or worked from the shell (tree, tab strip, menus, palette).

## Decision

### Commands, keys and the Edit menu

- Four commands in the Search category (`SearchCommands`): **Find** `search.find` (Ctrl+F), **Find Next** `search.findNext` (F3),
  **Find Previous** `search.findPrevious` (Shift+F3), **Replace** `search.replace` (Ctrl+H). They are in the Command Palette and
  in a new **Edit** menu (Find, Find Next, Find Previous, Replace, separator, Find in Files). Find in Files moved there from the
  File menu, where it had no better home; the Edit menu is where Windows users look for Find. (Judgment call; SPEC names no menu.)
- Ctrl+F and Ctrl+H were listed as "the editor's own keys" by a test. They are now the commands' keys, and in the editor the commands
  open Monaco's own widget, so the editor behaves as before. The test was changed to say so.
- As every command with a Ctrl or function-key gesture, the keys are forwarded by the editor page (`EditorShortcuts`), taken by the
  HTML view (`HtmlViewKeys`, so the browser's own find bar never opens) and bound on the window (tree, tab strip). The shell's key
  router (`EditorKeyRouter`) still takes nothing with Ctrl, nor F3: F6/Shift+F6 (ADR 0821) are unchanged.
- The page adds `args.from` (the focused region, as for F6) to the find commands, and the HTML view passes `FocusRegion.Preview`,
  so the command knows which view the key was pressed in.

### Which view a command acts on (`DocumentFind.Resolve`)

- Replace always edits the source in Monaco. In Rendered view it first switches the tab to Split, so the edited source is visible;
  the page seeds Monaco's widget with the find bar's query when the bar is open.
- Raw: the editor. Rendered: the rendered view. Split: the view the key was pressed in; from the menu, palette or a window key
  binding, the view that had the keyboard last (the page remembers it for its own panes; for an HTML tab the shell notes when the
  editor page or the HTML view takes the keyboard). An open diff counts as the editor (its modified side).
- The host sends `editor.action` `"<verb>:<pane>[:<query>]"` (`find`, `findNext`, `findPrevious`, `replace`; pane `editor`,
  `preview` or empty for "the page decides"). No bridge schema change.

### Monaco

`editor.trigger` with the pinned Monaco 0.58.0 action ids (read from `findModel.js`): `actions.find`,
`editor.actions.findWithArgs` (`searchString`), `editor.action.startFindReplaceAction`, `editor.action.nextMatchFindAction`,
`editor.action.previousMatchFindAction`. Replace runs through Monaco's own widget, so Ctrl+Z undoes it and the normal save path
saves it. Read-only documents: Replace is disabled (the menu item's tooltip says "Replace is not available: this document is
read-only."), Find works.

### The rendered view's find bar (Markdown, CSV and TSV)

- `src/find/`: `textSearch.ts` (pure matching: literal text, case, whole word with Unicode letters, white-space runs match any
  white space, matches never cross blocks), `previewFind.ts` (walks the preview's text nodes, highlights with the CSS Custom
  Highlight API, never changes the document), `findBar.ts` (the bar), `findCommands.ts` (routing), `editorFind.ts` (Monaco).
- The bar sits in a zero-height sticky dock at the top right of the preview: text box, count ("3 of 12", "No results", "10000+"),
  Previous, Next, Match case, Whole word, Close. Enter / Shift+Enter move with wrap-around; Esc closes, clears every highlight and
  gives the keyboard back to the preview. It is a `role="search"` landmark; the count is a polite live region.
- A re-render while the bar is open (an agent rewrote the file, a host edit) keeps the query and recounts (MutationObserver,
  80 ms debounce, no scrolling). Opening another document closes the bar.
- Limits: diagrams and other SVG are not searched; KaTeX is searched through its visible HTML (the MathML copy is skipped), so a
  formula matches only as its glyphs read; the bodies of closed `<details>` are skipped; a CSV table searches the rows it has
  rendered; at most 10,000 matches are counted (the count then reads "10000+").

### The HTML view

The view stays without a bridge and without any Folio script in the user's document. The bar is WPF, docked above the page
(`HtmlPreviewView.Find.cs`, state in `HtmlFindViewModel`), and finding is WebView2's own Find API (`CoreWebView2.Find`,
`CoreWebView2Environment.CreateFindOptions`; stable since SDK 1.0.3405.78 / Runtime 139, the pinned SDK is 1.0.4370.26) with
`SuppressDefaultFindDialog = true` and `ShouldHighlightAllMatches = true`. Counts come from `MatchCountChanged` and
`ActiveMatchIndexChanged`. A Runtime without the API makes the bar say so; Raw and Split can still search the source. After each
load the open bar searches again with the same query and options. No Beads issue was needed: the API is stable in the pinned SDK.

## Consequences

- Alt+E now opens the Edit menu from the editor page (menu access keys are taken by the shell, ADR 0136). Monaco has no default
  Alt+E binding. As before this change, Monaco's find widget shortcuts Alt+C and Alt+R work, but Alt+W (whole word) opens the
  Window menu; the widget's button still works.
- The HTML view's bar is WPF, so it is a row above the page rather than an overlay (WebView2 is an HWND; WPF cannot draw over it).
  It is a named group for UI Automation, not a "search" landmark (WPF has no landmark property).
- Not verified on this machine: real keystrokes through WebView2 (Ctrl+F, F3 pressed in Monaco or the HTML view with a real
  keyboard), and keyboard focus moving into the HTML find bar's text box (needs real focus). The page side is covered by
  Playwright with real key events in Edge; the HTML view's Find API by an App.Wpf test against the installed Runtime.

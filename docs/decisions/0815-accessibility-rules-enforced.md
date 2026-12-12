# 0815. Accessibility rules the tests enforce, and what may be exempted

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-8gx.2 (M8 accessibility pass). Amends ADR 0264 (the light Shiki theme).

## Context

SPEC 8 asks for keyboard navigation everywhere, UI Automation names, screen-reader-friendly rendered HTML and a complete
command palette. Until now each feature had its own spot checks; nothing failed the build when a nameless button, a
duplicate AutomationId, a low-contrast colour or an unlisted shortcut appeared. Two limits on the machine shape what can
be tested: UI tests must never take focus (ADR 0072, ADR 0114), so real Tab/F6 presses cannot be sent; and Windows
settings must not be changed, so a Windows high contrast theme cannot be switched on.

## Decision

**Shell windows (FlaUI, `tests/Folio.UiTests/UiaAudit.cs`, `AccessibilityAuditTests`).** A walk of the control view of
every window that can be opened without real input fails on:
- an interactive element (Button, ComboBox, CheckBox, Edit, MenuItem, TabItem, ListItem, TreeItem, Hyperlink,
  RadioButton, Slider, SplitButton) with an empty Name;
- an AutomationId that occurs twice in one scope. A scope is the window, or the nearest repeated item (ListItem,
  TreeItem, TabItem, DataItem), so the parts of two tabs may share ids, and so may two tabs (`DocumentTab`);
- an enabled, visible interactive element that is not a keyboard focus target, unless the keyboard reaches what it does
  another way. The exceptions are listed by AutomationId, each with its reason, in `UiaAudit.KeyboardByOtherMeans`:
  scroll bar buttons (arrow and page keys), tree expanders (Left/Right, +/-), caption buttons (Alt+Space), a tab's close
  button (Ctrl+W) and a number field's spin buttons (Up/Down in the field);
- a menu item without an access key, or two siblings with the same one. `MenuAccessKeyTests` checks every menu in the
  shell's XAML too, the folder tree's context menu included (the UI tests cannot open it without a right-click).

The walk never enters a WebView2 (folio-72m.35): the pages inside are checked by axe-core instead.

Covered: main window (folder tree, Split view, external change banner, an HTML tab in Rendered view, Find in Files),
the File, View and Window menus and the Export submenu, the 8 Settings pages and the search results, the Welcome, the
command palette, Go to File and a prompt (New File).

**Command palette.** Every menu command is in the palette with the shortcut the menu announces (UI test), and the
palette lists every registry command by construction (ADR 0165). Shortcuts that work in one part of the window only
are declared on the command as `ScopedGesture` plus `GestureScope` and shown as "F2 (in the folder tree)"; the
folder tree's key bindings are built from them, so the palette and the keys cannot drift apart.

**Rendered pages (Playwright + axe-core 4.14, `tests/e2e/a11y.spec.ts`).** Tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`,
`wcag22aa` and `best-practice`, with no rule turned off globally. The pages checked are: every Markdown fixture rendered,
the CSV and TSV tables, Split view with the outline, the What changed bar and the diff view, the Explorer preview page
and the empty editor. Each runs in the light, dark and highContrast themes.
- *Exemption for user content:* a `color-contrast` finding is ignored only when the element's own inline `style` sets a
  colour, because that colour is the author's (raw HTML in a document). Nothing Folio styles may fail.
- *Forced colours:* Chromium's `forced-colors: active` emulation is used instead of a Windows high contrast theme.
  Under it axe-core reports the author colours, not the forced system colours that are painted (getComputedStyle
  returns the forced ones), so in that one test `color-contrast` is off and replaced by a check that computes the
  contrast of links, buttons, alert titles and code tokens from their computed colours against the pane background (at
  least 4.5:1). This shows Folio's CSS does not fight forced colours; it is not a check of a real Windows high contrast
  theme.

**Fixes this record keeps in place.**
- The preview pane is a tab stop (`tabindex=0`, with a focus-visible outline) so keyboard users can scroll it
  (axe `scrollable-region-focusable`).
- Vega's unnamed `graphics-symbol` marks lose the role, so they no longer read as images without a name. Named marks
  keep theirs.
- Footnote back-reference links are underlined (WCAG 1.4.1).
- Light theme warning colour is `#8a5c00` (5.2:1 on its tint, was GitHub's `#9a6700` at 4.4:1).
- **Amends ADR 0264:** the light code theme is Shiki's `github-light-default`. `github-light` measured 4.3:1 for keywords
  on the code background.
- The outline toggle is 24 px high (WCAG 2.2 target size), and the What changed bar stays clear of it.
- Monaco 0.58's diff editor clears both inner editors' `ariaLabel` on every options pass (`diffEditorEditors.js`
  `_updateAriaLabel`), so `DiffView` puts its labels back whenever the option changes ("On disk (left, read-only)",
  "Your buffer (right)"). Revisit when Monaco is upgraded.
- Theme template parts that ship without a name are named by a class handler (`Controls/TemplatePartNames`), so the
  theme's templates are not copied: the scroll bar's buttons by their command or part name, and the tree item expander
  as "Expand or collapse". It is wired to `SizeChanged`, because `Loaded` never reaches class handlers of template parts.
  The scroll bar and the tree item also name their parts, because a part laid out at zero size raises no `SizeChanged`.

## Consequences

- A new nameless control, duplicate id, unreachable control, clashing access key, Folio-owned contrast failure or menu
  command missing from the palette fails a test.
- Not covered: real keyboard focus order (Tab and Shift+Tab across regions, F6), which needs a foreground window.
  folio-1nw adds region cycling and a test that can take focus in CI. No screen reader was run (folio-t6l).
- An exemption is added by AutomationId with a reason, or for author colour only. A new axe rule turned off needs a
  comment and an amendment here.

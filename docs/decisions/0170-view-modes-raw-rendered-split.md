# 0170. View modes Raw / Rendered / Split: the host owns the mode, the page lays out

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

SPEC 5.2: three modes per tab (Raw, Rendered, Split side by side), Ctrl+Shift+V cycles, toolbar buttons, the mode is
restored with the session (SPEC 5.1). ARCHITECTURE 6.8 listed `view.setMode` (H->W, M2). By the end of M1 the view
models already had `ViewMode`, per-format availability (ADR 0063, 0200), the commands `view.raw|rendered|split|cycle`
(Ctrl+1/2/3, Ctrl+Shift+V), the View menu and the session field `viewMode`; only the raw editor had content. This task
(folio-7aq.13) adds the missing page layout, the bridge message, the toolbar and the tests. The preview content is
not part of it: the Markdown pipeline is folio-7aq.4 and live preview with scroll sync is folio-7aq.14.

## Decision

**Who owns the mode.** The host. `DocumentTabViewModel.ViewMode` is the one state; Core persists it in the session (not
in the page's `viewState` blob). The page never decides a mode and never reports a change of it; it only lays itself
out. `view.state.viewMode` carries the mode the page currently shows (informational, so the field is no longer a
hard-coded `raw`); Core does not read it back, and the page ignores `doc.open.viewState.viewMode`, so a stale blob can
never override the tab's mode.

**Protocol.** New H->W event `view.setMode` `{docId, mode: "raw"|"rendered"|"split"}`, milestone `M2` (the `Milestone`
type gained `'M2'`; C# `Milestone.M2` is generated). Protocol v1 stays compatible (ADR 0045 to 0049): it adds a
message type and changes no existing one; host and page also ship from one build id (ADR 0133). Source
of truth is `protocol.ts`; `Bridge/Generated/*.g.cs` and `bridge.schema.json` were regenerated with
`pnpm --dir src/Folio.Web run gen:bridge`; golden `tests/bridge-contract/valid/view.setMode.event.json` was added.

**When the host sends it** (`BridgeSession`): on every change of `DocumentTabViewModel.ViewMode` while the document is
open, and right after every `doc.open` completes, `raw` included (a restored tab, a resync reopen, a renderer-crash
reload). **Amended at merge (orchestrator review):** the first version skipped `raw` after an open because a fresh page
starts in raw, but the page keeps its mode across a `doc.open` of the same page, so a tab switched back to raw while a
reopen was in flight stayed rendered. One extra small message per open is the cost. A stale `docId` is ignored by the
page, like `view.reveal`. A tab whose format offers only Raw only ever sends `raw` (ADR 0063).

**Page layout** (`src/Folio.Web/src/views/viewLayout.ts`, `views.css`): `#app` holds `#folio-editor` (Monaco),
`#folio-splitter` and `#folio-preview`, laid out as a flex row. Raw shows the editor pane, Rendered the preview pane,
Split both with a draggable splitter (pointer drag, plus Left/Right/Home/End/Enter on the focused separator; the
share is clamped to 15%..85% and starts at 50%). Panes are hidden with the `hidden` attribute, never removed, so the
Monaco instance, its model, undo stack and selections survive every switch. `#app` carries
`data-folio-view-mode` for tests and Folio.Snap. The split ratio is page state only; it is not persisted
(revisit with scroll sync, folio-7aq.14, if the owner wants it remembered).

**The preview seam.** `#folio-preview[data-folio-preview-root]` is an empty, `role=region` container. Nothing renders
into it yet: Rendered mode today shows an empty pane, and Split shows the editor next to an empty pane. This is
honest, not a placeholder implementation: folio-7aq.4 and folio-7aq.14 fill the seam; folio-7aq.17 (CSV) and the HTML
preview task do the same for their formats. HTML and CSV/TSV tabs already offer Rendered and Split (ADR 0063) and will
show the same empty pane until those tasks land. The page does not send `view.ready` for the `preview` surface yet.

**Which modes apply** is unchanged from ADR 0063 and 0200: Markdown, HTML and CSV/TSV offer all three; plain text,
code, JSON/YAML and LaTeX offer Raw only. For those the three commands and the toolbar buttons are disabled (the
toolbar stays visible so the layout does not jump), and Ctrl+Shift+V is disabled too.

**Keyboard.** Ctrl+Shift+V is a registry command with a default gesture, so it is in the forwarded-shortcut table of
`bridge.hello` as `Ctrl+Shift+KeyV` (ADR 0025, 0123). The page's capture-phase `keydown` listener swallows it
(`preventDefault` and `stopImmediatePropagation`) before Monaco sees it, so it cannot paste as plain text; the WebView2
accelerator router (ADR 0136) leaves every Ctrl chord to the page. Tests cover the table (ViewModels), the page router
(Vitest) and the toolbar/menu (FlaUI). A real Ctrl+Shift+V key press inside Monaco in the running app is not covered
by an automated test (the UI tests drive UI Automation patterns, ADR 0072) and is listed as unverified.

**Toolbar.** A `Region` under the menu with three `ModeToggleButton`s bound to the same registry commands as the View
menu (`Tag` = command id, AutomationId `Toolbar_view.raw` etc.), shown when a tab is active. The button's checked state
follows the tab's `ViewMode` (one-way binding) and is never flipped by a click. The command runs from `OnToggle`
rather than `ButtonBase.Command`, because UI Automation's Toggle pattern calls `OnToggle` directly and raises no click;
a mouse click reaches `OnToggle` too, so the command runs once either way.

## Consequences

- folio-7aq.14 renders into `#folio-preview` and can read the mode from `data-folio-view-mode`; it needs no new bridge
  message to know when the preview is shown.
- The mode is applied after `doc.open`, so a restored Rendered tab flashes the raw editor for the time of one bridge
  message. If that is visible in practice, send the mode inside `doc.open` (an optional field) as a later amendment.
- Focus is not moved on a mode change: after a toolbar click the focus stays on the button, after Ctrl+Shift+V it
  stays in the editor (which is hidden in Rendered mode, so focus falls to the page body). Moving focus to the visible
  pane is left to folio-7aq.14, where the preview becomes focusable.
- The status bar still shows the mode name (`StatusViewMode`).

## Alternatives considered

- **Mode in `doc.open` only:** needs a re-open (and a model rebuild) for every switch. No.
- **A second WebView2 for the preview:** the Markdown preview is the app's own page (ARCHITECTURE 1.2); only user HTML
  gets an isolated WebView2. No.
- **Native WPF splitter and two WebViews per tab:** doubles WebView2 cost per tab (ADR 0130 caps live editors) and
  splits scroll sync across processes. No.
- **Removing the Monaco container in Rendered mode:** loses undo history and selections. No.

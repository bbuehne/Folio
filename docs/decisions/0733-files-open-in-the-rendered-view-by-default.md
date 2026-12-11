# 0733. Files open in the rendered view by default (`view.defaultMode`); a line reveal shows the editor

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-4x5.15 (owner request 2026-12-11: "I'd like Folio to default to 'rendered' view.")

## Context

Until now every file opened from disk started in Raw (`DocumentTabViewModel`'s `viewMode = ViewMode.Raw` default); only
session restore kept a tab's saved mode (ADR 0170). Folio's top job is being a window onto files agents rewrite (SPEC 1), and
the owner reads them rendered. SPEC 5.2 defines the three modes but not which one a new tab starts in.

## Decision

**Setting.** `view.defaultMode`: `raw` | `rendered` | `split`, default **`rendered`** (`FolioSettings.View.DefaultMode`, enum
`DefaultViewMode` in Core, which cannot reference the view models' `ViewMode`). Read and written like every other enum key
(case-insensitive, lower case on write; an unknown value falls back to the default with a diagnostic; JSON `null` is an absent
key, as for every setting). Settings window: General > "Open files in" (`Setting_DefaultViewMode`, hint
`Setting_DefaultViewModeHint`). **An existing settings file without the key gets `rendered`.** This is intended: the owner
asked for the new default, so it is not a migration that preserves the old behaviour. Anyone who wants the old behaviour sets
"Raw (editor only)".

**Which tabs it applies to.** Every route that opens a file from disk ends in `WindowViewModel.LoadIntoNewTabAsync` (found with
`graphify query` and by following every caller of `OpenDocumentAsync`): File > Open, recent files, command line, a second launch
and the instance pipe (`OpenPathsAsync`), drag and drop, Quick Open, the workspace tree, Find in Files results, link navigation
(`OpenLinkedDocumentAsync`), `folio mcp open` / display `open`, automation `openWindow`. The tab is created there with
`OpenViewMode.ForOpenedFile`:

- a format without a rendered view (plain text, code, JSON/YAML, LaTeX, unknown extensions) opens **Raw**, whatever the setting
  (Rendered and Split both fall back to Raw; there is no nearer mode, because these formats offer only Raw, ADR 0063, 0200);
- a Markdown or CSV/TSV document whose text is above `largeFile.previewThresholdBytes` (UTF-8 bytes, the page's rule) opens
  **Raw**: its preview pane would only say the preview is off, so Rendered would show nothing but that notice and Split half of it.
  The host counts the text as loaded (CRLF counts two bytes) while the page counts its LF text, so a file within a few bytes per
  line of the limit may open Raw although the page would still render it; it can be switched with Ctrl+2;
- HTML follows the setting with no size rule: the isolated HTML view (ADR 0404) has no preview limit. Note that Rendered runs the
  page's scripts at once when `html.scriptsEnabledByDefault` is on (the default, SPEC 5.6); this was already true of a tab
  switched to Rendered, and the per-document "Disable scripts" toggle is unchanged;
- otherwise the setting.

Not affected: a path that is already open (its tab is activated and keeps its mode); tabs restored from the session or hot exit
(their saved mode, `CreateRestored*`); new untitled documents (Raw: an empty Markdown document has nothing to render, and a new
document is for typing); reload, external-change reload and Reopen with Encoding (same tab, same mode); tabs moved or torn off
between windows. A change of the setting applies to the next open, never to tabs already open.

**An explicit mode wins.** Callers that ask for a mode set it after the open: automation `openWindow.viewMode` (and so
Folio.Snap manifests' `viewMode`), display `open --view` / the MCP `open` tool's `viewMode`, the view commands (Ctrl+1/2/3,
Ctrl+Shift+V). Snap shots without `viewMode` now show the default (Rendered for Markdown).

**Line reveals.** Revealing a line needs the editor: in Rendered the editor is hidden, so `view.reveal` would move an invisible
caret. `DocumentTabViewModel.ShowEditorForReveal()` switches a tab showing only Rendered to **Split** (Raw and Split are kept),
and every line reveal calls it: Find in Files results (as ADR 0506 already did), `--line N` from the command line / second launch
/ pipe, display `open --line` when no view mode was asked for, and display `reveal` (it takes no view mode). Split rather than
Raw keeps the owner's reading view on screen next to the revealed line; it is the same rule Find in Files already used, so all
line reveals now behave alike. When a caller asks for both a mode and a line (`open --view rendered --line 40`), the asked-for
mode wins and the reveal goes to the hidden editor, as before. A heading fragment (`other.md#setup`, ADR 0284) is not a line
reveal: the page scrolls the preview to the heading, so link navigation stays Rendered.

## Consequences

- Tests: Core `ViewSettingsTests` (default, absent key, values, invalid values, write and read back, refused value); ViewModels
  `DefaultViewModeTests` (each format and setting, the preview limit, live setting changes, already-open tabs, untitled, every
  open route, restore keeps saved modes, explicit mode, `ShowEditorForReveal`), `SettingsViewModelTests`,
  `FindInFilesViewModelTests`; App.Wpf `SettingsWindowLoadTests`; FlaUI `DefaultViewModeTests` (a Markdown file opens rendered).
  Existing tests that were about raw-view behaviour now set Raw explicitly (listed in the commit messages); none was weakened.
- A restored Rendered tab could briefly show the raw editor (ADR 0170 consequence); newly opened files now hit the same path.
- Revisit if the owner wants a per-format default (e.g. Split for HTML), or the page's notice for large files to offer
  "show the editor" instead of the host choosing Raw.

## Alternatives considered

- **Raw for line reveals.** Hides the rendered view the owner asked for; Split shows both. No.
- **Changing the mode inside `RequestReveal` itself.** Would override a mode a caller asked for in the same request. No.
- **Keeping Raw for files without the key (a migration).** Contradicts the owner's request. No.

# Settings redesign: proposal for owner approval

- **Beads:** folio-5l5 (M8). **Status:** Approved by the owner (decisions q18 to q22 below) and built in folio-5l5: ADR 0808, PROGRESS M8 "Settings redesign". Sections 1 and 2 describe the window as it was before.
- **Owner feedback (2026-12-11):** "The settings page needs a redesign. It feels disorganized rather than planned."
- **Mock-up:** `settings-redesign-mockup.html` in this folder. It is one file with no external resources: open it in any browser and use the theme button at the top right. Rendered images: `settings-redesign-light.png`, `settings-redesign-dark.png`, `settings-redesign-integration-light.png`, `settings-redesign-integration-dark.png`, `settings-redesign-search-light.png`, `settings-redesign-175-light.png`.
- **Sources read:** `SettingsSchema.cs` and `FolioSettings.cs` (Core), `SettingsViewModel.cs`, `SettingsWindow.xaml`, the Welcome window, ADRs 0050, 0161, 0164, 0071, 0025, 0058, 0271, 0610, 0614, 0702, 0720 to 0736, SPEC 5.9 and 5.10, and the screenshots `docs/screenshots/m1/settings-*.png`, `m6/settings-print-*.png` and `m7/settings-*.png`.

## 1. What is there today

### 1.1 Inventory

The schema (`SettingsSchema.All`) has **30 keys**. All 30 have a control in the Settings window. The window is one scrolling column (620 x 720) with 10 headed sections, in the order below.

| # | Key | Section today | Label today | Control | Default |
|---|-----|---------------|-------------|---------|---------|
| 1 | `theme` | General | Theme | Combo: Follow Windows, Light, Dark | `system` |
| 2 | `view.defaultMode` | General | Open files in | Combo: Rendered, Split (...), Raw (...) | `rendered` |
| 3 | `autoReloadWhenClean` | General | Reload files automatically when they change on disk and have no unsaved edits | Check box | `true` |
| 4 | `hotExit` | General | Keep unsaved changes when Folio quits and restore them (hot exit) | Check box | `true` |
| 5 | `updates.checkOnStartup` | General | Check for updates when Folio starts (contacts GitHub; installed copies only) | Check box | `true` |
| 6 | `editor.zoom` | Accessibility | Content zoom (percent) | Text box, 25 to 500 | `1.0` (100%) |
| 7 | `display.interfaceScale` | Accessibility | Interface size | Combo: 100, 125, 150, 175, 200% | `1.0` |
| 8 | `display.followWindowsTextSize` | Accessibility | Also follow the Windows text size (Settings, Accessibility, Text size) | Check box | `true` |
| 9 | `autosave.enabled` | Autosave | Autosave | Combo: Off (save only when I save), After a delay | `false` |
| 10 | `autosave.delayMs` | Autosave | Delay (milliseconds) | Text box, 250 to 600000 | `1000` |
| 11 | `editor.wordWrap` | Editor | Word wrap | Check box | `true` |
| 12 | `editor.minimap` | Editor | Minimap | Check box | `false` |
| 13 | `editor.lineNumbers` | Editor | Line numbers | Check box | `true` |
| 14 | `editor.fontSize` | Editor | Font size (points) | Text box, 6 to 72 | `14` |
| 15 | `markdown.allowRemoteContent` | Previews | Load remote images and other remote content in Markdown previews | Check box | `false` |
| 16 | `markdown.customCss` | Previews | Apply my preview stylesheet (styles\preview.css in the settings folder) | Check box | `true` |
| 17 | `html.scriptsEnabledByDefault` | Previews | Run scripts in HTML documents by default | Check box | `true` |
| 18 | `html.allowRemoteContent` | Previews | Load remote content in HTML documents (pages can then reach the network) | Check box | `false` |
| 19 | `print.pageSize` | Print and PDF | Page size | Combo: Automatic (...), Letter, A4, Legal, A3, A5 | `auto` |
| 20 | `print.orientation` | Print and PDF | Orientation | Combo: Portrait, Landscape | `portrait` |
| 21 | `print.theme` | Print and PDF | Colours | Combo: Always light, As shown on screen | `light` |
| 22 | `print.marginMm` | Print and PDF | Margin (millimetres) | Text box, 0 to 50 | `20` |
| 23 | `print.backgrounds` | Print and PDF | Print background colours | Check box | `true` |
| 24 | `print.headerAndFooter` | Print and PDF | Print a header (title, date) and footer (page number) | Check box | `false` |
| 25 | `largeFile.previewThresholdBytes` | Large files | Preview limit (MiB) | Text box, 0.0625 to 1048576 MiB | 5 MiB |
| 26 | `fileAssociations.markdown` | File associations | Markdown files (.md, .markdown) | Check box | `false` |
| 27 | `fileAssociations.html` | File associations | HTML files (.html, .htm) | Check box | `false` |
| 28 | `fileAssociations.askToMakeDefault` | File associations | Offer to make Folio the default for Markdown files | Check box | `true` |
| 29 | `shell.folioOnPath` | Command line | Add the folio command to my PATH | Check box | `false` |
| 30 | `shell.explorerPreview` | File Explorer | Preview Markdown files in File Explorer's preview pane | Check box | `false` |

Controls that are not settings keys:

| Element | Where today | What it does |
|---------|-------------|--------------|
| Default-app status lines, "Make Folio the default app...", "Check again" | File associations (installed Folio only) | Shows which app Windows uses for .md and .html; opens Windows' Default apps page (ADR 0735) |
| Settings file path, "Open settings.json" | Footer | Opens the file in a Folio tab |
| "Reset settings file..." | Footer, only when the file cannot be used | Moves the file to a backup, starts from defaults (ADR 0162) |
| "Close" | Footer | Closes the window (also Esc) |
| Problems banner, save-error bar | Top | `SettingsStore.Diagnostics`, refused writes |
| Interface size summary | Accessibility | "Windows text size 100% (not followed): Folio's interface is drawn at 150%." |

Things a user can configure that the window does not show:

- **Keyboard shortcuts.** ADR 0025 says keybindings live in the settings schema, but no key exists yet. Shortcuts are fixed in the command registry. Nothing in Settings lists them.
- **`styles\preview.css`.** The window has the on/off toggle but no way to open or create the file, or the folder it lives in.
- **Recent-list limits** (20 files, 10 folders). Constructor options, not settings (ADR 0058). No change proposed.
- **MCP server.** The issue text lists "MCP" among the sections. There is no MCP setting: `folio mcp` needs no configuration (ADR 0710). No change proposed.

### 1.2 Problems

1. **No plan to the order.** The sections are in the order the features were built: General, Accessibility, Autosave, Editor, Previews, Print and PDF, Large files, File associations, Command line, File Explorer. The three things that protect a user's files (reload when clean, hot exit, autosave) are split over two sections, and autosave is third while "Command line" has a section of its own for one check box.
2. **"General" is a junk drawer.** It holds the theme (appearance), the default view (opening files), file-safety behaviour (reload, hot exit) and the update check (network). Four different goals under one heading.
3. **Size settings are split and overlap.** Text size is controlled in three places with three units: Content zoom (percent, Accessibility), Interface size (percent, Accessibility) and editor Font size (points, Editor). The editor's visible size is font size times content zoom, and nothing on screen says so. The key behind "Content zoom" is `editor.zoom`, but it changes every view, not just the editor (ADR 0734).
4. **One long scroll with no navigation.** At 100% the window needs about four screens of scrolling. At 150% (screenshot `m7/settings-accessibility-150-dark.png`) the first screen shows only General and half of Accessibility. There is no search, no list of sections and no way to jump.
5. **Controls that don't fit the value.**
   - Autosave is a two-item combo ("Off (save only when I save)", "After a delay") for an on/off value, followed by a separate number field.
   - Autosave delay is typed in milliseconds (250 to 600000). People think in seconds.
   - Content zoom is a free-typed percentage, while Interface size next to it is a combo of steps, and Ctrl+= moves in steps (`ZoomLevels.Steps`). Two size settings, two kinds of control.
   - Two-option choices (orientation, print colours) are combos that hide the other option.
6. **Help text sits after a group, not with the setting.** In "Previews", one hint ("Each document can still turn scripts off...") follows four check boxes and applies to two of them. In "Print and PDF", one paragraph explains page size, orientation and colours after six controls (screenshot `m6/settings-print-light.png`). A screen reader user hears the hint only after leaving the controls it explains.
7. **Labels in different styles.** Some are nouns ("Word wrap", "Minimap"), some are whole sentences of 13 words ("Reload files automatically when they change on disk and have no unsaved edits"), some carry units in brackets ("Margin (millimetres)"), some carry conditions in brackets ("(contacts GitHub; installed copies only)"), some carry jargon in brackets ("(hot exit)").
8. **Security and appearance mixed.** "Previews" mixes the custom stylesheet (looks) with remote content and HTML scripts (privacy and safety). Turning on "Load remote content in HTML documents" lets a page reach the network; it sits one line under a cosmetic option with the same visual weight.
9. **The same thing worded two ways.** The Welcome window says "Use Folio for Markdown files (.md, .markdown)"; Settings says "Markdown files (.md, .markdown)" under a "File associations" heading. "File associations" is a developer term.
10. **Windows integration spread over three sections.** File associations, Command line and File Explorer are three headed sections for four check boxes that all change Windows for the current user. None says, at the control, that it changes the registry or PATH, and in a development build the boxes can be ticked although nothing happens ("installed copies only" is only in the hint text).
11. **A confusing negative.** "Offer to make Folio the default for Markdown files" is shown unticked in `m7/settings-default-app-light.png` directly under a "Make Folio the default app..." button. Two controls about the same thing with different meanings, one an action and one a nag preference.
12. **No reset and no "changed" marker.** The only reset is "Reset settings file...", which appears only when the file is broken. A user cannot see which settings differ from the default or put one back.
13. **Fixed 160 px label column.** Labels such as "Content zoom (percent)" crowd the control at 150% (see the m7 screenshot), and the column does not grow with the interface size.
14. **Footer takes space on every screen** for a file path most people never need, truncated to "C:\Users\...\folio-snap\8c...".

## 2. Proposed design

### 2.1 Layout

Two panes, like Windows 11 Settings and VS Code:

- **Left:** a search box, then a list of seven pages, each with an icon and a name. At the bottom: "Open settings.json".
- **Right:** the page title, then groups. Each group has a small heading and a set of rows. Each row is a "card": the label and a one-line description on the left, the control on the right. Related rows that depend on a parent (autosave delay, the default-app status) are indented under it.
- Default window size 920 x 680 (at 100%), minimum 560 x 420. The window remembers its size and position like the main window.
- Below 720 effective pixels of width (for example 920 wide at 175%), the left list collapses into a page picker at the top of the window, the way Windows Settings does.

### 2.2 Pages, groups and order

Pages are ordered by how often people visit them. Groups and rows within a page are ordered most-used first.

1. **Appearance** (icon: paint brush)
   - *Theme:* Colour theme (System, Light, Dark).
   - *Size:* Document zoom; Interface size; Follow the Windows text size (with the live "drawn at 150%" summary).
2. **Files** (icon: document)
   - *When a file changes on disk:* Reload automatically when there are no unsaved edits.
   - *Saving:* Save automatically (with the delay in seconds under it); Restore unsaved changes when Folio starts again (hot exit).
   - *Opening:* Open files in (Rendered, Split, Raw).
   - *Advanced* (collapsed): Large file limit.
3. **Editor** (icon: code)
   - Word wrap; Line numbers; Font size; Minimap.
4. **Preview** (icon: eye)
   - *Markdown:* Use my preview stylesheet, with "Open stylesheet" (creates `styles\preview.css` from a commented template if missing; new, see 2.10).
   - A pointer row: "Remote content and HTML scripts are on the Privacy and security page." (search finds them from here too.)
5. **Privacy and security** (icon: shield)
   - *Markdown documents:* Load remote images and content.
   - *HTML documents:* Run scripts; Let pages load remote content.
   - Each row says what the per-document override is ("Each document can still ...").
6. **Print and PDF** (icon: printer)
   - *Page:* Paper size (PDF only); Orientation (PDF only); Margins.
   - *Content:* Colours; Print background colours; Header and footer.
7. **Windows integration** (icon: Windows logo)
   - *Open with Folio:* Markdown files; HTML files; then the default-app status and "Make Folio the default..." button; Remind me when Folio is not the default.
   - *Command line:* Add `folio` to my PATH.
   - *File Explorer:* Preview Markdown in the preview pane.
8. **Updates and about** (icon: arrow circle, at the bottom of the list, separated)
   - Version and "Check for updates now" (runs `app.checkForUpdates`; new button, same command as the File menu).
   - Check for updates when Folio starts.
   - Settings file: the full path, "Open settings.json", "Open folder"; "Reset settings file..." when it is broken (also offered in the problems banner).
   - Keyboard shortcuts: "Show keyboard shortcuts" opens the Command Palette (see open question 3).

Why seven or eight pages rather than three: Windows and VS Code users expect a page per topic, every page fits on one screen at 100%, and a page heading tells a screen-reader user where they are. Why not more: the "Large files" and "Command line" sections had one setting each, which is what made the current window feel accreted.

### 2.3 Naming and description rules

- **Label:** what the setting does, in the user's words, sentence case, at most six words, no brackets, no units, no conditions. "Word wrap" stays; "Reload files automatically when they change on disk and have no unsaved edits" becomes "Reload automatically" under the group heading "When a file changes on disk".
- **Description:** one plain sentence under the label, at most about 20 words, for what happens and any condition ("Only in the installed Folio."). A second sentence only for a safety consequence. Units go in the control ("seconds", "%", "mm"), not the label.
- **Terms:** "Colour theme", "Document zoom" (not "content zoom"), "Interface size", "Open with Folio" (not "file associations"), "Restore unsaved changes" (with "hot exit" only in the search keywords). British/Commonwealth spelling as today ("colours", "millimetres") is kept for consistency with the rest of the shell.
- **Same words everywhere:** the Welcome window, the default-app banner and Settings use the same labels for the same keys. Labels and descriptions live in one table in the view model so both windows read them.
- **Accessible name = label; help text = description.** `AutomationProperties.Name` and `HelpText` come from the same table.

### 2.4 Controls

| Value | Control | Applies to |
|-------|---------|------------|
| On/off, takes effect at once | Toggle switch (On/Off text beside it) | All 21 booleans |
| 2 to 4 options | Radio buttons, inline | Colour theme, Open files in, Orientation, Colours (print) |
| 5 or more options | Combo box | Interface size, Paper size |
| Number with a natural step list | Combo box of steps, editable | Document zoom (the `ZoomLevels.Steps` list Ctrl+= uses; a typed value such as 115% is kept and shown as "115%") |
| Free number | Number field with the unit inside and +/- buttons | Editor font size (pt), Margins (mm), Autosave delay (seconds, 0.25 to 600), Large file limit (MiB) |
| Action | Button, right-aligned in the row, ending in "..." when it opens something outside Folio | Make Folio the default..., Check for updates now, Open stylesheet, Open settings.json |

- Toggle switches, not check boxes: Microsoft's guidance is a switch for an on/off setting that applies immediately, and every Folio setting applies immediately (ADR 0161). WPF has no ToggleSwitch control; the build would style `CheckBox` (or `ToggleButton`) with a switch template in `Themes/Shell.xaml` using Fluent brushes, so `Setting_*` AutomationIds, the Toggle pattern and the tests keep working. Whether the .NET 10 Fluent theme already ships a switch style must be checked in the docs before building; this proposal does not assume it.
- Validation stays as in ADR 0161: typing is allowed, an invalid value shows a message under the field and is not written.
- Dependent rows: the autosave delay is indented under "Save automatically" and disabled while it is off; the default-app status and button are indented under the two "Open with Folio" switches.

### 2.5 Advanced settings

Each page can end with a collapsed "Advanced" expander. Only one setting goes there now: **Large file limit** (Files). The rule for later: a setting is Advanced when changing it is rarely needed and a wrong value degrades Folio (performance limits, compatibility switches). Search always shows Advanced matches and expands the expander when one is chosen. `settings.json` remains the place for anything with no control.

### 2.6 Search and filter

- The search box is at the top of the left pane. Ctrl+F (or Ctrl+E) focuses it from anywhere in the window. Typing filters at once; Esc clears it, a second Esc closes the window.
- Matches the label, the description, the group and page names, the JSON key (`editor.zoom`, `hotExit`) and a few keywords per setting (for example "dark mode", "font", "zoom", "PATH", "registry", "hot exit", "accessibility", "text size").
- Results replace the page: rows grouped under their page name as a heading, each row fully working (change it right there). The left list shows a count beside each page with matches and dims the others.
- No match: "No settings match 'xyz'." plus "Open settings.json".
- A filter chip "Changed" shows only settings that differ from the default (VS Code's `@modified`).

### 2.7 Reset to default

- **Per setting:** a row whose value differs from the default shows a small accent bar at its left edge and a "Reset" icon button (Undo glyph, tooltip "Reset to default: Off"). The button is in the tab order only when shown. The bar's accessible equivalent is `ItemStatus` "Changed from default".
- **Per page:** "Reset this page..." in the page header. It opens a confirm dialog listing each setting that will change, from what to what, and naming any Windows change ("Folio will stop being offered for .md files"). Live apply means the reset writes once; the dialog says it can be undone by changing the settings back.
- **Whole file:** unchanged ("Reset settings file..." only when the file cannot be used, ADR 0162). There is no "reset everything" button on purpose: deleting `settings.json` does that, and a single button that unregisters file associations is too easy to press.
- Core adds `SettingsStore.ResetToDefault(params string[] keys)` so the reset removes keys from the file (the file stays minimal, ADR 0050) instead of writing default values.

### 2.8 Marking special settings

A small tag after the label, with text (never colour alone) and the same text in `HelpText`:

- **"Changes Windows"** for the three Windows integration settings. The description says exactly what (registry entries for your account only; your user PATH) and that uninstalling removes it.
- **"Installed Folio only"** replaces the tag in a development or portable-test build (`ShellIntegrationPolicy.FollowsSettings` false, `DefaultApp` null): the row is shown but disabled, with "This copy of Folio is not installed, so this does nothing here." Today the boxes can be ticked with no effect.
- **"Uses the internet"** for the update check and the two remote-content settings.
- **"Needs restart"** is defined but unused: every current setting applies live (ADR 0161, 0734). The PATH setting says "Terminals opened after this see it." rather than a restart tag.
- None of Folio's settings is machine-wide: everything is per user (HKCU, user PATH). The design says "for your account" and never "for this PC".

### 2.9 Keyboard, screen reader, themes and size

- **Tab order:** search, page list, page content top to bottom, "Open settings.json". F6 / Shift+F6 cycle the three regions. In the page list, arrow keys move and select (the content follows), Home/End jump. Ctrl+Tab / Ctrl+Shift+Tab and Ctrl+PgDn/PgUp move to the next/previous page from anywhere. Every label has an access key (Alt+letter) unique within its page.
- **Focus:** opening the window focuses the search box; switching pages keeps focus in the list; choosing a search result moves focus to that control. Focus rectangles are the Fluent ones and are never hidden.
- **Screen reader:** the page list is a List with named ListItems and a selection; the page title is a heading level 1 and group headings level 2 (`AutomationProperties.HeadingLevel`; to be confirmed available for WPF on .NET 10 before building). Each control is named by its label and described by its description. The search result count and a validation error are announced through a live region (`AutomationProperties.LiveSetting`). "Changed from default" is in `ItemStatus`.
- **Light, dark and high contrast:** only Fluent `DynamicResource` brushes, as today (ADR 0071), so Windows high-contrast themes apply. Tags and the changed-bar use text and shape as well as colour. The mock-up shows light and dark; high contrast is listed as a manual check in the build plan because no current test covers it.
- **Interface size:** the window is part of Folio's interface, so it scales with `display.interfaceScale` like every other window (ADR 0734). Rows wrap their description under the label instead of truncating; the control column has a minimum width, not a fixed label width. `settings-redesign-175-light.png` shows the collapsed layout at 175%.

### 2.10 New things this proposal adds (all small, all optional to approve separately)

- "Open stylesheet" for `styles\preview.css` (creates the file with a commented template if it does not exist; never overwrites one that exists).
- "Check for updates now" and the version on the Updates and about page (same command as the File menu).
- "Open folder" for the settings folder.
- Per-setting and per-page reset; the "Changed" filter.
- No new settings keys. No key is renamed, so no migration is needed.

## 3. Mapping: every current setting to its new place

Nothing is dropped. No key changes; only labels, positions and controls.

| Key | Today (section / label) | New page / group | New label | New control | Note |
|-----|------------------------|------------------|-----------|-------------|------|
| `theme` | General / Theme | Appearance / Theme | Colour theme | Radio: System, Light, Dark | "System" replaces "Follow Windows" as the shorter label; description says it follows Windows, including high contrast |
| `display.interfaceScale` | Accessibility / Interface size | Appearance / Size | Interface size | Combo (100 to 200%) | unchanged control |
| `display.followWindowsTextSize` | Accessibility / Also follow the Windows text size | Appearance / Size | Follow the Windows text size | Switch, indented under Interface size | summary line kept under it |
| `editor.zoom` | Accessibility / Content zoom (percent) | Appearance / Size | Document zoom | Editable combo of zoom steps | moved to the top of Size: it is the most used size setting |
| `autoReloadWhenClean` | General / Reload files automatically ... | Files / When a file changes on disk | Reload automatically | Switch | |
| `autosave.enabled` | Autosave / Autosave (combo) | Files / Saving | Save automatically | Switch | the two-item combo goes |
| `autosave.delayMs` | Autosave / Delay (milliseconds) | Files / Saving | After | Number in seconds (0.25 to 600), indented | stored in ms as today |
| `hotExit` | General / Keep unsaved changes ... (hot exit) | Files / Saving | Restore unsaved changes | Switch | "hot exit" becomes a search keyword |
| `view.defaultMode` | General / Open files in | Files / Opening | Open files in | Radio: Rendered, Split, Raw | |
| `largeFile.previewThresholdBytes` | Large files / Preview limit (MiB) | Files / Advanced | Large file limit | Number in MiB | unit unchanged |
| `editor.wordWrap` | Editor / Word wrap | Editor | Word wrap | Switch | |
| `editor.lineNumbers` | Editor / Line numbers | Editor | Line numbers | Switch | |
| `editor.fontSize` | Editor / Font size (points) | Editor | Font size | Number (pt) | description: "Document zoom also applies." |
| `editor.minimap` | Editor / Minimap | Editor | Minimap | Switch | moved last: least used |
| `markdown.customCss` | Previews / Apply my preview stylesheet ... | Preview / Markdown | Use my preview stylesheet | Switch + "Open stylesheet" button | |
| `markdown.allowRemoteContent` | Previews / Load remote images ... | Privacy and security / Markdown documents | Load remote images and content | Switch, "Uses the internet" | |
| `html.scriptsEnabledByDefault` | Previews / Run scripts in HTML documents by default | Privacy and security / HTML documents | Run scripts | Switch | own description (per-document toggle) |
| `html.allowRemoteContent` | Previews / Load remote content in HTML documents ... | Privacy and security / HTML documents | Let pages load remote content | Switch, "Uses the internet" | |
| `print.pageSize` | Print and PDF / Page size | Print and PDF / Page | Paper size | Combo | description: "Export to PDF only. Print uses the print dialog." |
| `print.orientation` | Print and PDF / Orientation | Print and PDF / Page | Orientation | Radio: Portrait, Landscape | same PDF-only note |
| `print.marginMm` | Print and PDF / Margin (millimetres) | Print and PDF / Page | Margins | Number (mm) | |
| `print.theme` | Print and PDF / Colours | Print and PDF / Content | Colours | Radio: Always light, As shown on screen | each option has its own one-line description |
| `print.backgrounds` | Print and PDF / Print background colours | Print and PDF / Content | Background colours | Switch | |
| `print.headerAndFooter` | Print and PDF / Print a header ... and footer ... | Print and PDF / Content | Header and footer | Switch | description: "Title and date at the top, page number at the bottom." |
| `fileAssociations.markdown` | File associations / Markdown files | Windows integration / Open with Folio | Markdown files | Switch, "Changes Windows" | same label in Welcome |
| `fileAssociations.html` | File associations / HTML files | Windows integration / Open with Folio | HTML files | Switch, "Changes Windows" | same label in Welcome |
| `fileAssociations.askToMakeDefault` | File associations / Offer to make Folio the default ... | Windows integration / Open with Folio | Remind me when Folio is not the default | Switch, indented under the status | reworded so it reads as a reminder, not a second "make default" |
| `shell.folioOnPath` | Command line / Add the folio command to my PATH | Windows integration / Command line | Add `folio` to my PATH | Switch, "Changes Windows" | |
| `shell.explorerPreview` | File Explorer / Preview Markdown files ... | Windows integration / File Explorer | Preview Markdown in the preview pane | Switch, "Changes Windows" | |
| `updates.checkOnStartup` | General / Check for updates when Folio starts ... | Updates and about | Check for updates when Folio starts | Switch, "Uses the internet" | next to the new "Check now" button |

Non-key elements: the default-app status, "Make Folio the default..." and "Check again" move with the association switches. The file path, "Open settings.json" and "Reset settings file..." move to Updates and about, with "Open settings.json" also at the bottom of the page list. The problems banner and the save-error bar stay at the top of the content pane, above every page. The footer and its "Close" button go (Esc and the title bar close the window, as in Windows Settings); see the AutomationId note in section 5.

## 4. Open questions for the owner

1. **Toggle switches instead of check boxes?** Windows 11 uses switches for settings that apply at once; check boxes suggest an OK button that Folio does not have. **Recommendation: switches**, built as a styled CheckBox so tests and automation keep working.
2. **One "Appearance" page for theme and all size settings, or keep a separate "Accessibility" page?** Putting Document zoom, Interface size and Windows text size next to the theme ends the three-place split, and search finds them by "accessibility". A separate Accessibility page would repeat or split them again. **Recommendation: Appearance**, with "accessibility" and "text size" as search keywords.
3. **Keyboard shortcuts in Settings?** There are no shortcut settings yet (ADR 0025 is not built). **Recommendation: a read-only "Keyboard shortcuts" link on Updates and about that opens the Command Palette (which shows each command's shortcut) now; an editable shortcuts page is a separate feature with its own issue.**
4. **Document zoom: steps or any number?** Today any whole or decimal percentage from 25 to 500 can be typed. **Recommendation: an editable combo of the Ctrl+= steps (25% to 500%)** that still accepts a typed value, so existing files with 115% keep working and are shown as "115%".

## 5. Rough build plan (not to be done now)

Each task gets its own Beads issue under folio-5l5 after approval. Order matters: Core first, the shell last.

| # | Task | Layer | Model | Notes |
|---|------|-------|-------|-------|
| 1 | ADR "Settings window information architecture" recording the approved pages, rules and answers to section 4 | docs | opus | required by folio-5l5 |
| 2 | Setting metadata in one place: for each key its page, group, order, label, description, keywords, tags (Changes Windows, Uses the internet, Installed only), Advanced flag; `SettingsStore.ResetToDefault(keys)` that removes keys; `IsDefault(key)` | core + viewmodels | opus | metadata is presentation, so it lives in ViewModels keyed by the Core key string; Core gets only reset/default queries. Unit tests: every schema key has metadata (fails when a key is added without it), reset removes keys and keeps unrelated ones |
| 3 | `SettingsViewModel` split into page view models plus a search model (match label, description, key, keywords; "Changed" filter); per-page reset with the change list | viewmodels | opus | existing `SettingsViewModelTests` kept; new tests for search, reset, dependent enable states, Installed-only states |
| 4 | Toggle-switch and settings-card styles in `Themes/Shell.xaml` (Fluent brushes only), checked in light, dark and a Windows high-contrast theme | wpf | sonnet | check current WPF Fluent docs for an existing switch style first |
| 5 | New `SettingsWindow` layout: nav list, pages, search, responsive collapse, keyboard model, headings and live regions | wpf | opus | keep every `Setting_*` AutomationId; `Settings_Close` is removed: update `SettingsWindowTests` and `PrintSettingsWindowTests` explicitly to close via the window pattern, and say so in the commit |
| 6 | Same labels in the Welcome window (reads the metadata table) | wpf | sonnet | |
| 7 | "Open stylesheet" (template, never overwrite), "Check for updates now", "Open folder" | viewmodels + wpf | sonnet | Core already has the preview.css path |
| 8 | FlaUI tests: navigate pages by keyboard, search finds a setting and changing it writes the file, per-setting reset removes the key, page reset confirm lists changes, Installed-only rows disabled in a test run | uitests | sonnet | run only with a free desktop |
| 9 | Screenshots via the `FOLIO_SETTINGS_SHOTS` hook (ADR 0164): each page, light and dark, 100% and 175%, saved to `docs/screenshots/m8/` and looked at | uitests + docs | opus (gate) | |

Risks: the window grows from one XAML file to a page per section, which is more code to keep accessible; the switch template must keep the Toggle pattern; responsive collapse must be tested at 175% and 200% interface size.

## Owner decisions (2026-12-12)
- q18: layout approved as proposed.
- q19: toggle switches for on/off settings (styled CheckBox, UIA unchanged).
- q20: one Appearance page for the theme and all size settings ("accessibility" is a search keyword).
- q21: keyboard shortcuts: a link to the Command Palette now; an editable shortcuts page is a separate issue.
- q22: Document zoom: an editable combo of the Ctrl+= steps that also accepts a typed value.

# Menu reorganisation: review and plan (folio-tdo)

Status: plan, owner decisions in (2026-12-20: q64 follow the standard, q65 top-level Changes, q66 all six edit commands).

Standards used: Microsoft's desktop menu guidelines (learn.microsoft.com/windows/win32/uxguide/cmd-menus; written for
Windows 7 and marked legacy, but still Microsoft's only menu-bar guidance; the current Fluent pages do not cover menu bars):
standard categories File, Edit, View, Tools, Help; Exit last on File; Edit holds Undo, Redo, Cut, Copy, Paste, Select All,
Find, Replace; View holds what changes the view, not the data; program options go under Tools; About goes last; at most 10
categories; a category needs more than two items; a program may add categories for its purpose. Apple's menu bar
guidelines for the Mac port: About, Settings and Quit in the app menu, Help last.

## 1. What the menus hold today

Four menus: File (20 items), Edit (6), View (31, one submenu), Window (8). No Help menu.

| Menu | Problem |
|---|---|
| File | Mixes four kinds of item: files (New, Open, Save, Export, Print), clipboard (Copy Path, Copy as Rich Text), app (Settings, Check for Updates, Welcome) and windows. 20 items, 8 separators. |
| Edit | Only Find and Replace. No Undo, Redo, Cut, Copy, Paste or Select All, which every Windows user looks for here first (owner, screenshot pass). |
| View | 31 items: view modes, five panels, the whole "watching agents" set (watch mode, Follow Changes, Follow End, Next/Previous Change, Clear Change Marks), zoom, sidebar and tree filters, Go to File, Command Palette. Panels and change commands are interleaved, with no separators between them. |
| Window | Fine as is (tabs, regions, move, merge). |
| (none) | Palette-only commands with no menu home: Format Markdown Table, Change Encoding / Save with Encoding / Reopen with Encoding, line-ending conversion, Backlinks. |

Also: the host has no Undo, Redo, Cut, Copy, Paste or Select All commands at all. Monaco handles those keys inside the
page, so a menu item needs a new host-to-page command (section 4).

## 2. Proposed layout

Seven menus: **File, Edit, View, Changes, Tools, Window, Help**. Shortcuts unchanged unless noted. Access keys are reassigned per
menu and checked by the menu accessibility audit test.

**File** (files and windows only, 15)
- New File (Ctrl+N), New Window (Ctrl+Shift+N)
- Open File... (Ctrl+O), Open Folder..., Open Recent >
- Save (Ctrl+S), Save As... (Ctrl+Shift+S), Save All, Revert File, Reopen with Encoding...
- Export > HTML..., PDF...; Print... (Ctrl+Alt+P)
- Close Tab (Ctrl+W), Close Folder, Close Window (Ctrl+Shift+W)
- Exit

**Edit** (the document's text, 18)
- Undo (Ctrl+Z), Redo (Ctrl+Y)
- Cut (Ctrl+X), Copy (Ctrl+C), Paste (Ctrl+V), Select All (Ctrl+A)
- Copy as Rich Text, Copy Path (Ctrl+Shift+C)
- Find (Ctrl+F), Find Next (F3), Find Previous (Shift+F3), Replace (Ctrl+H)
- Find in Files... (Ctrl+Shift+F), Replace in Files... (Ctrl+Shift+H)

**View** (how the window looks, 16)
- Raw (Ctrl+1), Rendered (Ctrl+2), Split (Ctrl+3), Cycle View Mode (Ctrl+Shift+V)
- Panels, each a check mark: Outline, Local History (Ctrl+Alt+H), Activity (Ctrl+Shift+A), Problems and Backlinks
  (Ctrl+Shift+M), Inbox (Ctrl+Shift+I)
- Sidebar; Folder Tree > Show Hidden Files, Show Ignored Files, Show Only Supported Files
- Zoom In, Zoom Out, Reset Zoom
- Go to File... (Ctrl+P), Jump to PDF (Ctrl+Shift+J)

**Changes** (new; watching what agents write, Folio's main job, 8)
- Watch This File > Live, Monitored, Static
- Follow Changes, Follow End
- Next Change (F8), Previous Change (Shift+F8), Clear Change Marks (Esc)
- Show Changes (the diff of the last outside write, today only a banner and Activity button)

**Tools** (standard category; 5)
- Command Palette... (Ctrl+Shift+P)
- Format Markdown Table
- Encoding and Line Endings > Change Encoding..., Save with Encoding..., Convert Line Endings to LF, to CRLF
- Settings... (Ctrl+,), last after a separator. The guideline's word is "Options"; Folio keeps "Settings", the word
  Windows 11 itself and the Settings window use.

**Window** (unchanged, 8; not in the guideline's list, but the standard place for tab and window commands in tabbed
programs)

**Help** (new, last)
- User Guide (F1; opens docs/USER_GUIDE.md from the install), Keyboard Shortcuts (the palette filtered to commands with
  shortcuts), Welcome to Folio...
- Check for Updates... (no standard place; Help is where Office and Visual Studio put it)
- About Folio (last; the version line now in Settings > Updates and about)

## 3. Owner decisions

1. q64: follow the standard (Settings under Tools, a Help menu last with About and Check for Updates).
2. q65: a top-level Changes menu.
3. q66: all six edit commands, as phase 2 after the menu move.

## 4. How it is built

- **Phase 1, menus only (Sonnet, WPF):** move existing commands to the layout above, new Changes, Tools and Help menus, access
  keys, `Menu_*` AutomationIds kept stable where an item does not move; update the menu accessibility audit test, the UI
  tests that open a specific menu (`FolioApp.InvokeMenu(window, "Menu_View", ...)`, ExportPdfTests' `Menu_File_Export`),
  Snap manifests that open menus, USER_GUIDE. No new commands except Help items backed by existing ones.
- **Phase 2, edit commands (Opus, bridge contract):** new host commands `edit.undo`, `edit.redo`, `edit.cut`,
  `edit.copy`, `edit.paste`, `edit.selectAll`, routed to the focused surface: Monaco (`editor.trigger` with its own
  undo/redo/clipboard actions; paste inserts host clipboard text through `executeEdits`, since WebView2 blocks script
  paste), the rendered preview (Copy and Select All only; Copy uses the existing rich copy path), and WPF text boxes
  (ApplicationCommands). Enablement: undo/redo state reported by the page (`editor.state` gains `canUndo`/`canRedo`),
  read-only and rendered views disable Cut/Paste. A bridge schema change: one agent, `graphify affected` first, an ADR
  with the Platforms section (macOS: the same commands map to the standard Edit menu and the responder chain).
- **Phase 3, Help content:** User Guide and Keyboard Shortcuts views; About.
- Tests per phase: ViewModels command tests, App.Wpf menu structure test, one FlaUI test per moved menu group, Playwright
  for the page side of the edit commands, Snap shots of each menu open (light and dark).

## 5. Platforms

The command ids are platform-neutral (ViewModels). On macOS the shell builds the native menu bar from the same groups:
Folio menu (About, Settings, Check for Updates, Quit), File, Edit, View, Changes, Window, Help, as Apple's guidelines
expect; Edit items route through the responder chain to the web view. Nothing here is stored data.

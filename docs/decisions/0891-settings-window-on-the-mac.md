# 0891. The Settings window on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Folio for Mac read `settings.json`, but had no window to change it.
- `SettingsViewModel` and `SettingsCatalog` hold what the window does and what is in it. They were written with Windows in mind: some
  settings do nothing on the Mac yet, and some descriptions name Windows, the Recycle Bin or a menu the Mac does not have.
- The owner chose the scope: every setting that has an effect on the Mac today, in one step.

## Decision

- **Folio, Settings...** (Command+Comma) opens one window. It works as on Windows: changes apply at once, pages on the left, search, Changed
  only, a Reset for a row and for a page, and a banner while `settings.json` cannot be used.
- **The Mac's window has a list of its own of the settings in it** (`SettingsCatalog.Mac.cs`), with other descriptions where the Windows ones
  do not fit. A setting that is not on the list is not in the window. So a new setting stays out until somebody has made it work on the Mac.
  The Windows catalog, its order and its words are unchanged. Reset This Page leaves alone what the window does not show.

| Page | On both systems | Only on Windows, and why |
| --- | --- | --- |
| Appearance | theme, document zoom | interface scale, follow the Windows text size, tab colors by repository: the Mac app does not read them |
| Files | watch mode, change marks, autosave, restore unsaved changes, view mode, local history, folders Go to File skips, large file limit | stored comments, Git status, issues: the Mac app has none of these yet |
| Editor | word wrap, line numbers, font size, minimap | |
| Preview | own stylesheet | the pointer to the remote content settings |
| Privacy and security | scripts in HTML, sites that open without asking | remote content in Markdown and HTML: on the Mac the pages never load anything from the internet, so they would change nothing |
| Keyboard | shortcuts, of the commands the Mac's menus offer | the pointer to the shortcuts page |
| About | version, settings file | update check: there is no download to check for; the pointer to the shortcuts |
| Print and PDF | (since then: ADR 0892) all of it | |
| Windows integration, Connections | | the whole page: the Mac app has none of these yet |

- **Recording a shortcut:** the Settings window sees each key press before the menu bar does. While recording, Command+S is the new key and
  saves nothing. Recording ends when the window loses the keyboard.
- **The menu bar while Settings is in front:** Close Tab and Close Window close Settings, Find goes to its search box, Next and Previous Tab
  change the page, Undo and Redo go to the text box in use. New and Open bring a document window forward first. The other items are off.
- **"In front" is the window used last,** not the one with the keyboard. While another app is in front no window of Folio has the keyboard,
  and a question of Settings appeared in a document window.
- **The red button of a window behind the others:** when it has unsaved text it comes to the front first, so the question is in that window.
- **Quit while a question is open** brings that question to the user and Folio stays. Before, the document windows went empty and Folio did
  not end, because macOS does not end an app under an open question.

## Consequences

- The window opens at 1024 by 768: Mac Catalyst ignores the size asked for. Its place is not remembered.
- Undo in the editor and in text boxes keeps its fixed key; the shortcut list says so.
- Tested by hand on macOS with a test copy in the background: all pages, light; Appearance, dark; switches, choices, numbers; a number still being
  typed when the window closes; adding a site, a refused site, removing it; search; Changed only; resetting a row, a page and all
  shortcuts; recording, a key in use, refused keys; Open Stylesheet and Open settings.json; a broken `settings.json` and its repair; New File
  from Settings; the red button of a window behind Settings; quitting with Settings open and with a question open.
- **Not tested:** clicks with a real mouse; typing with a keyboard, Return, Undo and Redo in the text boxes (the test tool can only set
  their text); Escape, for the search and for recording; Command keys while Folio is in front; Show in Finder; Reset Settings File; VoiceOver.
- `MacSettingsTests` covers the Mac's list, its words, search, page reset, the shortcut filter, key presses and number steps. No automated
  test covers the Mac views.

## Platforms

- **Logic:** `SettingsCatalog.For(platform)`, `NumberSteps` and `MacKeyPress`, portable.
- **Platform services:** `ISettingsPresenter` for the Mac (`MacSettings`).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** it needs a list of its own, made the same way.
- **Data and protocol:** nothing new. The Mac writes the same keys; the ones it does not show are kept.
- **Web layer:** unchanged.
- **Linux (later):** as iOS.

## Alternatives considered

- **Show every setting, the ones without effect turned off:** a long window of things that do not work.
- **A mark on each row of the Windows catalog:** a new row would appear on the Mac unless somebody thought of the mark.
- **The Mac's own Settings bundle:** it cannot show the shortcut list or a broken file.

## References

- ADR 0857 (links from HTML), 0885 (keyboard), 0888 (menus), 0890 (local history)

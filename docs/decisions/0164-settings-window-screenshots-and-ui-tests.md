# 0164. Settings window tests and screenshots

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.14.

## Decision

**UI tests** (`tests/Folio.UiTests/SettingsWindowTests.cs`)

- They run the real `Folio.exe` in no-activate mode with a temporary data directory (`FolioApp.Launch`, ADR 0114). They open the window by invoking the menu item `app.settings` (UIA Invoke), pick values with the SelectionItem and Value patterns, and use no real keyboard or mouse input (ADR 0072).
- Theme: choosing Dark in the window turns the main window dark (its `theme:` item status and the painted status bar) and the settings window itself paints dark (PrintWindow luminance), and `settings.json` gets `"theme": "dark"` with unrelated keys kept. Then back to light.
- Accessibility: every setting control has an AutomationId and an accessible name.
- Invalid file: the Error diagnostic line is shown, the controls are disabled, Reset is offered, and the file's bytes are identical after the window is closed.
- External edit while open: the field follows the file.
- Typed validation: an out-of-range number shows its error and writes nothing; a valid one is written.

**Screenshots**

- `Folio.Snap` cannot open the settings window: its automation channel (ADR 0028, 0110) only opens document windows, and extending that protocol is a Core IPC change outside this task.
- Instead, when the environment variable `FOLIO_SETTINGS_SHOTS` names a folder, the theme test saves PrintWindow captures `settings-light.png` and `settings-dark.png` there. Nothing is written without the variable. They were looked at and saved to `docs/screenshots/m1/`.
- Follow-up: a `Folio.Snap` step for "open settings" can replace this once the automation protocol has a general "run command" step.

## Consequences

- The window is covered both as logic (view model tests) and as the real thing (UI tests), including light and dark.

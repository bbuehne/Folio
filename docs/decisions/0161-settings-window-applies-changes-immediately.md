# 0161. The settings window applies changes immediately

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.14. Implements SPEC 5.10 settings UI.

## Decision

**Apply model**

- There is no OK, Cancel or Apply. A change is written to `settings.json` as soon as the control changes, through `SettingsStore.Update` (ADR 0050). The theme, the editor and autosave then react to the store's change events, the same way they react to a hand edit of the file.
- Why: Folio's settings are a live JSON file (ADR 0050). A second staging area would be a second copy of the truth. Every setting is cheap to undo by changing it back.
- The window is not modal. It is owned by the window used last and shown through `ShellActivation` (ADR 0114).
- `File > Settings...` (`app.settings`, `Ctrl+,`) opens it. There is one window; the command brings it forward when it is open. `ISettingsPresenter` is the shell seam, `SettingsWindowPresenter` the WPF implementation.
- Closing the window disposes `SettingsViewModel`, which stops following the store.

**Controls**

Every M1 setting has a control with an AutomationId (`Setting_*`) and an accessible name:

| Setting | Control |
| --- | --- |
| `theme` | Combo: Follow Windows, Light, Dark |
| `autoReloadWhenClean`, `hotExit` | Check boxes |
| `autosave.enabled` and `delayMs` | Combo (Off, After a delay) and a number field in milliseconds |
| `editor.wordWrap`, `minimap`, `lineNumbers` | Check boxes |
| `editor.fontSize`, `editor.zoom` | Number fields (points, percent) |
| `markdown.allowRemoteContent`, `html.scriptsEnabledByDefault` | Check boxes |
| `largeFile.previewThresholdBytes` | Number field in MiB |
| `fileAssociations.*` | Check boxes, with a note that registration comes with the installer (M7) |

**Validation**

- Number fields are text, so partial typing is allowed. A value that is not a number or is outside the documented range (the constants in Core) shows a message under the field and is not written. The text the user typed stays visible.
- A field the user is typing in is not replaced by an unrelated settings change. It is replaced when the file changes that key.
- Valid text keeps the way it was written (`125.0` stays `125.0`).
- Numbers parse and format with the current culture.

**Diagnostics and external edits**

- `SettingsStore.Diagnostics` is shown in a banner: one line per diagnostic, severity first. A warning for one key leaves the window editable; the default for that key is in effect.
- `Changed` and `DiagnosticsChanged` arrive on a background thread. The view model marshals them through `IUiDispatcher`, then re-reads the store.
- If a write is refused, the reason is shown in a bar and the control goes back to the value in effect.

## Consequences

- The window and a hand edit of `settings.json` never disagree for more than one debounce period.
- Out of scope here: per-key editors for keybindings or other later settings. Each new setting needs a property and a control; the pattern is in `SettingsViewModel`.
- Tests: `SettingsViewModelTests` (mapping both ways, validation, external refresh, marshalling), `SettingsWindowTests` (FlaUI, real app).

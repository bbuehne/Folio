# 0162. An unusable settings file: controls off, diagnostic shown, reset moves it aside

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.14. Builds on ADR 0052.

## Decision

- When `SettingsStore.Diagnostics` has an Error (invalid JSON, unreadable file), the window disables all controls, shows the diagnostics, and writes nothing. `SettingsStore.Update` refuses in that state anyway; the controls are disabled so the user is not offered something that cannot work. If a change is driven in code, `SaveError` shows the store's reason and the control shows the setting in effect.
- Fixing the file by hand (in any editor, or in Folio through **Open settings.json**) clears the problem as soon as the store re-reads it. No restart is needed.
- **Reset settings file...** is shown only in that state. After a confirmation it moves `settings.json` to `settings.json.invalid-<yyyyMMdd-HHmmss>` next to it. Nothing is deleted. The store sees the missing file, applies defaults and clears the diagnostics. Moving, not rewriting, keeps ADR 0052's rule: Folio does not overwrite a file it cannot parse.
- **Open settings.json** opens the file in a Folio tab. If there is no file it first creates one containing an empty object with `FileMode.CreateNew` (never replaces an existing file), because a missing file cannot be opened. This is the only write that does not come from a setting change, and the user asked for it.

## Consequences

- A broken `settings.json` is visible and recoverable without losing the user's text.
- The Reset needs the settings watcher to be running (it is, in the app) to refresh the window.
- Tests: `SettingsViewModelTests` (invalid file not overwritten, fix by hand, reset confirmed and declined, open creates or leaves alone), `SettingsWindowTests` (the real window shows the diagnostic, disables the controls, and leaves the file as it was).

# 0808. Settings window: pages, search, Changed filter and reset to default

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-5l5 (M8); design `docs/design/settings-redesign.md` with the owner's decisions q18 to q22; amends ADR 0161

## Context

The settings window (ADR 0161) had grown into one long scrolling form of sections in the order features were built. It had
no search, no way to see what had been changed, and no way to put one setting back. The owner approved a redesign
(docs/design/settings-redesign.md, mock-up `settings-redesign-mockup.html`): the layout as proposed (q18), toggle
switches as a styled CheckBox (q19), one Appearance page for the theme and all size settings (q20), keyboard shortcuts as a
link to the Command Palette for now (q21, an editable page is folio-cb6), and Document zoom as an editable combo of the
Ctrl+= steps (q22). No setting key is renamed.

## Decision

**Model (Folio.ViewModels).** `SettingsCatalog` is the one table of pages, groups and rows: for each of the 30 keys its
page, group, label, description, search keywords, tag ("Changes Windows", "Uses the internet"), whether it only applies to
an installed Folio, and how its value is described. A test checks that every key in `SettingsStore.Keys` appears exactly
once. `SettingsViewModel` (now partial) adds pages, the current page, search (every whitespace-separated term must match the
label, description, group, page, JSON key, keywords or tag), the Changed filter, per-setting reset (each row's
`ResetCommand`) and per-page reset (a confirmation lists each change, from what to what, and any Windows change). Labels
and help text come from the catalogue, so the accessible name is the label and the help text is the description.

**Core.** `SettingsStore.ResetToDefault(params string[] keys)` removes keys from settings.json (atomic write, every other key
kept, parent objects the removal emptied pruned, nothing written when no key was present, refused
when the file cannot be used), so the file stays minimal (ADR 0050). `IsDefault` and `Keys` support the markers.

**Window (Folio.App.Wpf).** Two panes: a search box, the page list and "Open settings.json" on the left; the page title,
"Reset this page..." and the "Changed only" chip, then grouped cards on the right. Every page is in the XAML; only the
current page (or, while searching or filtering, every page with a match, under its name) is visible, so every `Setting_*`
AutomationId exists in the logical tree whatever page is open (UI Automation lists only the visible page). Controls:
`ToggleSwitchStyle` (a CheckBox template using the Fluent `ToggleSwitch*` brushes, because the .NET 10 Fluent theme has the
brushes but no switch style), radio buttons in a `ChoiceGroupPanel` (a UIA Group named by the setting) for 2 to 3 options,
combo boxes for interface size and paper size, an editable combo for Document zoom, and `NumberField` (a TextBox with the
unit inside and +/- buttons; Up and Down step it) for the free numbers. `SettingCard` shows the changed bar, the icon, the
label with its tag, the description, the reset button (AutomationId `SettingReset_<key>`, shown only when changed) and the
control; its automation peer is a Group with the label as name, the description as help text and "Changed from default"
as ItemStatus.

**Keyboard.** Ctrl+F or Ctrl+E goes to search; Esc clears a search or the filter, then closes the window; Ctrl+Tab,
Ctrl+Shift+Tab, Ctrl+Page Down and Ctrl+Page Up change page; arrow keys move in the page list. The window opens with the
search box focused.

**Narrow layout.** Below 720 effective DIPs (window width divided by the interface scale) the page list is replaced by a
page picker and search box above the content, and each control moves under its text. The width is taken from the window,
not from its content, because content wider than the window would otherwise keep the wide layout.

**Close button removed.** The design has no footer; the window closes with Esc or its title bar. The `Settings_Close`
AutomationId is gone; the UI tests close the window through the UIA Window pattern.

**Folio.Snap** gains `select` (UIA SelectionItem: a settings page, a radio button) and `toggle` (UIA Toggle) steps, so
manifests can open a settings page and the Changed filter.

## Consequences

- No setting key, default or file format changed; old settings.json files load as before.
- The Windows integration switches are disabled, with the reason shown, in a development or test build (the follower that
  writes to Windows only runs in an installed copy). The "Make Folio the default" row is still only present where the
  default-app hook exists (ADR 0735).
- Deviations from the design, each recorded in PROGRESS: the window remembers its size and position since folio-5vt (ADR 0081 amendment); the Welcome
  window does not read its labels from the catalogue yet; there is no zoom preview sample (a mock-up embellishment) and no
  highlighting of the search terms; the narrow layout and Windows high contrast were not captured by Folio.Snap.

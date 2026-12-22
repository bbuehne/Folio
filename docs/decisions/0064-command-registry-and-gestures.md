# 0064. Command registry and gesture strings

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0025 makes Core own keybindings and has pages forward shortcuts as `command.invoke {commandId}`. The command
palette (folio-72m.15), WPF menus and the bridge all need one list of commands with ids, names, default shortcuts
and an enabled state. Core's settings schema has no keybinding table yet.

## Decision

- `ICommandRegistry` / `CommandRegistry` in `Folio.ViewModels.Commands` is the single table. A `FolioCommand` has a
  stable dotted `Id` (`file.save`), `DisplayName`, `Category`, optional `DefaultGesture`, `IsEnabled`,
  `ExecuteAsync(argument, ct)` and implements `ICommand` for menus and buttons.
- `ICommandRegistry.ExecuteAsync(id, argument)` is what `command.invoke` calls. It returns `Executed`,
  `UnknownCommand` or `Disabled` and never throws for the last two. A command that throws propagates its exception.
- Gestures are framework-neutral strings: modifiers in the order `Ctrl+Alt+Shift+Win`, then one key
  (`Ctrl+Shift+S`, `Ctrl+Tab`, `Alt+F4`, `F5`). `Gesture.Validate` enforces the format; the shells and the page
  translate to their own key types. Registry defaults are only defaults: the settings keybinding table (to come
  with the palette task) overrides them, and `settings.changed` applies a change to chrome and pages alike.
- Commands act on the most recent window and its active tab, resolved when they run. `AppViewModel` calls
  `NotifyAllEnabledChanged` whenever windows, tabs, the active tab or a tab property that affects enablement
  changes (not on every keystroke), so `CanExecuteChanged` and `IsEnabled` notifications stay accurate.
- Registered now (`CommandIds`): `file.new`, `file.open` (optional path argument), `file.openRecent` (path argument),
  `file.save`, `file.saveAs`, `file.saveAll`, `file.revert`, `file.copyPath`, `file.close`, `file.closeWindow`,
  `file.newWindow`, `file.exit`, `view.raw`, `view.rendered`, `view.split`, `view.cycle`, `tab.next`, `tab.previous`,
  `tab.moveToNewWindow`, `window.mergeAll`.
- Default gestures: Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S, Ctrl+Alt+S (Save All), Ctrl+W, Ctrl+Shift+W, Ctrl+Shift+N,
  Alt+F4, Ctrl+Shift+V (cycle view, SPEC 5.2), Ctrl+Tab, Ctrl+Shift+Tab. Ctrl+Shift+P is reserved for the palette
  command, which the palette task registers.

## Consequences

- The palette task only reads `Commands`; it adds the palette and settings commands without touching this code.
- Ids are API (settings, bridge, palette): renaming one is a breaking change.
- Editor-local keys (Ctrl+B/I/K, find) stay in Monaco (ADR 0025) and are not registered here.
- A duplicate id throws at registration; a test checks that defaults do not collide.

## Alternatives considered

- **Toolkit `RelayCommand` per view model:** no id, name or gesture, so a second table would be needed for the palette.
- **WPF `RoutedCommand`s:** WPF-only, against SPEC 3.2.

## References

- SPEC 5.10, 3.2
- ADR 0025
- Beads: folio-72m.7, folio-72m.15

## Amendment 2026-12-09 (folio-72m.21): Alt+F4

`file.exit` no longer has a default gesture. Alt+F4 as a registered gesture quit every window; it is now left to Windows,
which closes the focused window through the system menu (`MainWindow.OnClosing` -> `WindowViewModel.CloseAsync`, with the
unsaved-changes prompt). Exit stays on the File menu. `file.closeWindow` (Ctrl+Shift+W) is the same action by command.
No separate `window.close` id was added: it would duplicate `file.closeWindow`. Not verified by real key input (ADR 0072).

## Amendment 2026-12-22 (folio-cb6): the shortcut in effect

A command has a `Shortcut` besides its `DefaultGesture`: the gesture in effect after the user's changes (ADR 0866). Menus, key
bindings, tooltips, the palette and the pages read `Shortcut` and follow `ICommandRegistry.ShortcutsChanged`.

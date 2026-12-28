# 0893. The command palette on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- The palette's logic (ADR 0165) is in `Folio.ViewModels`; its window is WPF. Folio for Mac had none, so Help > Keyboard Shortcuts, which
  is the same list, was missing too (ADR 0888).
- The registry also holds commands that the Mac version cannot carry out yet. Windows lists every command.

## Decision

- **View > Show Command Palette** (Shift+Command+P) and **Help > Keyboard Shortcuts**. The Help menu is new; macOS puts its search box in it.
- **Only commands of the menu bar are listed.** `AppViewModel.OffersCommand`, which the Keyboard settings page uses (ADR 0891), now also
  goes to `CommandPaletteViewModel`, so the two lists cannot differ. Windows does not set it and still lists every command.
- **A panel inside the window,** as Go to File (ADR 0886), and for the same reasons. Both are now a `ChoicePanel`: the box, the list, the
  keys, and closing are written once. One of them is open at a time.
- **A command that cannot run now is grey and says "unavailable now".** Return leaves the palette open and the line under the list says why
  nothing happened.
- **The panel closes before the command runs,** so the text has the keyboard again and a question belongs to the window.

## Consequences

- Both items are off while the Settings window is in front, as Go to File is.
- Tested by hand on macOS with a test copy: opening from both menus, search, Return, a press on a line, Page Down and Down, a command that
  is unavailable, a command that asks a question, Go to File and Settings from the palette, one list opened over the other, dark theme;
  Go to File again after its change.
- **Not tested:** Shift+Command+P and Escape as real keys, a real mouse, typing right after a command ran, VoiceOver, two windows, the
  search box of the Help menu.
- `CommandPaletteTests` covers which commands are listed. No automated test covers the Mac views.

## Platforms

- **Logic:** `CommandPaletteViewModel` and `CommandPaletteFilter`, portable.
- **Platform services:** `ICommandPalettePresenter` and `IQuickOpenPresenter` (`MacPanels`).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** `ChoicePanel` is UIKit and would serve an iPad with a keyboard.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** a shell that cannot do everything sets `OffersCommand` as well.

## Alternatives considered

- **List every command, grey if the Mac cannot do it:** "unavailable now" would promise that it works at another time.
- **A window of its own, as on Windows:** the keyboard would move between windows (ADR 0886).

## References

- SPEC 5.10, ADR 0165, 0850, 0871, 0886, 0888, 0891

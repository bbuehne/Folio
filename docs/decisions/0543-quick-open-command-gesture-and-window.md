# 0543. Quick Open command, shortcut and window

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Quick Open needs a command, a shortcut and a window, in the same pattern as the command palette (ADR 0165).

## Decision

- Command `app.quickOpen`, display name "Go to File...", default gesture `Ctrl+P` (SPEC 5.7), in the View menu above the
  command palette. The gesture flows to the shell and the editor page from the registry as every other one does, so no
  separate key handling exists. The reserved-key test in `CommandPaletteTests` no longer lists Ctrl+P as reserved.
- `IQuickOpenPresenter` (ViewModels) and `QuickOpenWindowPresenter` (App.Wpf): one borderless window owned by the most
  recent document window, shown through `ShellActivation` (no activation in automation mode, ADR 0114). It closes on Escape,
  on losing focus and after a file was chosen; the view model closes it before opening the file, so the file's window and
  dialogs belong to the document window. Pressing Ctrl+P while it is open replaces it with a fresh model.
- Enter opens through `WindowViewModel.OpenDocumentAsync`, which activates the tab of a file that is already open.
- The FlaUI test drives the menu item, the Value pattern and the Open button, never real keys (ADR 0072); the accelerator
  is checked through the menu item's `AcceleratorKey`. Escape, arrows and Enter are covered by the view model tests.
- Matched characters are drawn bold by an attached property that builds `Run`s from `TextSegment`s computed in the view
  model.

## References

- ADR 0165, 0540 to 0542; SPEC 5.7, 5.10; Beads folio-y2u.3

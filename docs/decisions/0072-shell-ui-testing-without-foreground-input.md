# 0072. Shell UI tests never send real input to the foreground window

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

FlaUI tests launch the real Folio.exe. Real mouse and keyboard input (`SendInput`, FlaUI `Mouse`/`Keyboard`) goes to
whatever window is in the foreground. A test process cannot reliably take the foreground while someone uses the
desktop (Windows foreground lock), so key presses and clicks were lost or, worse, could land in the user's own apps.
Posted mouse messages (`PostMessage WM_MBUTTONUP`) do not work either: WPF builds mouse events from raw input, not
from posted messages.

## Decision

- Out-of-process UI tests drive Folio only through UI Automation patterns (`Invoke`, `ExpandCollapse`,
  `SelectionItem`) and read state through UIA properties (`Name`, `HelpText`, `ItemStatus`, `AcceleratorKey`).
- Key bindings are tested in two halves: in-process (`Folio.App.Wpf.Tests`) that every registry gesture becomes a
  `KeyBinding` for its command; out-of-process that the menu item for the command runs it and exposes the same
  gesture as its UIA `AcceleratorKey`.
- Middle-click close is tested in-process by raising the routed `MouseUp` event on a real `TabItem` of
  `DocumentTabControl` on an STA thread.
- Pixel checks capture with `PrintWindow(PW_RENDERFULLCONTENT)`, which renders Folio's own window even when covered.
- `Folio.UiTests` runs serially (`[assembly: Xunit.v3.Parallelization(Mode = None)]`).

## Consequences

- Tests are stable on a desktop in use and on CI runners, and never type into other applications.
- A real key press reaching the window is not tested end to end; a regression where WPF swallows a gesture would
  not be caught here. Folio.Snap or a dedicated, foreground-owning CI job can add that later.

# 0859. The side panels share the window's width with the document

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-5xd.4

## Context

History, Activity, Problems and the Inbox each had a fixed width (300, 320, 340, 340 DIPs) and could all be open next to the
folder tree (260 by default). In a window under about 1500 DIPs wide the document column got what was left, down to nothing; it
had no minimum. The panels keep their content in view models (the Inbox's typed answers, the Activity filter), so hiding one loses
nothing, but a panel that disappears on its own must be predictable. Opening a panel has to show it.

## Decision

One pure rule, `SidePanelLayoutPlanner` (Folio.ViewModels, unit tested), applied by the main window every time the window is
resized, a panel opens or closes, the active tab changes or its view mode changes:

1. The document keeps at least **320 DIPs** (**520** in split view, two panes). Measured in layout units, so it follows the
   interface scale (ADR 0734) like everything else in the window.
2. When the left pane and the open panels do not leave that, the **folder tree / Find pane** narrows first, down to 140.
3. Then the **open panels shrink together** towards their minimum (200 each), the wider one keeping more.
4. Then the **panel opened longest ago closes** (a panel the person is using, that is, with the keyboard in it, closes after the
   others) and 2 to 4 are repeated. The panel opened last never closes, so opening a panel always shows it.
5. In a window too narrow even for the newest panel at its minimum (under about 520 DIPs without a tree), that panel stays at
   200 and the document takes what is left. The window's own minimum width (480) is unchanged.

The rule is a function of the window width and the open panels only: **widening the window gives every panel its usual width and
the tree its dragged width back, and reopens nothing that was closed.** A closed panel keeps its state (typed answers, filter)
in its view model. The tree's width is remembered when the splitter was moved (mouse or arrow keys), so a
squeezed tree does not overwrite it. The splitter cannot be dragged past what the rule allows. Nothing is saved in the session or
settings: panel open state was never saved, so the session format is unchanged.

The order of opening is kept by `SidePanelOpenOrder`. The History panel belongs to the shown tab: switching to a tab that has it
open does not count as opening it, so History gives way first and no panel of the window closes because of a switch.

The outline lives inside the editor page and counts as part of the document width; the page does not tell the host when it is open,
so the document minimum does not grow for it.

## Consequences

- A narrow window with several panels shows fewer of them than before; the person reopens one from the View menu, which closes
  another only when they do not fit.
- The widths of the panels (preferred and minimum) now live in the window's code-behind and the planner's constants.
- No change to stored data, the bridge or the editor page.

## Platforms

- **Logic:** the rule and the open order are in Folio.ViewModels (`Layout/`); the window only measures its width, applies the
  widths and calls the same close actions as the panels' close buttons.
- **Platform services:** none.
- **macOS:** same rule, widths in layout points; the shell measures and applies.
- **iOS companion (iPhone, iPad):** desktop only; a narrow screen shows one panel at a time, which this rule gives at its smallest.
- **Data and protocol:** nothing stored or sent.
- **Web layer:** not involved.
- **Linux (later):** same as macOS.

## Alternatives considered

- **Close the oldest panel only, never shrink:** simpler, but two panels at their usual width already close each other in a
  window of 1100 DIPs.
- **A scrollable panel strip or panels that overlay the document:** a new control and a second way to see a panel; not needed
  for a minimum width.
- **Raise the window's minimum width:** the real minimum would be above 640 DIPs, which stops half-screen snapping on a 1280 wide
  display.

## References

- Beads folio-5xd.4. ADR 0734 (interface scale), 0833 (History), 0835 (Activity), 0844 (Inbox), 0845 (Problems), 0507 (left pane).

# 0877. HTML and LaTeX tabs have a movable divider in Split, laid out by the shell

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-7kw.10

## Context

The page draws the two sides of Split and the divider for Markdown, tables, logs and the other formats it renders (ADR 0170). An
HTML tab's page and a LaTeX tab's PDF are separate WebView2 controls beside the editor (ADR 0406, 0203). The shell gave each half
the width, and nothing could change that.

## Decision

- `SplitDivider`, a WPF element in a column of its own between the two controls: they are native windows, and WPF cannot draw over
  them.
- It behaves like the page's divider: 15 to 85 percent for the editor; Left and Right move it by 2 percent, Home and End go to the
  limits, Enter to the middle. Dragging does not take the keyboard from the document.
- UI Automation sees a thumb named "Resize editor and preview" with a range value in percent, which a client can set.
- The place belongs to the tab (`DocumentTabViewModel.SplitShare`). It stays when the tab shows another view or moves to another
  window. It is not saved with the session, as with the page's divider.

## Consequences

- Both sides are resized while the divider is dragged. A page that takes long to lay out follows late.
- The limits and the key step are written twice, in `SplitShare` and in `viewLayout.ts`.

## Platforms

- **Logic:** limits, rounding and the tab's share are in ViewModels (`Layout/SplitShare.cs`); the shell draws and moves.
- **Platform services:** none.
- **macOS:** the shell's own split view, with the same limits from ViewModels.
- **iOS companion:** desktop only; the companion shows one side at a time.
- **Data and protocol:** none; nothing is stored or sent.
- **Web layer:** unchanged.
- **Linux (later):** as macOS.

## Alternatives considered

- **WPF's `GridSplitter`:** its limits are pixels, it moves by pixels, dragging takes the keyboard, and a screen reader gets no value.

## References

- SPEC 5.2; ADR 0170, 0203, 0406; folio-7kw.10.
- https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/GridSplitter.cs

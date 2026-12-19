using System.Windows.Threading;
using Folio.ViewModels.Focus;

namespace Folio.App.Wpf;

/// <summary>
/// The window's side of the Problems panel (folio-d64.10, ADR 0845): closing it, and giving it the keyboard when View, Problems or
/// View, Backlinks opens it. Nothing here activates the window.
/// </summary>
public partial class MainWindow
{
    private void WireProblems()
    {
        ProblemsPane.CloseRequested += OnProblemsCloseRequested;
        Model.Window.ProblemsPanelFocusRequested += OnProblemsPanelFocusRequested;
    }

    private void UnwireProblems()
    {
        ProblemsPane.CloseRequested -= OnProblemsCloseRequested;
        Model.Window.ProblemsPanelFocusRequested -= OnProblemsPanelFocusRequested;
    }

    private void OnProblemsCloseRequested(object? sender, EventArgs e)
    {
        bool hadKeyboard = ProblemsPane.IsKeyboardFocusWithin;
        Model.Window.IsProblemsPanelOpen = false;
        if (hadKeyboard)
        {
            // The panel took the keyboard with it: give it back to the document (the tab strip or, with no tab, the tree).
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (!FocusRegionNow(FocusRegion.TabStrip, Model.Window.ActiveTab, null, htmlView: false))
                {
                    FocusTree();
                }
            });
        }
    }

    /// <summary>View, Problems opened the panel: its list gets the keyboard once the panel is laid out.</summary>
    private void OnProblemsPanelFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ProblemsPane.FocusList());
}

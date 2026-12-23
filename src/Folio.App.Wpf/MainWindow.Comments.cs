using System.Windows.Threading;
using Folio.ViewModels.Focus;

namespace Folio.App.Wpf;

/// <summary>The window's side of the Comments panel (ADR 0869, third addendum): closing it. The panel moves the keyboard itself.</summary>
public partial class MainWindow
{
    private void WireComments() => CommentsPane.CloseRequested += OnCommentsCloseRequested;

    private void UnwireComments()
    {
        CommentsPane.CloseRequested -= OnCommentsCloseRequested;
        CommentsPane.Detach();
    }

    private void OnCommentsCloseRequested(object? sender, EventArgs e)
    {
        bool hadKeyboard = CommentsPane.IsKeyboardFocusWithin;
        Model.Window.IsCommentsPanelOpen = false;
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
}

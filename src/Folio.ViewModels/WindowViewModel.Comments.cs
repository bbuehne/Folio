namespace Folio.ViewModels;

/// <summary>The window's Comments panel (ADR 0869, third addendum). It shows the comments of the tab in front.</summary>
public sealed partial class WindowViewModel
{
    private bool _isCommentsPanelOpen;

    /// <summary>Whether the Comments panel is shown beside the document area. Per window; closed at the start.</summary>
    public bool IsCommentsPanelOpen
    {
        get => _isCommentsPanelOpen;
        set
        {
            if (SetProperty(ref _isCommentsPanelOpen, value))
            {
                if (value)
                {
                    ActiveTab?.Comments.OnShown();
                }

                RaiseStateChanged();
            }
        }
    }

    /// <summary>View, Comments: opens the panel and puts the keyboard in it, or closes it.</summary>
    public void ToggleCommentsPanel()
    {
        if (IsCommentsPanelOpen)
        {
            IsCommentsPanelOpen = false;
            return;
        }

        IsCommentsPanelOpen = true;
        ActiveTab?.Comments.FocusPanel();
    }

    /// <summary>
    /// Edit, Add Comment: opens the panel with the selected passage and a box for the text. When there can be no comment, the status bar
    /// says why and the panel stays as it is.
    /// </summary>
    public async Task AddCommentAsync()
    {
        if (ActiveTab is not { } tab)
        {
            return;
        }

        if (await tab.Comments.StartDraftAsync().ConfigureAwait(true) is { } reason)
        {
            tab.SetCommentNotice(reason);
        }
        else if (!_isClosed && ReferenceEquals(ActiveTab, tab) && tab.Comments.IsComposing)
        {
            IsCommentsPanelOpen = true;
            tab.Comments.FocusDraft();
        }
    }

    private void OnTabCommentsRequested(object? sender, EventArgs e)
    {
        if (!_isClosed && ReferenceEquals(sender, ActiveTab))
        {
            IsCommentsPanelOpen = true;
        }
    }
}

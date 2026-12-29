using Folio.App.Maui.WebHost;
using Folio.ViewModels;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Layout;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The Comments, Activity and Problems panels of the window (ADR 0899, 0900, 0901), and how wide the panels beside the document are: <see cref="SidePanelLayoutPlanner"/>
/// decides, as on Windows (ADR 0859).
/// </summary>
internal sealed partial class FolioWindowPage
{
    private const double FolderWidth = 260;
    private const double SearchWidth = 340;
    private const double SearchMinWidth = 260; // the three search options in one line
    private const double HistoryWidth = 300;
    private const double CommentsWidth = 320;
    private const double ActivityWidth = 320;
    private const double ProblemsWidth = 340;

    private readonly SidePanelOpenOrder _panelOrder = new();
    private CommentsPanel? _comments;
    private ActivityPanel? _activity;
    private ProblemsPanel? _problems;
    private bool _tabSwitched;
    private bool _fitting;

    private void DrawProblems()
    {
        bool shown = _window is { IsProblemsPanelOpen: true };
        if (shown == _problems is not null) return;
        if (shown)
        {
            _problems = new ProblemsPanel(_window!.Problems, OpenKeepingKeysAsync, () => _window!.IsProblemsPanelOpen = false, TookKeyboard, TakeKeyboard, _pages!.Dispatcher, _pages.Log);
            _root.Add(_problems, 5, 0);
            _root.SetRowSpan(_problems, 4);
        }
        else
        {
            bool hadKeyboard = _problems!.HasKeyboard;
            EndProblems();
            if (hadKeyboard) TakeKeyboard();
        }

        FitPanes();
    }

    private void EndProblems()
    {
        if (_problems is not { } problems) return;
        _root.Remove(problems);
        problems.Dispose();
        _problems = null;
    }

    private void DrawActivity()
    {
        bool shown = _window is { IsActivityPanelOpen: true };
        if (shown == _activity is not null) return;
        if (shown)
        {
            _activity = new ActivityPanel(_window!.ActivityFeed, OpenChanged, ShowChanges, () => _window!.IsActivityPanelOpen = false, TookKeyboard, TakeKeyboard, _pages!.Dispatcher);
            _root.Add(_activity, 4, 0);
            _root.SetRowSpan(_activity, 4);
        }
        else
        {
            bool hadKeyboard = _activity!.HasKeyboard;
            EndActivity();
            if (hadKeyboard) TakeKeyboard();
        }

        FitPanes();
    }

    private void EndActivity()
    {
        if (_activity is not { } activity) return;
        _root.Remove(activity);
        activity.Dispose();
        _activity = null;
    }

    private void OnActivityFocusRequested(object? sender, EventArgs e) => _pages!.Dispatcher.Post(() => _activity?.TakeKeyboard());

    private void OnFollowAnnounced(object? sender, string text) => CommentsPanel.Announce(text);

    private async void OpenChanged(ActivityRowViewModel row)
    {
        try
        {
            // A deleted file only gets a line in the panel: the keyboard stays there.
            if (row is { Kind: ActivityKind.Deleted, IsOpenInTab: false }) await row.OpenCommand.ExecuteAsync(null).ConfigureAwait(true);
            else await OpenKeepingKeysAsync(() => row.OpenCommand.ExecuteAsync(null), row.FullPath).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _pages?.Log.LogError(ex, "Opening a file from the Activity panel failed");
        }
    }

    private async void ShowChanges(ActivityRowViewModel row)
    {
        try
        {
            await row.ShowChangesCommand.ExecuteAsync(null).ConfigureAwait(true);
            if (_shown is { IsDiffViewOpen: true } tab && tab.FilePath == row.FullPath) TakeKeyboard();
        }
        catch (Exception ex)
        {
            _pages?.Log.LogError(ex, "Showing the changes of a file from the Activity panel failed");
        }
    }

    /// <summary>
    /// Follow Changes brings another file to the front while the user may be in a panel, in the folder or in a box to type in: then the
    /// keyboard stays there. Only when the text had it does the new text get it, because the old one is hidden.
    /// </summary>
    private bool IsKeyboardBesideText() =>
        (Handler?.PlatformView as UIView)?.Window is { } window && Holder(window) is { } holder && _history?.HasKeyboard != true
        && !(_editors.Handler?.PlatformView is UIView editors && holder.IsDescendantOfView(editors));

    /// <summary>Follow Changes waits while the user scrolls, clicks or presses keys in what the window shows, whichever view that is.</summary>
    private void WatchReader()
    {
        if (_editors.Handler?.PlatformView is not UIView editors) return;
        editors.AddGestureRecognizer(new ScrollWatch(NoteReader));
        editors.AddGestureRecognizer(new InputWatch(NoteReader));
    }

    private void NoteReader() => _window?.ActivityFeed.Follow.NoteUserActivity(FollowUserActivity.Scrolling);

    /// <summary>The comments of the tab in front, while the user has the panel open.</summary>
    /// <param name="stay">The keyboard stays in the panel when it was there, though another tab came to the front.</param>
    private void DrawComments(bool stay = false)
    {
        bool shown = _window is { IsCommentsPanelOpen: true };
        if (shown == _comments is not null && (!shown || ReferenceEquals(_comments!.Model, _shown?.Comments))) return;
        bool hadKeyboard = _comments?.HasKeyboard == true;
        EndComments();
        if (shown)
        {
            _comments = new CommentsPanel(_shown?.Comments, () => _window!.IsCommentsPanelOpen = false, TookKeyboard, TakeKeyboard, NoteReader, _pages!.Dispatcher);
            _root.Add(_comments, 3, 0);
            _root.SetRowSpan(_comments, 4);
        }

        if (hadKeyboard && shown && stay) _pages!.Dispatcher.Post(() => _comments?.TakeKeyboard());
        else if (hadKeyboard) TakeKeyboard(); // closed, or another tab came to the front
        FitPanes();
    }

    private void EndComments()
    {
        if (_comments is not { } comments) return;
        _root.Remove(comments);
        comments.Dispose();
        _comments = null;
    }

    /// <summary>The user opened the panel, or one of its two lists: that list gets the keyboard once it is laid out.</summary>
    private void OnProblemsFocusRequested(object? sender, EventArgs e) => _pages!.Dispatcher.Post(() => _problems?.TakeKeyboard());

    /// <summary>The text keeps enough room to read. A panel that does not fit closes, the one opened longest ago first.</summary>
    private void FitPanes()
    {
        // Closing a panel comes back here; so does the end of this window.
        if (_fitting || _window is not { } window) return;
        _fitting = true;
        try
        {
            List<SidePanelKind> open = [];
            if (_history is not null) open.Add(SidePanelKind.History);
            if (_comments is not null) open.Add(SidePanelKind.Comments);
            if (_activity is not null) open.Add(SidePanelKind.Activity);
            if (_problems is not null) open.Add(SidePanelKind.Problems);
            IReadOnlyList<SidePanelKind> order = _panelOrder.Update(open, _tabSwitched ? SidePanelKind.History : null);
            _tabSwitched = false;

            (double left, double least) = window switch
            {
                { FindInFiles.IsOpen: true } => (SearchWidth, SearchMinWidth),
                { IsSidebarVisible: true } => (FolderWidth, SidePanelLayoutPlanner.LeftPaneMinWidth),
                _ => (0, 0),
            };
            // Before the first layout there is no width: everything as wide as it likes, and the size comes next.
            double room = Width > 0 ? Width : double.PositiveInfinity;
            double text = window.ActiveTab?.ViewMode == ViewMode.Split ? SidePanelLayoutPlanner.SplitDocumentMinWidth : SidePanelLayoutPlanner.DocumentMinWidth;
            SidePanelPlan plan = SidePanelLayoutPlanner.Plan(room, text, left, least, [.. order.Select(Request)]);

            _folderColumn.Width = plan.LeftPaneWidth;
            _historyColumn.Width = plan.Widths.GetValueOrDefault(SidePanelKind.History);
            _commentsColumn.Width = plan.Widths.GetValueOrDefault(SidePanelKind.Comments);
            _activityColumn.Width = plan.Widths.GetValueOrDefault(SidePanelKind.Activity);
            _problemsColumn.Width = plan.Widths.GetValueOrDefault(SidePanelKind.Problems);
            foreach (SidePanelKind kind in plan.Close)
            {
                if (kind == SidePanelKind.History) _historyModel?.Close();
                else if (kind == SidePanelKind.Comments) window.IsCommentsPanelOpen = false;
                else if (kind == SidePanelKind.Activity) window.IsActivityPanelOpen = false;
                else window.IsProblemsPanelOpen = false;
            }
        }
        finally
        {
            _fitting = false;
        }
    }

    private SidePanelRequest Request(SidePanelKind kind) => kind switch
    {
        SidePanelKind.History => new(kind, HistoryWidth, SidePanelLayoutPlanner.PanelMinWidth, _history!.HasKeyboard),
        SidePanelKind.Comments => new(kind, CommentsWidth, SidePanelLayoutPlanner.PanelMinWidth, _comments!.HasKeyboard),
        SidePanelKind.Activity => new(kind, ActivityWidth, SidePanelLayoutPlanner.PanelMinWidth, _activity!.HasKeyboard),
        _ => new(kind, ProblemsWidth, SidePanelLayoutPlanner.PanelMinWidth, _problems!.HasKeyboard),
    };
}

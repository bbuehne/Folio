using Folio.ViewModels;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Layout;

namespace Folio.App.Maui.Views;

/// <summary>
/// The Problems panel of the window (ADR 0899), and how wide the panels beside the document are: <see cref="SidePanelLayoutPlanner"/>
/// decides, as on Windows (ADR 0859).
/// </summary>
internal sealed partial class FolioWindowPage
{
    private const double FolderWidth = 260;
    private const double SearchWidth = 340;
    private const double SearchMinWidth = 260; // the three search options in one line
    private const double HistoryWidth = 300;
    private const double ProblemsWidth = 340;

    private readonly SidePanelOpenOrder _panelOrder = new();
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
            _root.Add(_problems, 3, 0);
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
            _problemsColumn.Width = plan.Widths.GetValueOrDefault(SidePanelKind.Problems);
            foreach (SidePanelKind kind in plan.Close)
            {
                if (kind == SidePanelKind.History) _historyModel?.Close();
                else window.IsProblemsPanelOpen = false;
            }
        }
        finally
        {
            _fitting = false;
        }
    }

    private SidePanelRequest Request(SidePanelKind kind) => kind == SidePanelKind.History
        ? new(kind, HistoryWidth, SidePanelLayoutPlanner.PanelMinWidth, _history!.HasKeyboard)
        : new(kind, ProblemsWidth, SidePanelLayoutPlanner.PanelMinWidth, _problems!.HasKeyboard);
}

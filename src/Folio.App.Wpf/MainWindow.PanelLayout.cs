using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Folio.ViewModels;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Layout;

namespace Folio.App.Wpf;

/// <summary>
/// Keeps the document readable while side panels are open (folio-5xd.4, ADR 0859). The decision is
/// <see cref="SidePanelLayoutPlanner"/> (pure, unit tested); this part measures the window, applies the widths the plan gives and closes
/// the panels it says do not fit. Nothing a panel holds is lost by that: the panels keep their state in their view models.
/// </summary>
public partial class MainWindow
{
    /// <summary>The width of the active tab's History panel, set by the layout plan; the tab template binds to it.</summary>
    public static readonly DependencyProperty HistoryPanelWidthProperty =
        DependencyProperty.Register(nameof(HistoryPanelWidth), typeof(double), typeof(MainWindow), new PropertyMetadata(300.0));

    private const double HistoryPreferredWidth = 300;
    private const double CommentsPreferredWidth = 320;
    private const double ActivityPreferredWidth = 320;
    private const double ProblemsPreferredWidth = 340;
    private const double InboxPreferredWidth = 340;

    private readonly SidePanelOpenOrder _panelOrder = new();
    private DocumentTabViewModel? _layoutTab;
    private bool _planningPanels;
    private bool _tabSwitched;
    private double? _plannedSidebarWidth; // null while the pane is hidden or not planned yet

    /// <summary>The width the layout plan gives the History panel (layout units).</summary>
    public double HistoryPanelWidth
    {
        get => (double)GetValue(HistoryPanelWidthProperty);
        private set => SetValue(HistoryPanelWidthProperty, value);
    }

    private void WirePanelLayout()
    {
        ContentGrid.SizeChanged += OnPanelAreaSizeChanged;
        SidebarSplitter.DragCompleted += OnSidebarSplitterDragCompleted;
        Model.Window.PropertyChanged += OnWindowPanelPropertyChanged;
        TrackLayoutTab(Model.Window.ActiveTab);
    }

    private void UnwirePanelLayout()
    {
        ContentGrid.SizeChanged -= OnPanelAreaSizeChanged;
        SidebarSplitter.DragCompleted -= OnSidebarSplitterDragCompleted;
        Model.Window.PropertyChanged -= OnWindowPanelPropertyChanged;
        TrackLayoutTab(null);
    }

    private void OnPanelAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
        {
            UpdatePanelLayout();
        }
    }

    private void OnSidebarSplitterDragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        UpdatePanelLayout();
    }

    /// <summary>
    /// The splitter was moved (mouse or arrow keys) when the column is not as wide as the last plan made it. That width is what the
    /// left pane goes back to when there is room again; a width that only the plan gave is not.
    /// </summary>
    private void KeepSidebarWidth()
    {
        if (_plannedSidebarWidth is { } planned && SidebarColumn.Width is { IsAbsolute: true } now && Math.Abs(now.Value - planned) > 0.5)
        {
            _sidebarWidth = new GridLength(Math.Clamp(now.Value, SidebarColumn.MinWidth, SidebarColumn.MaxWidth));
        }

        _plannedSidebarWidth = null;
    }

    private void OnWindowPanelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WindowViewModel.ActiveTab):
                TrackLayoutTab(Model.Window.ActiveTab);
                _tabSwitched = true;
                UpdatePanelLayout();
                break;
            case nameof(WindowViewModel.IsCommentsPanelOpen):
            case nameof(WindowViewModel.IsActivityPanelOpen):
            case nameof(WindowViewModel.IsProblemsPanelOpen):
            case nameof(WindowViewModel.IsInboxPanelOpen):
            case nameof(WindowViewModel.ShowsLeftPane):
                UpdatePanelLayout();
                break;
        }
    }

    private void TrackLayoutTab(DocumentTabViewModel? tab)
    {
        if (ReferenceEquals(_layoutTab, tab))
        {
            return;
        }

        if (_layoutTab is not null)
        {
            _layoutTab.PropertyChanged -= OnLayoutTabPropertyChanged;
        }

        _layoutTab = tab;
        if (tab is not null)
        {
            tab.PropertyChanged += OnLayoutTabPropertyChanged;
        }
    }

    private void OnLayoutTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentTabViewModel.IsHistoryPanelOpen) or nameof(DocumentTabViewModel.ViewMode))
        {
            UpdatePanelLayout();
        }
    }

    private bool IsPanelOpen(SidePanelKind kind) => kind switch
    {
        SidePanelKind.History => Model.Window.ActiveTab?.IsHistoryPanelOpen == true,
        SidePanelKind.Comments => Model.Window.IsCommentsPanelOpen,
        SidePanelKind.Activity => Model.Window.IsActivityPanelOpen,
        SidePanelKind.Problems => Model.Window.IsProblemsPanelOpen,
        _ => Model.Window.IsInboxPanelOpen,
    };

    /// <summary>Measures the window, plans, applies. Safe to call at any time; it does nothing before the first layout.</summary>
    private void UpdatePanelLayout()
    {
        if (_planningPanels)
        {
            return;
        }

        _planningPanels = true;
        try
        {
            ApplyPanelPlan();
        }
        finally
        {
            _planningPanels = false;
        }
    }

    private void ApplyPanelPlan()
    {
        IReadOnlyList<SidePanelKind> order = _panelOrder.Update(
            Enum.GetValues<SidePanelKind>().Where(IsPanelOpen),
            cameWithTab: _tabSwitched ? SidePanelKind.History : null);
        _tabSwitched = false;

        bool leftShown = Model.Window.ShowsLeftPane;
        double width = ContentGrid.ActualWidth;
        if (width <= 0)
        {
            return; // not laid out yet: the first SizeChanged plans
        }

        double splitter = leftShown ? SidebarSplitter.DesiredSize.Width : 0; // its width and margins
        if (leftShown)
        {
            KeepSidebarWidth();
        }

        double leftPreferred = leftShown ? _sidebarWidth.Value : 0;
        double documentMin = Model.Window.ActiveTab?.ViewMode == ViewMode.Split
            ? SidePanelLayoutPlanner.SplitDocumentMinWidth
            : SidePanelLayoutPlanner.DocumentMinWidth;

        SidePanelRequest[] requests = [.. order.Select(Request)];
        SidePanelPlan plan = SidePanelLayoutPlanner.Plan(width - splitter, documentMin, leftPreferred, SidePanelLayoutPlanner.LeftPaneMinWidth, requests);

        if (leftShown)
        {
            SidebarColumn.MinWidth = Math.Min(140, plan.LeftPaneWidth);
            SidebarColumn.MaxWidth = plan.LeftPaneWidth + Math.Max(0, plan.DocumentWidth - documentMin); // the splitter may take what the document can spare
            SidebarColumn.Width = new GridLength(plan.LeftPaneWidth);
            _plannedSidebarWidth = plan.LeftPaneWidth;
        }

        foreach ((SidePanelKind kind, double panelWidth) in plan.Widths)
        {
            switch (kind)
            {
                case SidePanelKind.History: HistoryPanelWidth = panelWidth; break;
                case SidePanelKind.Comments: CommentsPane.Width = panelWidth; break;
                case SidePanelKind.Activity: ActivityPane.Width = panelWidth; break;
                case SidePanelKind.Problems: ProblemsPane.Width = panelWidth; break;
                default: InboxPane.Width = panelWidth; break;
            }
        }

        foreach (SidePanelKind kind in plan.Close)
        {
            ClosePanel(kind);
        }
    }

    private SidePanelRequest Request(SidePanelKind kind) => kind switch
    {
        SidePanelKind.History => new(kind, HistoryPreferredWidth, SidePanelLayoutPlanner.PanelMinWidth, HasKeyboard(HistoryPane)),
        SidePanelKind.Comments => new(kind, CommentsPreferredWidth, SidePanelLayoutPlanner.PanelMinWidth, CommentsPane.IsKeyboardFocusWithin),
        SidePanelKind.Activity => new(kind, ActivityPreferredWidth, SidePanelLayoutPlanner.PanelMinWidth, ActivityPane.IsKeyboardFocusWithin),
        SidePanelKind.Problems => new(kind, ProblemsPreferredWidth, SidePanelLayoutPlanner.PanelMinWidth, ProblemsPane.IsKeyboardFocusWithin),
        _ => new(kind, InboxPreferredWidth, SidePanelLayoutPlanner.PanelMinWidth, InboxPane.IsKeyboardFocusWithin),
    };

    private static bool HasKeyboard(UIElement? pane) => pane is { IsKeyboardFocusWithin: true };

    /// <summary>The History panel of the shown tab (it lives in the tab's content template), or null.</summary>
    private Controls.HistoryPanel? HistoryPane => FindDescendant<Controls.HistoryPanel>(TabHost);

    private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null)
        {
            return null;
        }

        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                return found;
            }

            if (FindDescendant<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    /// <summary>Closes a panel that does not fit, the way its own close button does (the keyboard goes back to the document).</summary>
    private void ClosePanel(SidePanelKind kind)
    {
        switch (kind)
        {
            case SidePanelKind.History:
                bool hadKeyboard = HasKeyboard(HistoryPane);
                Model.Window.ActiveTab?.HistoryPanel.Close();
                if (hadKeyboard)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusRegionNow(Folio.ViewModels.Focus.FocusRegion.TabStrip, Model.Window.ActiveTab, null, htmlView: false));
                }

                break;
            case SidePanelKind.Comments:
                OnCommentsCloseRequested(this, EventArgs.Empty);
                break;
            case SidePanelKind.Activity:
                OnActivityCloseRequested(this, EventArgs.Empty);
                break;
            case SidePanelKind.Problems:
                OnProblemsCloseRequested(this, EventArgs.Empty);
                break;
            default:
                OnInboxCloseRequested(this, EventArgs.Empty);
                break;
        }
    }
}

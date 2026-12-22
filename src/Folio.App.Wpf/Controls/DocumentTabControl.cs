using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Folio.ViewModels;

namespace Folio.App.Wpf.Controls;

/// <summary>A finished tab drag (ADR 0140): which tab, what the drop decided, and where the pointer held the tab.</summary>
/// <param name="Tab">The dragged tab.</param>
/// <param name="Decision">What the drop does (never <see cref="TabDragAction.None"/> or <see cref="TabDragAction.Cancel"/>).</param>
/// <param name="GrabOffset">
/// The pointer's offset from the source window's top-left corner, in the source window's DIPs, minus the dragged tab's
/// offset from the first tab: a torn-off window placed at the drop point minus this has its (only) tab under the pointer.
/// </param>
internal sealed class TabDragCompletedEventArgs(DocumentTabViewModel tab, TabDragDecision decision, Vector grabOffset) : EventArgs
{
    public DocumentTabViewModel Tab { get; } = tab;

    public TabDragDecision Decision { get; } = decision;

    public Vector GrabOffset { get; } = grabOffset;
}

/// <summary>
/// The document tab strip. A <see cref="TabControl"/> whose generated <see cref="TabItem"/>s get UI Automation
/// identity (AutomationId "DocumentTab", Name = tab title, HelpText = full path) and close on middle click.
/// Done here rather than with an ItemContainerStyle for the identity; the look of a tab is the shell's
/// <c>DocumentTabItemStyle</c> (Themes/Shell.xaml, ADR 0183), set by the window.
/// </summary>
/// <remarks>
/// Tabs can be dragged (ADR 0140): within the strip to reorder, onto another Folio window's strip to move there, or out
/// of the window to tear off. The decision logic is <see cref="TabDragTracker"/>; this control feeds it screen points
/// from the mouse (captured, so moves outside the window still arrive), draws the insertion indicator and raises
/// <see cref="TabDragCompleted"/>. The window carries the decision out. Escape or lost capture cancels.
/// </remarks>
public sealed class DocumentTabControl : TabControl
{
    /// <summary>Runs when a tab is middle-clicked or its close button is pressed; the parameter is the tab view model.</summary>
    public static readonly DependencyProperty CloseTabCommandProperty = DependencyProperty.Register(
        nameof(CloseTabCommand), typeof(ICommand), typeof(DocumentTabControl));

    /// <summary>Within this distance (DIPs) of the strip a drag reorders; beyond it, it tears off.</summary>
    internal const double TearOffDistanceDips = 40;

    /// <summary>Extra height (DIPs) above and below another window's strip that still counts as dropping on it.</summary>
    internal const double StripSlopDips = 12;

    private static DocumentTabControl? s_indicatorOwner;

    private TabInsertionAdorner? _indicator;
    private TabDragTracker? _drag;
    private DocumentTabViewModel? _dragTab;
    private Vector _grabOffset;
    private bool _ending;

    /// <summary>
    /// Space (DIPs) kept free at the right end of the tab row for controls drawn over it (the view-mode buttons, ADR 0837):
    /// added to the right margin of the template's tab panel, so tabs wrap before they reach the controls.
    /// </summary>
    public static readonly DependencyProperty HeaderEndInsetProperty = DependencyProperty.Register(
        nameof(HeaderEndInset), typeof(double), typeof(DocumentTabControl),
        new PropertyMetadata(0.0, (d, _) => ((DocumentTabControl)d).ApplyHeaderEndInset()));

    private TabPanel? _headerPanel;
    private double _headerPanelBaseRight;

    public double HeaderEndInset
    {
        get => (double)GetValue(HeaderEndInsetProperty);
        set => SetValue(HeaderEndInsetProperty, value);
    }

    /// <summary>
    /// The element at the right end of the tab row (the view-mode buttons, ADR 0837). The control places it in the template's grid
    /// right after the tab headers and before the document, so Tab and the UI Automation tree reach the tab headers, then it,
    /// then the document, as on screen (WCAG 2.4.3, folio-fnl); a sibling of the control in the window could only come before or after both.
    /// Once placed it is a child of that grid, so its data context is the control's.
    /// </summary>
    public static readonly DependencyProperty HeaderEndProperty = DependencyProperty.Register(
        nameof(HeaderEnd), typeof(UIElement), typeof(DocumentTabControl),
        new PropertyMetadata(null, (d, e) => ((DocumentTabControl)d).OnHeaderEndChanged((UIElement?)e.OldValue, (UIElement?)e.NewValue)));

    public UIElement? HeaderEnd
    {
        get => (UIElement?)GetValue(HeaderEndProperty);
        set => SetValue(HeaderEndProperty, value);
    }

    private void OnHeaderEndChanged(UIElement? oldValue, UIElement? newValue)
    {
        if (oldValue is not null)
        {
            DetachHeaderEnd(oldValue);
        }

        AttachHeaderEnd();
    }

    private static void DetachHeaderEnd(UIElement element)
    {
        if (VisualTreeHelper.GetParent(element) is Panel parent)
        {
            parent.Children.Remove(element);
        }
    }

    /// <summary>Puts <see cref="HeaderEnd"/> into the header panel's grid, in the header's row and column, right after the header panel.</summary>
    private void AttachHeaderEnd()
    {
        if (HeaderEnd is not { } end || _headerPanel?.Parent is not Grid grid)
        {
            return;
        }

        DetachHeaderEnd(end);
        Grid.SetRow(end, Grid.GetRow(_headerPanel));
        Grid.SetColumn(end, Grid.GetColumn(_headerPanel));
        Grid.SetColumnSpan(end, Grid.GetColumnSpan(_headerPanel));
        grid.Children.Insert(grid.Children.IndexOf(_headerPanel) + 1, end);
    }

    /// <summary>
    /// The default tab control peer exposes only the tab items (the selected one holds the document), so an element living in the
    /// template, like <see cref="HeaderEnd"/>, would be missing from the UI Automation tree (folio-fnl: CI could not find the view-mode
    /// buttons). This one lists the tab items first and then the header-end element's own peer with its buttons.
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new DocumentTabControlAutomationPeer(this);

    private sealed class DocumentTabControlAutomationPeer(DocumentTabControl owner) : TabControlAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(DocumentTabControl);

        protected override List<AutomationPeer>? GetChildrenCore()
        {
            List<AutomationPeer>? children = base.GetChildrenCore();
            if (owner.HeaderEnd is { } end && end.Visibility == Visibility.Visible && UIElementAutomationPeer.CreatePeerForElement(end) is { } peer)
            {
                children ??= [];
                children.Add(peer);
            }

            return children;
        }
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        if (HeaderEnd is { } previous)
        {
            DetachHeaderEnd(previous);
        }

        base.OnApplyTemplate();
        _headerPanel = FindHeaderPanel(this);
        _headerPanelBaseRight = _headerPanel?.Margin.Right ?? 0;
        ApplyHeaderEndInset();
        AttachHeaderEnd();
    }

    private void ApplyHeaderEndInset()
    {
        if (_headerPanel is { } panel)
        {
            Thickness margin = panel.Margin;
            panel.Margin = new Thickness(margin.Left, margin.Top, _headerPanelBaseRight + Math.Max(0, HeaderEndInset), margin.Bottom);
        }
    }

    private static TabPanel? FindHeaderPanel(DependencyObject node)
    {
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            if (child is TabPanel { IsItemsHost: true } panel)
            {
                return panel;
            }

            if (child is not TabItem && FindHeaderPanel(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public ICommand? CloseTabCommand
    {
        get => (ICommand?)GetValue(CloseTabCommandProperty);
        set => SetValue(CloseTabCommandProperty, value);
    }

    /// <summary>Identifies this strip's window in drop targets (the shell sets its <c>WindowViewModel</c>); this control by default.</summary>
    internal object? StripOwner { get; set; }

    /// <summary>Hit-tests other windows' strips during a drag; null: tabs can only be reordered or torn off.</summary>
    internal ITabStripLocator? StripLocator { get; set; }

    /// <summary>Raised when a drag ends with something to do (reorder, move, tear off).</summary>
    internal event EventHandler<TabDragCompletedEventArgs>? TabDragCompleted;

    /// <summary>True while a tab is being dragged (past the threshold).</summary>
    internal bool IsDragging => _drag is { IsDragging: true, IsFinished: false };

    /// <summary>The insertion indicator's bar in this control's coordinates, or null when none is shown.</summary>
    internal Rect? IndicatorBar => _indicator is { Bar.IsEmpty: false } indicator ? indicator.Bar : null;

    /// <summary>This strip as a drop target, in screen device pixels.</summary>
    internal TabStripTarget GetStripTarget()
    {
        var tabs = new List<Rect>(Items.Count);
        foreach (object item in Items)
        {
            if (ItemContainerGenerator.ContainerFromItem(item) is TabItem { IsVisible: true } container)
            {
                tabs.Add(ScreenBounds(container));
            }
        }

        Rect strip = Rect.Empty;
        if (tabs.Count > 0 && PresentationSource.FromVisual(this) is not null)
        {
            Rect control = ScreenBounds(this);
            double top = tabs.Min(t => t.Top);
            double bottom = tabs.Max(t => t.Bottom);
            strip = new Rect(control.Left, top, control.Width, bottom - top);
        }

        return new TabStripTarget(StripOwner ?? this, strip, tabs, this, FlowDirection == FlowDirection.RightToLeft);
    }

    /// <summary>Starts tracking a press on <paramref name="tab"/> at <paramref name="screenPoint"/> (device pixels). Not a drag until the pointer moves past the threshold.</summary>
    internal void BeginDrag(DocumentTabViewModel tab, Point screenPoint)
    {
        EndDrag();
        int index = Items.IndexOf(tab);
        TabStripTarget source = GetStripTarget();
        if (index < 0 || index >= source.Tabs.Count)
        {
            return;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        _drag = new TabDragTracker(
            source,
            index,
            screenPoint,
            StripLocator ?? NoOtherStrips.Instance,
            new Size(SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX, SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY),
            TearOffDistanceDips * dpi.DpiScaleY,
            StripSlopDips * dpi.DpiScaleY);
        _dragTab = tab;
        _grabOffset = GrabOffset(screenPoint, source, index, dpi);
    }

    /// <summary>The pointer moved to <paramref name="screenPoint"/> with the button down.</summary>
    internal TabDragDecision DragTo(Point screenPoint)
    {
        if (_drag is null)
        {
            return TabDragDecision.Nothing(screenPoint);
        }

        bool wasDragging = _drag.IsDragging;
        TabDragDecision decision = _drag.Move(screenPoint);
        if (_drag.IsDragging && !wasDragging && !IsMouseCaptured && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            // Keep receiving moves and the release outside the window. Only for a real press (synthetic drags in tests never capture).
            Mouse.Capture(this, CaptureMode.SubTree);
        }

        ShowIndicator(decision);
        return decision;
    }

    /// <summary>The button was released at <paramref name="screenPoint"/>: finishes the drag and raises <see cref="TabDragCompleted"/> if it does something.</summary>
    internal TabDragDecision DropAt(Point screenPoint)
    {
        if (_drag is null || _dragTab is null)
        {
            return TabDragDecision.Nothing(screenPoint);
        }

        TabDragDecision decision = _drag.Drop(screenPoint);
        DocumentTabViewModel tab = _dragTab;
        Vector grab = _grabOffset;
        EndDrag();
        if (decision.Action is TabDragAction.Reorder or TabDragAction.MoveToWindow or TabDragAction.TearOff)
        {
            TabDragCompleted?.Invoke(this, new TabDragCompletedEventArgs(tab, decision, grab));
        }

        return decision;
    }

    /// <summary>Escape or lost capture: the drag ends, nothing changes.</summary>
    internal void CancelDrag()
    {
        _drag?.Cancel();
        EndDrag();
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is not TabItem tabItem || item is not DocumentTabViewModel)
        {
            return;
        }

        AutomationProperties.SetAutomationId(tabItem, "DocumentTab");
        tabItem.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(DocumentTabViewModel.Title)));
        tabItem.SetBinding(AutomationProperties.HelpTextProperty, new Binding(nameof(DocumentTabViewModel.TabAccessibleDescription)));
        // The tab color in words (ADR 0823): color is never the only cue.
        tabItem.SetBinding(AutomationProperties.ItemStatusProperty, new Binding(nameof(DocumentTabViewModel.ColorDescription)));
        tabItem.SetBinding(ToolTipProperty, new Binding(nameof(DocumentTabViewModel.TabHoverText)));
        tabItem.ContextMenu ??= new ContextMenu();
        AutomationProperties.SetAutomationId(tabItem.ContextMenu, TabContextMenu.AutomationId);
        tabItem.MouseUp -= OnTabMouseUp;
        tabItem.MouseUp += OnTabMouseUp;
        tabItem.ContextMenuOpening -= OnTabContextMenuOpening;
        tabItem.ContextMenuOpening += OnTabContextMenuOpening;
    }

    // The menu is rebuilt each time it opens (folio-7s4): Tab Color... is enabled only when the tab can open the dialog.
    private static void OnTabContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is TabItem { DataContext: DocumentTabViewModel tab, ContextMenu: { } menu })
        {
            TabContextMenu.Populate(menu, tab);
        }
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        if (element is TabItem tabItem)
        {
            tabItem.MouseUp -= OnTabMouseUp;
            tabItem.ContextMenuOpening -= OnTabContextMenuOpening;
        }

        base.ClearContainerForItemOverride(element, item);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        // A press on a tab header (not its close button, not the content area) may start a drag.
        if (e.OriginalSource is DependencyObject source && FindAncestor<ButtonBase>(source) is null &&
            FindAncestor<TabItem>(source) is { DataContext: DocumentTabViewModel tab } item &&
            ReferenceEquals(ItemsControl.ItemsControlFromItemContainer(item), this))
        {
            BeginDrag(tab, PointToScreen(e.GetPosition(this)));
        }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_drag is null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CancelDrag(); // the release happened where this control did not see it
            return;
        }

        DragTo(PointToScreen(e.GetPosition(this)));
        if (IsDragging)
        {
            e.Handled = true;
        }
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (_drag is null)
        {
            return;
        }

        bool dragging = _drag.IsDragging;
        DropAt(PointToScreen(e.GetPosition(this)));
        e.Handled = dragging;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_ending && IsDragging)
        {
            CancelDrag();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsDragging)
        {
            CancelDrag();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private static Rect ScreenBounds(FrameworkElement element)
    {
        Point topLeft = element.PointToScreen(new Point(0, 0));
        Point bottomRight = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
        return new Rect(topLeft, bottomRight);
    }

    private static T? FindAncestor<T>(DependencyObject? node)
        where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T found)
            {
                return found;
            }

            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return null;
    }

    private Vector GrabOffset(Point screenPoint, TabStripTarget source, int index, DpiScale dpi)
    {
        if (Window.GetWindow(this) is not { } window)
        {
            return default;
        }

        // Window.Left/Top are DIPs of the window's monitor (per-monitor v2, ADR 0102), like the screen point divided by
        // this window's scale; the tab's offset from the first tab is in device pixels of the same monitor.
        double x = (screenPoint.X / dpi.DpiScaleX) - window.Left - ((source.Tabs[index].Left - source.Tabs[0].Left) / dpi.DpiScaleX);
        double y = (screenPoint.Y / dpi.DpiScaleY) - window.Top;
        return new Vector(x, y);
    }

    private void ShowIndicator(TabDragDecision decision)
    {
        // Shown while the pointer is over a strip (own or another window's); hidden for tear-off and below the threshold.
        DocumentTabControl? owner = IsDragging && decision.Slot >= 0 ? decision.Target?.Visual : null;
        if (!ReferenceEquals(s_indicatorOwner, owner))
        {
            s_indicatorOwner?.HideIndicator();
            s_indicatorOwner = owner;
        }

        owner?.PlaceIndicator(decision.MarkTab, decision.MarkAfter);
    }

    /// <summary>Draws the indicator on the edge of tab <paramref name="markTab"/>: before it, or <paramref name="after"/> it (on that tab's row).</summary>
    private void PlaceIndicator(int markTab, bool after)
    {
        var tabs = new List<Rect>(Items.Count);
        foreach (object item in Items)
        {
            if (ItemContainerGenerator.ContainerFromItem(item) is TabItem { IsVisible: true } container)
            {
                tabs.Add(container.TransformToAncestor(this).TransformBounds(new Rect(container.RenderSize)));
            }
        }

        if (tabs.Count == 0)
        {
            return;
        }

        if (_indicator is null)
        {
            if (AdornerLayer.GetAdornerLayer(this) is not { } layer)
            {
                return; // No adorner layer (no AdornerDecorator above): the drag still works, without the bar.
            }

            _indicator = new TabInsertionAdorner(this);
            layer.Add(_indicator);
        }

        Rect bar = TabInsertionGeometry.Bar(tabs, Math.Clamp(markTab, 0, tabs.Count - 1), after, FlowDirection == FlowDirection.RightToLeft);
        _indicator.Place(bar.X, bar.Y, bar.Height);
    }

    private void HideIndicator()
    {
        if (_indicator is null)
        {
            return;
        }

        AdornerLayer.GetAdornerLayer(this)?.Remove(_indicator);
        _indicator = null;
    }

    private void EndDrag()
    {
        _ending = true;
        try
        {
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }
        }
        finally
        {
            _ending = false;
        }

        if (s_indicatorOwner is not null)
        {
            s_indicatorOwner.HideIndicator();
            s_indicatorOwner = null;
        }

        _drag = null;
        _dragTab = null;
    }

    private void OnTabMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is TabItem { DataContext: DocumentTabViewModel tab } &&
            CloseTabCommand is { } command && command.CanExecute(tab))
        {
            e.Handled = true;
            command.Execute(tab);
        }
    }

    /// <summary>No other windows: drags can only reorder or tear off.</summary>
    private sealed class NoOtherStrips : ITabStripLocator
    {
        public static readonly NoOtherStrips Instance = new();

        public TabStripTarget? StripAt(Point screenPoint) => null;
    }
}

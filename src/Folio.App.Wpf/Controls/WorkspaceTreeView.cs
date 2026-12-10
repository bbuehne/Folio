using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The workspace sidebar tree (folio-y2u.1). A <see cref="TreeView"/> whose rows can be "invoked" (double click, Enter, or the
/// UI Automation Invoke pattern), which runs <see cref="OpenItemCommand"/> with the row's data item; a right click selects the
/// row first so the context menu acts on it.
/// </summary>
internal sealed class WorkspaceTreeView : TreeView
{
    public static readonly DependencyProperty OpenItemCommandProperty = DependencyProperty.Register(
        nameof(OpenItemCommand), typeof(ICommand), typeof(WorkspaceTreeView));

    /// <summary>Run with the data item of an invoked row.</summary>
    public ICommand? OpenItemCommand
    {
        get => (ICommand?)GetValue(OpenItemCommandProperty);
        set => SetValue(OpenItemCommandProperty, value);
    }

    /// <summary>Runs <see cref="OpenItemCommand"/> for <paramref name="item"/>.</summary>
    internal void InvokeItem(object? item)
    {
        if (item is not null && OpenItemCommand is { } command && command.CanExecute(item))
        {
            command.Execute(item);
        }
    }

    protected override DependencyObject GetContainerForItemOverride() => new WorkspaceTreeViewItem();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is WorkspaceTreeViewItem;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SelectedItem is { } item)
        {
            InvokeItem(item);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
        // The context menu acts on the selection: select the row under the pointer first.
        if (FindItem(e.OriginalSource as DependencyObject) is { } row)
        {
            row.IsSelected = true;
            row.Focus();
        }

        base.OnPreviewMouseRightButtonDown(e);
    }

    internal static WorkspaceTreeViewItem? FindItem(DependencyObject? node)
    {
        while (node is not null and not WorkspaceTreeViewItem)
        {
            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return node as WorkspaceTreeViewItem;
    }

    private sealed class Peer(WorkspaceTreeView owner) : TreeViewAutomationPeer(owner)
    {
        protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new DataItemPeer(item, this, null);
    }

    /// <summary>A tree row's UIA peer: the usual expand, select and scroll patterns plus Invoke (open).</summary>
    internal sealed class DataItemPeer(object item, ItemsControlAutomationPeer itemsControlPeer, TreeViewDataItemAutomationPeer? parent)
        : TreeViewDataItemAutomationPeer(item, itemsControlPeer, parent), IInvokeProvider
    {
        public override object GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke()
        {
            if (!IsEnabled())
            {
                throw new ElementNotEnabledException();
            }

            DependencyObject? node = ItemsControlAutomationPeer?.Owner;
            while (node is not null and not WorkspaceTreeView)
            {
                node = VisualTreeHelper.GetParent(node);
            }

            if (node is WorkspaceTreeView tree)
            {
                object target = Item;
                tree.Dispatcher.BeginInvoke(() => tree.InvokeItem(target)); // UIA calls must not block on the operation
            }
        }
    }
}

/// <summary>A row of <see cref="WorkspaceTreeView"/>; double click invokes it.</summary>
internal sealed class WorkspaceTreeViewItem : TreeViewItem
{
    public WorkspaceTreeViewItem()
    {
        // Implicit (theme) styles match the exact type: take the Fluent TreeViewItem style explicitly.
        SetResourceReference(StyleProperty, typeof(TreeViewItem));
        SetBinding(IsExpandedProperty, new System.Windows.Data.Binding("IsExpanded") { Mode = System.Windows.Data.BindingMode.TwoWay });
        SetBinding(IsSelectedProperty, new System.Windows.Data.Binding("IsSelected") { Mode = System.Windows.Data.BindingMode.TwoWay });
        SetBinding(AutomationProperties.NameProperty, new System.Windows.Data.Binding("Name"));
        SetBinding(AutomationProperties.ItemStatusProperty, new System.Windows.Data.Binding("Kind"));
    }

    protected override DependencyObject GetContainerForItemOverride() => new WorkspaceTreeViewItem();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is WorkspaceTreeViewItem;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        // The event bubbles through the parent rows: only the row that was double clicked acts.
        if (!e.Handled && WorkspaceTreeView.FindItem(e.OriginalSource as DependencyObject) == this)
        {
            e.Handled = true;
            Tree()?.InvokeItem(DataContext);
        }
    }

    private WorkspaceTreeView? Tree()
    {
        DependencyObject? node = this;
        while (node is not null and not WorkspaceTreeView)
        {
            node = VisualTreeHelper.GetParent(node);
        }

        return node as WorkspaceTreeView;
    }

    private sealed class Peer(WorkspaceTreeViewItem owner) : TreeViewItemAutomationPeer(owner)
    {
        protected override ItemAutomationPeer CreateItemAutomationPeer(object item) =>
            new WorkspaceTreeView.DataItemPeer(item, this, EventsSource as TreeViewDataItemAutomationPeer);
    }
}

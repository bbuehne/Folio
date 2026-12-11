using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shared tree of the workspace sidebar and the Find in Files results (<see cref="WorkspaceTreeView"/>): its rows take
/// their data item's state (expanded, selected, accessible name) when they are prepared, before their first layout
/// (folio-00c, ADR 0505). The window is off-screen and never activated (TestWindows); no real input is sent.
/// </summary>
public sealed class WorkspaceTreeViewTests(WpfUiThread ui)
{
    [Fact]
    public Task Expanded_rows_are_laid_out_expanded_from_the_start_so_only_the_visible_rows_are_realized() => ui.RunAsync(async () =>
    {
        // 40 expanded parents of 30 children each: 1,240 rows, about 20 of which fit in the window.
        var items = new ObservableCollection<Node>(Enumerable.Range(0, 40).Select(i => new Node($"parent {i}", Enumerable.Range(0, 30).Select(j => new Node($"child {i}.{j}", [])))));
        (Window host, WorkspaceTreeView tree) = Show();
        try
        {
            // A row that turns expanded after it was measured was first laid out collapsed (one header high): the panel then
            // realized parents to fill the view with header-high rows, and each expanded with all its children in the next
            // pass. Before folio-00c the rows' bindings attached only after the first layout and this realized ~300 rows.
            int expandedAfterMeasure = 0;
            tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is TreeViewItem row && row.DesiredSize.Height > 0)
                {
                    expandedAfterMeasure++;
                }
            }));

            tree.ItemsSource = items;
            await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

            Assert.Equal(0, expandedAfterMeasure);
            int realized = Realized(tree);
            Assert.True(realized is > 0 and < 100, $"{realized} rows realized; about 20 fit in the window");
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public Task A_row_follows_its_item_and_writes_expanded_and_selected_back() => ui.RunAsync(async () =>
    {
        var child = new Node("child", []);
        var parent = new Node("parent", [child]) { IsExpanded = false };
        var items = new ObservableCollection<Node> { parent };
        (Window host, WorkspaceTreeView tree) = Show();
        try
        {
            tree.ItemsSource = items;
            await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            var row = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(parent);
            Assert.False(row.IsExpanded);
            Assert.Equal("parent", AutomationProperties.GetName(row));
            Assert.Equal("Kind of parent", AutomationProperties.GetItemStatus(row));

            parent.IsExpanded = true; // item to row
            Assert.True(row.IsExpanded);
            row.IsSelected = true; // row to item
            Assert.True(parent.IsSelected);

            await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            var childRow = (TreeViewItem)row.ItemContainerGenerator.ContainerFromItem(child);
            Assert.Equal("child", AutomationProperties.GetName(childRow));
            childRow.IsSelected = true;
            Assert.True(child.IsSelected);
            Assert.False(parent.IsSelected);
        }
        finally
        {
            host.Close();
        }
    });

    private static (Window Host, WorkspaceTreeView Tree) Show()
    {
        var tree = new WorkspaceTreeView();
        VirtualizingPanel.SetIsVirtualizing(tree, true);
        VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        tree.Resources.Add(new DataTemplateKey(typeof(Node)), XamlReader.Parse(
            "<HierarchicalDataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ItemsSource=\"{Binding Children}\">" +
            "<TextBlock Text=\"{Binding Name}\" /></HierarchicalDataTemplate>"));
        var host = TestWindows.MakeNonActivating(new Window { Width = 360, Height = 600, Content = tree });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        tree.SetResourceReference(FrameworkElement.StyleProperty, typeof(TreeView));
        host.Show();
        return (host, tree);
    }

    private static int Realized(DependencyObject node)
    {
        int count = node is TreeViewItem ? 1 : 0;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            count += Realized(VisualTreeHelper.GetChild(node, i));
        }

        return count;
    }

    /// <summary>A tree item with the properties the shell's rows bind (IsExpanded, IsSelected, Name, Kind).</summary>
    public sealed class Node(string name, IEnumerable<Node> children) : INotifyPropertyChanged
    {
        private bool _isExpanded = true;
        private bool _isSelected;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name { get; } = name;

        public string Kind => $"Kind of {Name}";

        public IReadOnlyList<Node> Children { get; } = [.. children];

        public bool IsExpanded
        {
            get => _isExpanded;
            set => Set(ref _isExpanded, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => Set(ref _isSelected, value);
        }

        private void Set(ref bool field, bool value, [CallerMemberName] string? property = null)
        {
            if (field != value)
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }
    }
}

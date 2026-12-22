using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Workspace;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// A folder that cannot be listed (folio-927.2): the workspace tree shows a warning icon and a tooltip, and the row's UI
/// Automation name carries the same text ("docs, <c>message</c> Showing the last listing."), read through the peers a screen
/// reader gets. Nothing announces it on its own. The tree is hosted in an invisible HwndSource; no window is shown.
/// </summary>
public sealed class WorkspaceTreeListingWarningTests(WpfUiThread ui) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    [Fact]
    public Task A_folder_whose_listing_failed_says_so_in_the_name_a_screen_reader_reads() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        File.WriteAllText(Path.Combine(root, "readme.md"), "# Readme\n");
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        WindowViewModel window = app.NewWindow();
        await window.OpenFolderAsync(root);
        WorkspaceViewModel workspace = window.Workspace!;
        WorkspaceItemViewModel docs = workspace.Items.Single(i => i.Name == "docs");
        WorkspaceItemViewModel readme = workspace.Items.Single(i => i.Name == "readme.md");

        var tree = new WorkspaceTreeView { ItemsSource = workspace.Items };
        tree.Resources.Add(new DataTemplateKey(typeof(WorkspaceItemViewModel)), XamlReader.Parse(
            "<HierarchicalDataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ItemsSource=\"{Binding Children}\">" +
            "<TextBlock Text=\"{Binding Name}\" /></HierarchicalDataTemplate>"));
        using var host = new HwndSource(new HwndSourceParameters("folio-tree-test") { Width = 300, Height = 300, WindowStyle = 0 }) { RootVisual = tree };
        tree.UpdateLayout();
        await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

        var docsRow = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(docs);
        var readmeRow = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(readme);
        Assert.Equal("docs", NameOf(docsRow));
        Assert.Equal("Folder", AutomationProperties.GetItemStatus(docsRow));

        docs.Warning = "docs could not be read: access denied. Showing the last listing.";
        await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

        const string expected = "docs, docs could not be read: access denied. Showing the last listing.";
        Assert.Equal(expected, NameOf(docsRow)); // the row's own peer
        Assert.Equal("readme.md", NameOf(readmeRow)); // a row without a warning is unchanged

        // The data-item peer a client reaches through the tree peer says the same.
        AutomationPeer treePeer = UIElementAutomationPeer.CreatePeerForElement(tree);
        AutomationPeer item = treePeer.GetChildren().Single(c => c.GetName() == expected);
        Assert.Equal(AutomationControlType.TreeItem, item.GetAutomationControlType());

        docs.Warning = null;
        await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal("docs", NameOf(docsRow)); // cleared when a listing works again

        // Nothing raised an event on its own: the tree has no live setting.
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(tree));
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(docsRow));
    });

    private static string NameOf(UIElement row) => UIElementAutomationPeer.CreatePeerForElement(row).GetName();
}

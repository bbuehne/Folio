using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Input;
using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>Binding source of a <see cref="MainWindow"/>.</summary>
/// <param name="App">The application view model (commands, recent files, theme).</param>
/// <param name="Window">The window's own view model (tabs, active tab, title).</param>
/// <param name="CloseTab">Closes the tab passed as parameter (tab close button, middle click).</param>
/// <param name="OpenWorkspaceItem">Opens a workspace tree row: a file in a tab, a folder expanded or collapsed (folio-y2u.1).</param>
public sealed record MainWindowModel(AppViewModel App, WindowViewModel Window, ICommand CloseTab, ICommand OpenWorkspaceItem);

/// <summary>
/// One top-level window (SPEC 5.1). A thin view over <see cref="WindowViewModel"/>: the view models decide what
/// happens, this class wires menus and key bindings to the command registry and forwards window events.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ILogger _log;
    private bool _closeApproved;

    internal MainWindow(AppViewModel app, WindowViewModel window, ILogger log)
    {
        _log = log;
        Model = new MainWindowModel(
            app, window, new DelegateCommand<DocumentTabViewModel>(CloseTabAsync), new DelegateCommand<WorkspaceItemViewModel>(OpenWorkspaceItemAsync));
        DataContext = Model;
        InitializeComponent();
        Display.InterfaceScaling.Attach(this, scaleSize: false); // ADR 0734

        WorkspaceTree.OpenItemCommand = Model.OpenWorkspaceItem;
        WireToolbarCommands(SidebarHeader);
        WireToolbarCommands(FindPanel);
        WireMenuCommands(WorkspaceContextMenu);
        AddTreeKeyBindings();
        window.PropertyChanged += OnWindowPropertyChanged;
        UpdateSidebarColumn();

        WireMenuCommands(this);
        WireToolbarCommands(ViewToolbar);
        WireStatusButton(StatusEncodingButton, CommandIds.EncodingChange);
        WireStatusButton(StatusLineEndingButton, CommandIds.LineEndingChange);
        WireStatusButton(StatusZoomButton, CommandIds.ViewZoomReset);
        WireStatusButton(StatusInboxButton, CommandIds.ViewInbox);
        StatusWatchModeButton.Click += OnStatusWatchModeClick;
        AddKeyBindings(app.Commands);
        RebuildRecentMenu();
        app.PropertyChanged += OnAppPropertyChanged;
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OnBannerClick));
        WireRegionFocus();
        WireActivity();
        WireInbox();
        WireProblems();
        WirePanelLayout();
    }

    internal MainWindowModel Model { get; }

    /// <summary>
    /// Using a banner button marks this window as the one in use before its command runs (Click is raised before the
    /// command executes), so the confirmation a button opens (Reload with unsaved changes) is owned by this window even when
    /// it is not the active one (no-activate mode, or a window clicked through UI Automation). ADR 0360.
    /// </summary>
    private void OnBannerClick(object sender, RoutedEventArgs e)
    {
        for (DependencyObject? node = e.OriginalSource as DependencyObject; node is not null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is Controls.ExternalChangeBanner)
            {
                Model.App.NotifyWindowActivated(Model.Window);
                return;
            }
        }
    }

    /// <summary>
    /// The editors of this window's tabs (ADR 0130); set by the window manager before Show. Its keyboard routing gets
    /// this window's menu bar and the command gestures (ADR 0136).
    /// </summary>
    internal WebHost.WindowEditorHost? EditorHost
    {
        get => _editorHost;
        set
        {
            _editorHost = value;
            value?.Keyboard.Configure(
                MainMenu,
                Model.App.Commands.Commands.Select(c => c.DefaultGesture).OfType<string>(),
                WebHost.ShellKeyMap.PaneCommandsOf(Model.App.Commands.Commands.Select(c => (c.Id, c.DefaultGesture))));
        }
    }

    private WebHost.WindowEditorHost? _editorHost;

    protected override void OnClosed(EventArgs e)
    {
        EditorHost?.Dispose();
        base.OnClosed(e);
    }

    /// <summary>Closes the window because the view model decided so (<see cref="Services.WindowManager.CloseWindow"/>).</summary>
    internal void CloseFromViewModel()
    {
        _closeApproved = true;
        Model.App.PropertyChanged -= OnAppPropertyChanged;
        Model.Window.PropertyChanged -= OnWindowPropertyChanged;
        UnwireRegionFocus();
        UnwireActivity();
        UnwireInbox();
        UnwireProblems();
        UnwirePanelLayout();
        Close();
    }

    /// <summary>Restores a minimized window and brings it to the foreground (single-instance opens, ADR 0041).</summary>
    internal void BringToFront()
    {
        Services.ShellActivation.Restore(this);
        Show();
        if (!Services.ShellActivation.TryActivate(this))
        {
            // No foreground in automation and UI tests (ADR 0114), nor during the quiet start of a primary folio mcp started
            // (session restore activates its last active window through here; folio-cat). Record it as the active window instead.
            Model.App.NotifyWindowActivated(Model.Window);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Model.App.NotifyWindowActivated(Model.Window);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_closeApproved)
        {
            base.OnClosing(e);
            return;
        }

        // The title-bar X, Alt+Space > Close or the taskbar: ask the view model, which prompts for unsaved changes
        // and closes the view through the window manager when it is fine to (ADR 0063). At the end of the Windows session WPF
        // ignores Cancel and nothing asynchronous runs any more: SessionEndHandler has done the work by then (ADR 0856).
        e.Cancel = true;
        Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                await Model.Window.CloseAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Closing the window failed");
                throw;
            }
        });
    }

    private Task OpenWorkspaceItemAsync(WorkspaceItemViewModel item) =>
        Model.Window.Workspace is { } workspace ? workspace.OpenAsync(item) : Task.CompletedTask;

    /// <summary>
    /// The folder tree's own shortcuts (F2 renames, Delete recycles the selected row) come from the registry's scoped
    /// gestures, so the palette lists exactly what is bound here (folio-8gx.2, ADR 0815). Bound on the tree only, never
    /// on the window: in the editor those keys are the editor's.
    /// </summary>
    private void AddTreeKeyBindings()
    {
        foreach (FolioCommand command in Model.App.Commands.Commands)
        {
            if (command is { ScopedGesture: { } text, GestureScope: FolioCommand.FolderTreeScope } && KeyGestures.TryCreate(text) is { } gesture)
            {
                WorkspaceTree.InputBindings.Add(new KeyBinding(command, gesture));
            }
        }
    }

    private GridLength _sidebarWidth = new(260);

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindowViewModel.ShowsLeftPane))
        {
            UpdateSidebarColumn();
        }
    }

    /// <summary>
    /// The left pane (folder tree or Find in Files) keeps the width the user dragged it to while it is hidden. The layout plan
    /// (<see cref="UpdatePanelLayout"/>) may draw it narrower while the panels need room; the dragged width is not lost.
    /// </summary>
    private void UpdateSidebarColumn()
    {
        if (Model.Window.ShowsLeftPane)
        {
            SidebarColumn.MinWidth = 140;
            SidebarColumn.MaxWidth = double.PositiveInfinity;
            SidebarColumn.Width = _sidebarWidth;
            _plannedSidebarWidth = null;
        }
        else
        {
            KeepSidebarWidth();
            SidebarColumn.MinWidth = 0;
            SidebarColumn.MaxWidth = double.PositiveInfinity;
            SidebarColumn.Width = new GridLength(0);
        }
    }

    private Task CloseTabAsync(DocumentTabViewModel tab) =>
        Model.Window.Tabs.Contains(tab) ? Model.Window.CloseTabAsync(tab) : Task.CompletedTask;

    /// <summary>Menu items carry a command id in Tag; bind them to the registry entry, show its gesture, use the id as AutomationId.</summary>
    private void WireMenuCommands(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is MenuItem { Tag: string id } item)
            {
                if (!Model.App.Commands.TryGet(id, out FolioCommand? command))
                {
                    throw new InvalidOperationException($"Menu item '{item.Header}' refers to unknown command '{id}'.");
                }

                item.Command = command;
                // A shortcut the editor page takes itself (F8, ADR 0834), or the editor, the views and every text box take themselves
                // (Ctrl+Z, Ctrl+C and the rest, ADR 0851), is shown, never bound: the shell must not also act on it.
                string? shown = command!.DefaultGesture
                    ?? (command.GestureScope is FolioCommand.DocumentScope or FolioCommand.EditingScope ? command.ScopedGesture : null);
                item.InputGestureText = shown ?? string.Empty;
                AutomationProperties.SetAutomationId(item, id);
                if (shown is { } gesture)
                {
                    // Screen readers announce the shortcut from the UIA AcceleratorKey property.
                    AutomationProperties.SetAcceleratorKey(item, gesture);
                }
            }

            if (child is DependencyObject node)
            {
                WireMenuCommands(node);
            }
        }
    }

    /// <summary>
    /// The Edit menu opened (ADR 0851): whether Undo to Select All can run depends on where the keyboard is (a text box or a view),
    /// which no command hears about, so their state is read again now.
    /// </summary>
    private void OnEditMenuOpened(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            Model.App.NotifyEditCommandsChanged();
        }
    }

    /// <summary>A clickable status bar item runs a registry command (no argument: the command asks).</summary>
    private void WireStatusButton(System.Windows.Controls.Button button, string commandId)
    {
        if (!Model.App.Commands.TryGet(commandId, out FolioCommand? command))
        {
            throw new InvalidOperationException($"Status bar item refers to unknown command '{commandId}'.");
        }

        button.Command = command;
    }

    /// <summary>The status bar's watch mode item opens the three choices above it (ADR 0838): the same items as the tab's menu.</summary>
    private void OnStatusWatchModeClick(object sender, RoutedEventArgs e)
    {
        if (Model.Window.ActiveTab is not { } tab)
        {
            return;
        }

        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = StatusWatchModeButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
        };
        AutomationProperties.SetAutomationId(menu, "StatusBar_WatchModeMenu");
        Controls.WatchModeMenu.AddItems(menu, tab, "StatusBar_WatchMode_");
        menu.IsOpen = true;
    }

    /// <summary>Toolbar buttons carry a command id in Tag, like menu items: bind the registry command, name the button, show the gesture in its tooltip.</summary>
    private void WireToolbarCommands(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is System.Windows.Controls.Primitives.ButtonBase { Tag: string id } button)
            {
                if (!Model.App.Commands.TryGet(id, out FolioCommand? command))
                {
                    throw new InvalidOperationException($"Toolbar button '{button.Content}' refers to unknown command '{id}'.");
                }

                Controls.ToolbarButtonWiring.Apply(button, command!);
            }

            if (child is DependencyObject node)
            {
                WireToolbarCommands(node);
            }
        }
    }

    /// <summary>Every registry command with a default gesture becomes a window key binding (ADR 0025, 0064).</summary>
    private void AddKeyBindings(ICommandRegistry commands)
    {
        foreach (KeyBinding binding in KeyGestures.CreateKeyBindings(
            commands.Commands,
            c => _log.LogWarning("Gesture {Gesture} of {Command} cannot be a WPF key binding", c.DefaultGesture, c.Id)))
        {
            InputBindings.Add(binding);
        }
    }

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppViewModel.RecentFiles) or nameof(AppViewModel.RecentFolders))
        {
            RebuildRecentMenu();
        }
    }

    private void RebuildRecentMenu()
    {
        OpenRecentMenu.Items.Clear();
        IReadOnlyList<RecentEntry> recent = Model.App.RecentFiles;
        if (recent.Count == 0)
        {
            var none = new MenuItem { Header = "No recent files", IsEnabled = false };
            AutomationProperties.SetAutomationId(none, "RecentFile_None");
            OpenRecentMenu.Items.Add(none);
        }

        Model.App.Commands.TryGet(CommandIds.FileOpenRecent, out FolioCommand? openRecent);
        for (int i = 0; i < recent.Count; i++)
        {
            RecentEntry entry = recent[i];
            // The first nine are numbered with the number as the access key (folio-8gx.2, ADR 0815); underscores in the
            // path are doubled so they are not taken as access keys. Later ones are reached with the arrow keys.
            var item = new MenuItem
            {
                Header = RecentHeader(i, entry.Path),
                Command = openRecent,
                CommandParameter = entry.Path,
            };
            AutomationProperties.SetAutomationId(item, $"RecentFile_{i}");
            AutomationProperties.SetName(item, entry.Path);
            OpenRecentMenu.Items.Add(item);
        }

        // Recent folders are a section of the same submenu (folio-y2u.9, ADR 0525 addendum): the File menu has no free access
        // key for a second submenu, and the folders have no digits (those belong to the files), so they are reached with the arrow keys.
        IReadOnlyList<RecentEntry> folders = Model.App.RecentFolders;
        if (folders.Count == 0)
        {
            return;
        }

        OpenRecentMenu.Items.Add(new Separator());
        var heading = new MenuItem { Header = "Recent folders", IsEnabled = false };
        AutomationProperties.SetAutomationId(heading, "RecentFolder_Heading");
        OpenRecentMenu.Items.Add(heading);

        Model.App.Commands.TryGet(CommandIds.WorkspaceOpenRecentFolder, out FolioCommand? openFolder);
        for (int i = 0; i < folders.Count; i++)
        {
            RecentEntry entry = folders[i];
            var item = new MenuItem
            {
                Header = entry.Path.Replace("_", "__", StringComparison.Ordinal),
                Command = openFolder,
                CommandParameter = entry.Path,
            };
            AutomationProperties.SetAutomationId(item, $"RecentFolder_{i}");
            AutomationProperties.SetName(item, $"Folder {entry.Path}");
            OpenRecentMenu.Items.Add(item);
        }
    }

    /// <summary>"_1 C:\path" for the first nine recent files (Alt, F, R, 1 opens the newest), the escaped path after that.</summary>
    internal static string RecentHeader(int index, string path)
    {
        string escaped = path.Replace("_", "__", StringComparison.Ordinal);
        return index < 9 ? $"_{index + 1} {escaped}" : escaped;
    }
}

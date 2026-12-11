using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Controls;
using Folio.Core.Session;
using Folio.ViewModels;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IWindowManager"/>: one <see cref="MainWindow"/> per <see cref="WindowViewModel"/>. The view models
/// decide; this class mirrors their decisions onto real windows (ADR 0063). It is also the shell side of tab drag
/// (ADR 0140): it finds the Folio window under the pointer and carries out drops.
/// </summary>
internal sealed class WindowManager(ILogger log) : IWindowManager, ITabStripLocator, ITabDropShell
{
    private readonly Dictionary<WindowViewModel, MainWindow> _windows = [];

    /// <summary>Set by <see cref="NewWindowQuietly"/> for the one synchronous <see cref="ShowWindow"/> it causes.</summary>
    private bool _showQuietly;

    private AppViewModel? _app;

    /// <summary>The window of the most recently used window view model, for dialog ownership.</summary>
    public Window? MostRecentWindow =>
        _app?.MostRecentWindow is { } vm && _windows.TryGetValue(vm, out MainWindow? window) ? window : null;

    /// <summary>The window showing <paramref name="window"/>, or null (automation, ADR 0110).</summary>
    internal MainWindow? FindView(WindowViewModel window) => _windows.TryGetValue(window, out MainWindow? view) ? view : null;

    /// <summary>The editors of all windows (ADR 0130); null in shells without a web host (unit tests).</summary>
    public WebHost.EditorHostService? Editors { get; set; }

    /// <summary>Connects the app view model (it needs this manager in its constructor, so it is set afterwards).</summary>
    public void Attach(AppViewModel app) => _app = app;

    public void ShowWindow(WindowViewModel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        AppViewModel app = _app ?? throw new InvalidOperationException("Attach the AppViewModel before creating windows.");
        var view = new MainWindow(app, window, log);
        _windows[window] = view;
        WindowPlacementTracker.Attach(view, window); // restored placement before Show (session restore, ADR 0102)
        if (Editors is { } editors)
        {
            view.EditorHost = new WebHost.WindowEditorHost(view, window, editors);
        }

        view.TabHost.StripOwner = window;
        view.TabHost.StripLocator = this;
        view.TabHost.TabDragCompleted += (_, e) => OnTabDragCompleted(window, e);

        if (_showQuietly)
        {
            // A window the display commands open (folio mcp, ADR 0714): shown, never activated.
            view.ShowActivated = false;
        }

        ShellActivation.Show(view);
        if (ShellActivation.IsQuiet)
        {
            // The window is not activated (ADR 0114, quiet start), so OnActivated will not run; keep the app's notion of the
            // last active window as it would be after a normal, activating Show.
            app.NotifyWindowActivated(window);
        }
    }

    public void CloseWindow(WindowViewModel window)
    {
        if (_windows.Remove(window, out MainWindow? view))
        {
            WebHost.WindowEditorHost? host = view.EditorHost;
            host?.Dispose();
            Task drained = host?.WhenDrainedAsync() ?? Task.CompletedTask;
            if (drained.IsCompleted)
            {
                view.CloseFromViewModel();
                return;
            }

            // The window's last tab was moved out (drag to another window, merge) and its old editor is still handing
            // its last edits to Core (ADR 0141): the page must live until then, so hide the window now and close it after.
            view.Hide();
            _ = CloseWhenDrainedAsync(view, drained);
        }
    }

    private async Task CloseWhenDrainedAsync(MainWindow view, Task drained)
    {
        try
        {
            await drained.ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Releasing a moved tab's editor failed");
        }

        view.CloseFromViewModel();
    }

    /// <summary>
    /// Creates a window through <paramref name="app"/> the way <see cref="AppViewModel.NewWindow()"/> does, but shown without
    /// activation (display commands, ADR 0714). UI thread.
    /// </summary>
    public WindowViewModel NewWindowQuietly(AppViewModel app)
    {
        ArgumentNullException.ThrowIfNull(app);
        _showQuietly = true;
        try
        {
            return app.NewWindow();
        }
        finally
        {
            _showQuietly = false;
        }
    }

    public void ActivateWindow(WindowViewModel window)
    {
        if (_windows.TryGetValue(window, out MainWindow? view))
        {
            view.BringToFront();
        }
    }

    // The tab's content is data-bound, so the target window shows it as soon as the view models moved it. Its editor
    // is not re-parented: the source window's WindowEditorHost drains and releases it when the tab leaves, and the
    // target window creates a new one from Core's text and the saved view state when the tab is shown there (ADR 0130,
    // 0140).
    public void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to)
    {
        if (_windows.TryGetValue(from, out MainWindow? source))
        {
            source.EditorHost?.ReleaseMovedTab(tab);
        }
    }

    // ---- Tab drag (ADR 0140) ----------------------------------------------------------------------------------------

    /// <summary>The topmost visible Folio window under <paramref name="screenPoint"/> as a drop target; an empty window's whole client area is its strip.</summary>
    public TabStripTarget? StripAt(Point screenPoint)
    {
        nint hit = Interop.NativeMethods.WindowFromScreenPoint(screenPoint.X, screenPoint.Y);
        nint root = hit == 0 ? 0 : Interop.NativeMethods.GetAncestor(hit, Interop.NativeMethods.GaRoot);
        foreach ((WindowViewModel model, MainWindow view) in _windows)
        {
            if (root == 0 || new WindowInteropHelper(view).Handle != root || !view.IsVisible || view.WindowState == WindowState.Minimized)
            {
                continue;
            }

            if (model.Tabs.Count > 0)
            {
                return view.TabHost.GetStripTarget();
            }

            if (view.Content is FrameworkElement content && PresentationSource.FromVisual(content) is not null)
            {
                Point topLeft = content.PointToScreen(new Point(0, 0));
                Point bottomRight = content.PointToScreen(new Point(content.ActualWidth, content.ActualHeight));
                return new TabStripTarget(model, new Rect(topLeft, bottomRight), []);
            }
        }

        return null;
    }

    public double ScaleAt(Point screenPoint) => Interop.MonitorInterop.GetScaleAt(screenPoint.X, screenPoint.Y);

    public IReadOnlyList<PlacementRect> WorkAreas() => Interop.MonitorInterop.GetWorkAreas();

    public Size WindowSize(WindowViewModel window) =>
        _windows.TryGetValue(window, out MainWindow? view)
            ? view.WindowState == WindowState.Normal ? new Size(view.ActualWidth, view.ActualHeight) : view.RestoreBounds.Size
            : new Size(1100, 720);

    public void Activate(WindowViewModel window) => ActivateWindow(window);

    public void MoveWindow(WindowViewModel window, WindowPlacement placement)
    {
        if (_windows.TryGetValue(window, out MainWindow? view))
        {
            if (view.WindowState != WindowState.Normal)
            {
                view.WindowState = WindowState.Normal;
            }

            view.Left = placement.Bounds.Left;
            view.Top = placement.Bounds.Top;
        }
    }

    private void OnTabDragCompleted(WindowViewModel source, TabDragCompletedEventArgs e)
    {
        if (_app is { } app)
        {
            new TabDropHandler(app, this).Execute(source, e);
        }
    }
}

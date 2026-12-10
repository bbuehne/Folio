using System.Windows;
using Folio.ViewModels;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IWindowManager"/>: one <see cref="MainWindow"/> per <see cref="WindowViewModel"/>. The view models
/// decide; this class mirrors their decisions onto real windows (ADR 0063).
/// </summary>
internal sealed class WindowManager(ILogger log) : IWindowManager
{
    private readonly Dictionary<WindowViewModel, MainWindow> _windows = [];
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

        ShellActivation.Show(view);
        if (ShellActivation.NoActivate)
        {
            // The window is not activated (ADR 0114), so OnActivated will not run; keep the app's notion of the
            // last active window as it would be after a normal, activating Show.
            app.NotifyWindowActivated(window);
        }
    }

    public void CloseWindow(WindowViewModel window)
    {
        if (_windows.Remove(window, out MainWindow? view))
        {
            view.EditorHost?.Dispose();
            view.CloseFromViewModel();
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
    // is not re-parented: the source window's WindowEditorHost releases it when the tab leaves, and the target window
    // creates a new one from Core's text and the saved view state when the tab is shown there (ADR 0130).
    public void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to)
    {
    }
}

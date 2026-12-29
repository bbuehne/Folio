using Folio.App.Maui.Views;
using Folio.App.Maui.WebHost;
using Folio.ViewModels;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>
/// Joins Folio's windows (view models) to Mac windows (scenes). A window asked for by Folio takes a scene the Mac already opened, or
/// asks for a new one; a scene the Mac opens by itself gets a new Folio window. Main thread.
/// </summary>
internal sealed class MacWindowManager(Application application, IUiDispatcher dispatcher, ILogger log) : IWindowManager
{
    private readonly Dictionary<WindowViewModel, FolioWindow> _windows = [];
    private readonly List<FolioWindow> _empty = [];
    private AppViewModel? _app;
    private bool _ending;
    private bool _started;

    /// <summary>The user is in a document window now, or is taken to one.</summary>
    public event EventHandler? DocumentUsed;

    /// <summary>Set before the first Folio window exists.</summary>
    public EditorPages Editors { get; set; } = null!;

    /// <summary>The window that shows questions: the most recently used one, else any.</summary>
    public UIWindow? FrontWindow => (Front ?? _empty.FirstOrDefault())?.Handler?.PlatformView as UIWindow;

    /// <summary>The same, when it shows a Folio window.</summary>
    public FolioWindow? Front =>
        _app?.MostRecentWindow is { } recent && _windows.TryGetValue(recent, out FolioWindow? window) ? window : _windows.Values.FirstOrDefault();

    /// <summary>The window that has the tab.</summary>
    public FolioWindow? WindowOf(DocumentTabViewModel tab) => _windows.FirstOrDefault(w => w.Key.Tabs.Contains(tab)).Value;

    public void Attach(AppViewModel app) => _app = app;

    public void BeginEnd() => _ending = true;

    /// <summary>
    /// Folio's windows are there. The Mac opens the windows it remembers by itself, also after a crash; Folio restores its own, so the
    /// ones that are still empty go away. A window that comes after this is one the user asked the Mac for.
    /// </summary>
    public void EndStart()
    {
        _started = true;
        foreach (FolioWindow surplus in _empty.ToArray())
        {
            _empty.Remove(surplus);
            application.CloseWindow(surplus);
        }
    }

    /// <summary>The window of a scene the Mac opened: the first one of a start, or a new one the user asked the Mac for.</summary>
    public Window CreateForScene()
    {
        FolioWindow window = Create();
        _empty.Add(window);
        if (_started)
        {
            dispatcher.Post(() =>
            {
                if (_empty.Contains(window)) _app!.NewWindow();
            });
        }

        return window;
    }

    public void ShowWindow(WindowViewModel window)
    {
        if (_empty.Count > 0)
        {
            FolioWindow waiting = _empty[0];
            _empty.RemoveAt(0);
            Bind(waiting, window);
            return;
        }

        FolioWindow opened = Create();
        Bind(opened, window);
        application.OpenWindow(opened);
    }

    public void CloseWindow(WindowViewModel window)
    {
        if (!_windows.Remove(window, out FolioWindow? view)) return;
        view.Release();
        // The app ends with its last window: closing that scene first would only race the end.
        if (_windows.Count > 0) application.CloseWindow(view);
    }

    public void ActivateWindow(WindowViewModel window)
    {
        if (!_windows.TryGetValue(window, out FolioWindow? view)) return;
        DocumentUsed?.Invoke(this, EventArgs.Empty);
        application.ActivateWindow(view);
    }

    public void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to) => _ = Editors.ReleaseAsync(tab, drain: true);

    private FolioWindow Create()
    {
        var window = new FolioWindow(log);
        window.Activated += (_, _) =>
        {
            if (!window.TellsKeyboard) NoteActivated(window);
        };
        window.BecameKey += (_, _) => NoteActivated(window);
        window.CloseAsked += (_, _) => AskToClose(window);
        window.Destroying += (_, _) => OnDestroyed(window);
        return window;
    }

    /// <summary>The menu bar and files from outside go to the window the user is in.</summary>
    private void NoteActivated(FolioWindow view)
    {
        DocumentUsed?.Invoke(this, EventArgs.Empty);
        if (!_ending && view.ViewModel is { IsClosed: false } window) _app?.NotifyWindowActivated(window);
    }

    /// <summary>The red button works on a window behind the others too; the question about its unsaved text belongs in that window.</summary>
    private void AskToClose(FolioWindow view)
    {
        if (view.ViewModel is not { } window) return;
        if (window.HasDirtyTabs)
        {
            NoteActivated(view);
            application.ActivateWindow(view);
        }

        _ = window.CloseAsync();
    }

    private void Bind(FolioWindow view, WindowViewModel window)
    {
        _windows[window] = view;
        view.Bind(window, Editors);
    }

    /// <summary>The Mac closed a window without asking Folio. Unsaved text gets its window back; Folio then asks as usual.</summary>
    private void OnDestroyed(FolioWindow view)
    {
        _empty.Remove(view);
        if (_ending || view.ViewModel is not { IsClosed: false } window || !_windows.Remove(window)) return;
        view.Release();
        log.LogInformation("A window was closed by the Mac (unsaved text {Dirty})", window.HasDirtyTabs);
        dispatcher.Post(() =>
        {
            if (_ending) return;
            if (window.HasDirtyTabs) ShowWindow(window);
            _ = window.CloseAsync();
        });
    }
}

using AppKit;
using Folio.App.Maui.Services;
using Folio.App.Maui.WebHost;
using Folio.ViewModels;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>One Mac window. It is empty until Folio has a window to show in it.</summary>
internal sealed class FolioWindow : Window
{
    private readonly ILogger _log;
    private readonly FolioWindowPage _page = new();
    private CloseButtonTarget? _closeTarget;
    private nint _native;
    private NSObject? _keyObserver;
    private bool _looking;

    public FolioWindow(ILogger log)
    {
        _log = log;
        Title = "Folio";
        Width = 1100;
        Height = 760;
        MinimumWidth = 520;
        MinimumHeight = 360;
        Page = _page;
        _page.Used += (_, _) => BecameKey?.Invoke(this, EventArgs.Empty);
        Activated += (_, _) => _ = TakeNativeWindowAsync();
        Destroying += (_, _) => StopObserving();
    }

    /// <summary>
    /// The window has the keyboard now. <see cref="Window.Activated"/> is about the scene, and on the Mac the scenes of all visible
    /// windows stay active, so it does not say when the user goes from one window to another.
    /// </summary>
    public event EventHandler? BecameKey;

    /// <summary><see cref="BecameKey"/> is raised from now on (the native window is known).</summary>
    public bool TellsKeyboard => _keyObserver is not null;

    public WindowViewModel? ViewModel { get; private set; }

    public void Bind(WindowViewModel window, EditorPages editors)
    {
        ViewModel = window;
        window.PropertyChanged += OnWindowChanged;
        window.StateChanged += OnStateChanged;
        Title = window.Title;
        _page.Bind(window, editors);
    }

    /// <summary>A panel over the window gets the keyboard.</summary>
    public void LeaveKeyboard() => _page.ActiveEditor?.LeaveKeyboard();

    /// <summary>The text gets the keyboard back.</summary>
    public void TakeKeyboard() => _page.TakeKeyboard();

    /// <inheritdoc cref="FolioWindowPage.OpenKeepingKeysAsync"/>
    public Task OpenKeepingKeysAsync(Func<Task> open, string path) => _page.OpenKeepingKeysAsync(open, path);

    public void Release()
    {
        if (ViewModel is not { } window) return;
        window.PropertyChanged -= OnWindowChanged;
        window.StateChanged -= OnStateChanged;
        _page.Release();
        ViewModel = null;
    }

    private void OnWindowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(WindowViewModel.Title)) Title = ViewModel?.Title ?? "Folio";
    }

    private void OnStateChanged(object? sender, EventArgs e) => MacAppKit.SetEdited(_native, ViewModel?.HasDirtyTabs == true);

    /// <summary>
    /// The red button asks Folio, which asks about unsaved text. The native window is found by a toolbar that is on it only until then;
    /// it appears some moments after its scene.
    /// </summary>
    private async Task TakeNativeWindowAsync()
    {
        if (_native != 0 || _looking || (Handler?.PlatformView as UIWindow)?.WindowScene?.Titlebar is not { } titlebar) return;
        _looking = true;
        using var mark = new NSToolbar("folio-window") { Visible = false };
        titlebar.Toolbar = mark;
        for (int i = 0; i < 50 && _native == 0; i++)
        {
            _native = MacAppKit.WindowWith(mark);
            if (_native == 0) await Task.Delay(100).ConfigureAwait(true);
        }

        titlebar.Toolbar = null;
        _looking = false;
        _closeTarget ??= new CloseButtonTarget(() => ViewModel?.CloseAsync());
        if (!MacAppKit.RedirectCloseButton(_native, _closeTarget, new Selector(CloseButtonTarget.ActionName)))
        {
            _native = 0;
            _log.LogWarning("The close button of a window could not be taken over; a window with unsaved text comes back when it is closed");
            return;
        }

        MacAppKit.SetEdited(_native, ViewModel?.HasDirtyTabs == true);
        _keyObserver = MacAppKit.ObserveKey(_native, () => BecameKey?.Invoke(this, EventArgs.Empty));
        if (MacAppKit.IsKey(_native)) BecameKey?.Invoke(this, EventArgs.Empty);
    }

    private void StopObserving()
    {
        if (_keyObserver is not { } observer) return;
        NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        observer.Dispose();
        _keyObserver = null;
    }

    private sealed class CloseButtonTarget(Action close) : NSObject
    {
        public const string ActionName = "folioCloseWindow:";

        [Export(ActionName)]
        public void Close(NSObject? sender) => close();
    }
}

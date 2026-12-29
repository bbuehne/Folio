using Folio.App.Maui.Services;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Settings;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The Settings window (ADR 0891). It sees every key press for it before the menu bar does: while a shortcut is being recorded, Command+S
/// is the new key and must not save anything, and Command+Q must not quit.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private readonly ILogger _log;
    private readonly SettingsPage _page;
    private NSObject? _keys;
    private NSObject? _keyGain;
    private NSObject? _keyLoss;
    private nint _native;
    private bool _looking;
    private bool _ended;

    public SettingsWindow(SettingsViewModel model, MacNotifications notifications, ILogger log)
    {
        _log = log;
        Model = model;
        _page = new SettingsPage(model, notifications);
        Title = "Settings";
        MinimumWidth = 720;
        MinimumHeight = 420;
        Page = _page;
        Activated += (_, _) => _ = TakeNativeWindowAsync();
        BecameKey += (_, _) => notifications.Refresh(); // back from the settings of macOS, perhaps
        notifications.Refresh();
    }

    public SettingsViewModel Model { get; }

    /// <summary>The window has the keyboard now.</summary>
    public event EventHandler? BecameKey;

    public void Search() => _page.Search();

    /// <summary>The window is going, or the app is. Numbers still being typed are written; the model ends.</summary>
    public void End()
    {
        if (_ended) return;
        _ended = true;
        if (_keys is { } keys) MacAppKit.StopWatchingKeys(keys);
        foreach (NSObject observer in new[] { _keyGain, _keyLoss }.OfType<NSObject>())
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            observer.Dispose();
        }

        _page.End();
        Model.Dispose();
    }

    private async Task TakeNativeWindowAsync()
    {
        if (_native != 0 || _looking || _ended || (Handler?.PlatformView as UIWindow)?.WindowScene?.Titlebar is not { } titlebar) return;
        _looking = true;
        nint native = await MacAppKit.FindWindowAsync(titlebar).ConfigureAwait(true);
        _looking = false;
        if (_ended) return;
        if (native == 0)
        {
            _log.LogWarning("The native Settings window was not found; shortcuts cannot be recorded in it");
            return;
        }

        _native = native;
        _keys = MacAppKit.WatchKeys(OnKey, ex => _log.LogError(ex, "A key press in the Settings window could not be handled"));
        _keyGain = MacAppKit.ObserveKey(native, () => BecameKey?.Invoke(this, EventArgs.Empty));
        _keyLoss = MacAppKit.ObserveKeyLoss(native, () => Model.Shortcuts?.StopRecording());
    }

    /// <summary>True when the press is dealt with here.</summary>
    private bool OnKey(MacKeyEvent press)
    {
        if (press.Window != _native || _ended) return false;
        string? gesture = MacKeyPress.ToGesture(press.KeyCode, press.Typed, press.Command, press.Option, press.Shift, press.Control);
        if (Model.Shortcuts is { IsRecording: true } shortcuts)
        {
            shortcuts.Record(gesture);
            return true;
        }

        if (gesture != "Escape" || _page.IsAsked) return false;
        if (Model.Shortcuts is { IsBusy: true } asking)
        {
            asking.CancelCommand.Execute(null);
            return true;
        }

        return Model.ClearFilter();
    }
}

using System.Runtime.InteropServices;
using Folio.ViewModels.Notifications;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Notifications;

/// <summary>
/// The Windows side of <see cref="IInboxToastPresenter"/> (folio-ltg.10, ADR 0844): a silent toast per high-priority item, taken
/// back when the item stops waiting, all of Folio's toasts taken back when Folio closes. Nothing here activates, restores or
/// focuses a window, and nothing plays a sound; a click is handed on as <see cref="Activated"/>, which the shell routes like a
/// launch of Folio (<see cref="InboxToastActivation"/>). A toast call that fails is logged and dropped (the badge, the taskbar
/// overlay and the status bar still show the item); nothing is thrown at the Inbox. UI thread, except <see cref="Activated"/>.
/// </summary>
internal sealed class WindowsToastPresenter : IInboxToastPresenter, IDisposable
{
    private readonly IToastPlatform _platform;
    private readonly ILogger _log;
    private bool _disposed;

    public WindowsToastPresenter(IToastPlatform platform, ILogger log)
    {
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public event EventHandler<InboxToastActivatedEventArgs>? Activated;

    public void Show(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        if (_disposed)
        {
            return;
        }

        try
        {
            // Read every time: the person may turn Folio's notifications off or on in Windows Settings while Folio runs.
            ToastSetting setting = _platform.ReadSetting();
            if (setting != ToastSetting.Enabled)
            {
                _log.LogInformation("Inbox toast not shown: Windows notifications for Folio are {Setting}", ToastXml.Describe(setting));
                return;
            }

            _platform.Show(ToastXml.Build(toast), ToastXml.Tag(toast.SessionId, toast.ItemId), ToastXml.Group, OnActivated);
            _log.LogInformation("Inbox toast shown for item {Item} of session {Session}", toast.ItemId, toast.SessionId);
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            _log.LogWarning(ex, "Inbox toast for item {Item} could not be shown", toast.ItemId);
        }
    }

    public void Withdraw(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        if (_disposed)
        {
            return;
        }

        try
        {
            _platform.Remove(ToastXml.Tag(toast.SessionId, toast.ItemId), ToastXml.Group);
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            _log.LogDebug(ex, "Inbox toast for item {Item} could not be taken back", toast.ItemId);
        }
    }

    /// <summary>Takes back every Folio toast (a click on one could no longer reach Folio) and releases the platform.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _platform.RemoveAll();
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            _log.LogDebug(ex, "Folio's toasts could not be taken back at exit");
        }
        finally
        {
            _platform.Dispose();
        }
    }

    /// <summary>A click (any thread): a launch argument Folio made becomes <see cref="Activated"/>; anything else is ignored.</summary>
    internal void OnActivated(string launch)
    {
        if (!ToastXml.TryParseLaunch(launch, out string sessionId, out string itemId))
        {
            _log.LogWarning("A toast click with an unknown argument was ignored");
            return;
        }

        _log.LogInformation("Inbox toast clicked for item {Item} of session {Session}", itemId, sessionId);
        Activated?.Invoke(this, new InboxToastActivatedEventArgs(sessionId, itemId));
    }

    private static bool IsPlatformFailure(Exception ex) =>
        ex is ToastPlatformException or COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException;
}

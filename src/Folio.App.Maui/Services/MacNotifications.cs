using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UserNotifications;

namespace Folio.App.Maui.Services;

/// <summary>
/// Notifications of macOS for urgent Inbox items (ADR 0903). <see cref="InboxNotifications"/> decides which items get one; this shows and
/// takes back. macOS asks the user for permission when the first one is to be shown, not before. Without permission nothing is shown
/// and Settings says so. Main thread, except where macOS calls.
/// </summary>
internal sealed class MacNotifications(IUiDispatcher dispatcher, ILogger log) : UNUserNotificationCenterDelegate, IInboxToastPresenter
{
    private const string SessionKey = "session";
    private const string ItemKey = "item";

    private readonly HashSet<string> _waiting = [];

    public event EventHandler<InboxToastActivatedEventArgs>? Activated;

    /// <summary><see cref="IsRefused"/> changed.</summary>
    public event EventHandler? RefusalChanged;

    /// <summary>The user, or macOS for this copy of Folio, does not allow notifications.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Clicks come here from now on.</summary>
    public void Start() => UNUserNotificationCenter.Current.Delegate = this;

    /// <summary>Folio ends, or the last one died: nobody waits for an answer to these any more.</summary>
    public void WithdrawAll()
    {
        _waiting.Clear();
        UNUserNotificationCenter.Current.RemoveAllDeliveredNotifications();
    }

    /// <summary>The user may have changed it in the settings of macOS. This asks nothing.</summary>
    public async void Refresh()
    {
        try
        {
            UNNotificationSettings settings = await UNUserNotificationCenter.Current.GetNotificationSettingsAsync().ConfigureAwait(true);
            if (settings.AuthorizationStatus != UNAuthorizationStatus.NotDetermined) SetRefused(settings.AuthorizationStatus == UNAuthorizationStatus.Denied);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "macOS did not say whether Folio may show notifications");
        }
    }

    public async void Show(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        string id = IdOf(toast);
        _waiting.Add(id);
        try
        {
            UNUserNotificationCenter center = UNUserNotificationCenter.Current;
            // Asks the user the first time only; later it is the answer they gave. The number on the Dock icon needs no permission until an
            // app asks for one: from then on macOS shows it only when that was asked for too.
            (bool allowed, NSError? error) = await center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Badge).ConfigureAwait(true);
            if (error is not null) log.LogWarning("macOS refused notifications: {Domain} {Code}", error.Domain, error.Code);
            SetRefused(!allowed);
            // While macOS asked, the item may have been answered or the user may have come to Folio.
            if (!allowed || !_waiting.Contains(id) || MacAppKit.IsActive) return;
            using var content = new UNMutableNotificationContent
            {
                Title = Plain(toast.SessionName),
                Body = Plain(toast.Title),
                UserInfo = NSDictionary.FromObjectsAndKeys([new NSString(toast.SessionId), new NSString(toast.ItemId)], [new NSString(SessionKey), new NSString(ItemKey)]),
            };
            await center.AddNotificationRequestAsync(UNNotificationRequest.FromIdentifier(id, content, null)).ConfigureAwait(true);
            if (!_waiting.Contains(id)) center.RemoveDeliveredNotifications([id]);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "A notification could not be shown");
        }
    }

    public void Withdraw(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        string id = IdOf(toast);
        if (_waiting.Remove(id)) UNUserNotificationCenter.Current.RemoveDeliveredNotifications([id]);
    }

    /// <summary>For macOS an app is in the foreground while its windows are visible. It counts only when the user is in it.</summary>
    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler)
    {
        ArgumentNullException.ThrowIfNull(completionHandler);
        completionHandler(MacAppKit.IsActive ? UNNotificationPresentationOptions.None : UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List);
    }

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(completionHandler);
        NSDictionary about = response.Notification.Request.Content.UserInfo;
        if (response.IsDefaultAction && about[SessionKey]?.ToString() is { } session && about[ItemKey]?.ToString() is { } item)
        {
            dispatcher.Post(() => Activated?.Invoke(this, new InboxToastActivatedEventArgs(session, item)));
        }

        completionHandler();
    }

    private static string IdOf(InboxToast toast) => toast.SessionId + "\n" + toast.ItemId;

    /// <summary>macOS takes a percent sign in these texts for the start of a format.</summary>
    private static string Plain(string text) => text.Replace("%", "%%", StringComparison.Ordinal);

    private void SetRefused(bool refused)
    {
        if (IsRefused == refused) return;
        IsRefused = refused;
        RefusalChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>The Dock icon bounces once when a session asks to connect while the user is in another app. Folio stays where it is.</summary>
internal sealed class MacDockAttention : ITaskbarAttention
{
    private nint? _request;

    public void Flash()
    {
        Stop();
        _request = MacAppKit.BounceDockIcon();
    }

    public void Stop()
    {
        if (_request is { } request) MacAppKit.StopBounce(request);
        _request = null;
    }
}

using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Inbox;

namespace Folio.ViewModels.Notifications;

/// <summary>A Windows notification for one high-priority Inbox item (ADR 0844). The text is the session's, shown as given.</summary>
/// <param name="SessionId">The session's id (protocol text), so a click can find the item again.</param>
/// <param name="ItemId">The item's id within its session.</param>
/// <param name="SessionName">The session that asked.</param>
/// <param name="Title">The item's title.</param>
public sealed record InboxToast(string SessionId, string ItemId, string SessionName, string Title);

/// <summary>The person clicked the toast of an Inbox item (ADR 0844, folio-ltg.10).</summary>
public sealed class InboxToastActivatedEventArgs(string sessionId, string itemId) : EventArgs
{
    /// <summary>The item's session id, as it was in the <see cref="InboxToast"/>.</summary>
    public string SessionId { get; } = sessionId ?? throw new ArgumentNullException(nameof(sessionId));

    /// <summary>The item's id.</summary>
    public string ItemId { get; } = itemId ?? throw new ArgumentNullException(nameof(itemId));
}

/// <summary>
/// Shows <see cref="InboxToast"/>s (the shell's seam, ADR 0844). Contract (owner answer q4, the no-activate rules): <b>no sound,
/// never activates, restores or focuses a Folio window by itself</b>, and does nothing when notifications cannot be shown (a
/// portable or development copy, notifications turned off). Only the person's click on a toast may bring Folio forward: that
/// arrives as <see cref="Activated"/>, which the shell routes like a launch of Folio.
/// </summary>
public interface IInboxToastPresenter
{
    /// <summary>Shows <paramref name="toast"/> without sound and without taking focus.</summary>
    void Show(InboxToast toast);

    /// <summary>Takes back the toast shown for the same item (answered, or its session ended), if it is still there.</summary>
    void Withdraw(InboxToast toast);

    /// <summary>The person clicked a toast. Raised on any thread; the receiver marshals to the UI thread.</summary>
    event EventHandler<InboxToastActivatedEventArgs>? Activated;
}

/// <summary>
/// How Folio tells the person that sessions wait for them (ADR 0844, owner answer q4): a quiet count (the badge on the View menu's
/// Inbox entry, the status bar and the taskbar button) of the items that wait, and a toast only for a <b>high-priority</b> item,
/// once per item, while its session is connected, and not while a Folio window is the foreground window (folio-ltg.10: the person
/// is looking at Folio, where the badge and the status bar already show it). A toast is taken back when its item stops waiting.
/// Nothing here plays a sound, activates a window or moves focus. UI thread only.
/// </summary>
public sealed class InboxNotifications : ObservableObject, IDisposable
{
    /// <summary>The largest count the badge spells out; above it shows "99+".</summary>
    public const int MaxBadgeCount = 99;

    private readonly InboxViewModel _inbox;
    private readonly IInboxToastPresenter? _toasts;
    private readonly SessionPermissionPromptViewModel? _prompt;
    private readonly ScreenshotPermissionPromptViewModel? _screenshotPrompt;
    private readonly Func<bool> _isFolioForeground;
    private readonly HashSet<InboxSessionViewModel> _sessions = [];
    private readonly HashSet<InboxItemViewModel> _items = [];
    private readonly HashSet<InboxItemViewModel> _toasted = [];
    private readonly Dictionary<InboxItemViewModel, InboxToast> _shown = [];
    private bool _toastsEnabled = true;
    private bool _disposed;

    /// <param name="inbox">The app's Inbox.</param>
    /// <param name="toasts">Shows toasts; null shows none (the badge still counts).</param>
    /// <param name="prompt">Sessions that ask to connect while the connector is off (ADR 0844 amendment); the badge counts them too.</param>
    /// <param name="isFolioForeground">True while a Folio window is the foreground window: a high-priority item that arrives then is
    /// counted as notified without a toast (the badge shows it). Null means never.</param>
    /// <param name="screenshotPrompt">MCP sessions that ask to see screenshots (ADR 0715 amendment); the badge counts them too.</param>
    public InboxNotifications(
        InboxViewModel inbox,
        IInboxToastPresenter? toasts = null,
        SessionPermissionPromptViewModel? prompt = null,
        Func<bool>? isFolioForeground = null,
        ScreenshotPermissionPromptViewModel? screenshotPrompt = null)
    {
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _toasts = toasts;
        _prompt = prompt;
        _isFolioForeground = isFolioForeground ?? (static () => false);
        if (_prompt is not null)
        {
            _prompt.PropertyChanged += OnPromptPropertyChanged;
        }

        _screenshotPrompt = screenshotPrompt;
        if (_screenshotPrompt is not null)
        {
            _screenshotPrompt.PropertyChanged += OnScreenshotPromptPropertyChanged;
        }

        _inbox.PropertyChanged += OnInboxPropertyChanged;
        ((INotifyCollectionChanged)_inbox.Sessions).CollectionChanged += OnSessionsChanged;
        foreach (InboxSessionViewModel session in _inbox.Sessions)
        {
            Watch(session);
        }
    }

    /// <summary>What waits for the person: Inbox items (<see cref="InboxViewModel.OpenItemCount"/>) and sessions that ask to
    /// connect (<see cref="SessionPermissionPromptViewModel.PendingCount"/>) or to see screenshots
    /// (<see cref="ScreenshotPermissionPromptViewModel.PendingCount"/>).</summary>
    public int Count => _inbox.OpenItemCount + ConnectRequestCount + ScreenshotRequestCount;

    /// <summary>
    /// Whether toasts may be shown (owner answer q54: the <c>connections.inboxToasts</c> setting, off by default; the app keeps this in
    /// step with it). While false the presenter is never called for a new item; turning it off takes back the toasts shown while it
    /// was on (and calls nothing when none were). Items that arrived while it was off get no toast when it is turned on. True when
    /// constructed. UI thread.
    /// </summary>
    public bool ToastsEnabled
    {
        get => _toastsEnabled;
        set
        {
            if (_toastsEnabled == value)
            {
                return;
            }

            _toastsEnabled = value;
            if (!value)
            {
                foreach (InboxItemViewModel item in _shown.Keys.ToList())
                {
                    Withdraw(item);
                }
            }

            OnPropertyChanged();
        }
    }

    /// <summary>Sessions that ask to connect (ADR 0844 amendment).</summary>
    public int ConnectRequestCount => _prompt?.PendingCount ?? 0;

    /// <summary>MCP sessions that ask to see screenshots (ADR 0715 amendment).</summary>
    public int ScreenshotRequestCount => _screenshotPrompt?.PendingCount ?? 0;

    /// <summary>True when the badge is shown (something waits).</summary>
    public bool HasBadge => Count > 0;

    /// <summary>"3", "99+", or empty when nothing waits.</summary>
    public string BadgeText => FormatBadge(Count);

    /// <summary>"Inbox (3)" for the View menu and the command palette; "Inbox" when nothing waits.</summary>
    public string MenuText => HasBadge ? $"Inbo_x ({BadgeText})" : "Inbo_x";

    /// <summary>"3 items wait for you in the Inbox", "Nothing waits in the Inbox": for screen readers and the taskbar tooltip.</summary>
    public string AccessibleText => ScreenshotRequestCount switch
    {
        0 => ItemsAndAsksText,
        var shots when _inbox.OpenItemCount == 0 && ConnectRequestCount == 0 => ShotsText(shots),
        var shots => ItemsAndAsksText + ", and " + char.ToLowerInvariant(ShotsText(shots)[0]) + ShotsText(shots)[1..],
    };

    private string ItemsAndAsksText => (_inbox.OpenItemCount, ConnectRequestCount) switch
    {
        (0, 0) => "Nothing waits for you in the Inbox",
        (1, 0) => "1 item waits for you in the Inbox",
        (var items, 0) => items.ToString(CultureInfo.CurrentCulture) + " items wait for you in the Inbox",
        (0, var asks) => AsksText(asks),
        (var items, var asks) => (items == 1 ? "1 item waits" : items.ToString(CultureInfo.CurrentCulture) + " items wait")
            + " for you in the Inbox, and " + char.ToLowerInvariant(AsksText(asks)[0]) + AsksText(asks)[1..],
    };

    private static string ShotsText(int shots) => shots == 1
        ? "1 Claude session asks to see screenshots"
        : shots.ToString(CultureInfo.CurrentCulture) + " Claude sessions ask to see screenshots";

    private static string AsksText(int asks) => asks == 1
        ? "1 Claude session asks to connect"
        : asks.ToString(CultureInfo.CurrentCulture) + " Claude sessions ask to connect";

    /// <summary>"3", "99+", or empty for <paramref name="count"/> of 0 or less.</summary>
    public static string FormatBadge(int count) =>
        count <= 0 ? string.Empty : count > MaxBadgeCount ? MaxBadgeCount.ToString(CultureInfo.CurrentCulture) + "+" : count.ToString(CultureInfo.CurrentCulture);

    /// <summary>The toast rule (owner answer q4): only a high-priority item that still waits for the person, from a connected
    /// session, and only once per item.</summary>
    public static bool ShouldToast(InboxItemViewModel item, bool alreadyToasted)
    {
        ArgumentNullException.ThrowIfNull(item);
        return !alreadyToasted && item.Priority == InboxPriority.High && item.IsWaitingForPerson;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inbox.PropertyChanged -= OnInboxPropertyChanged;
        if (_prompt is not null)
        {
            _prompt.PropertyChanged -= OnPromptPropertyChanged;
        }

        if (_screenshotPrompt is not null)
        {
            _screenshotPrompt.PropertyChanged -= OnScreenshotPromptPropertyChanged;
        }

        ((INotifyCollectionChanged)_inbox.Sessions).CollectionChanged -= OnSessionsChanged;
        foreach (InboxSessionViewModel session in _sessions)
        {
            ((INotifyCollectionChanged)session.Items).CollectionChanged -= OnItemsChanged;
        }

        foreach (InboxItemViewModel item in _items)
        {
            item.PropertyChanged -= OnItemPropertyChanged;
        }

        _sessions.Clear();
        _items.Clear();
    }

    private void OnInboxPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InboxViewModel.OpenItemCount))
        {
            RaiseCountChanged();
        }
    }

    private void OnPromptPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionPermissionPromptViewModel.PendingCount))
        {
            OnPropertyChanged(nameof(ConnectRequestCount));
            RaiseCountChanged();
        }
    }

    private void OnScreenshotPromptPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScreenshotPermissionPromptViewModel.PendingCount))
        {
            OnPropertyChanged(nameof(ScreenshotRequestCount));
            RaiseCountChanged();
        }
    }

    private void RaiseCountChanged()
    {
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(HasBadge));
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(MenuText));
        OnPropertyChanged(nameof(AccessibleText));
    }

    private void OnSessionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            Resync();
            return;
        }

        foreach (InboxSessionViewModel session in e.OldItems?.OfType<InboxSessionViewModel>() ?? [])
        {
            Unwatch(session);
        }

        foreach (InboxSessionViewModel session in e.NewItems?.OfType<InboxSessionViewModel>() ?? [])
        {
            Watch(session);
        }
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            Resync();
            return;
        }

        // A moved item (its priority changed) is removed and inserted again: it keeps its "already toasted" mark.
        foreach (InboxItemViewModel item in e.OldItems?.OfType<InboxItemViewModel>() ?? [])
        {
            item.PropertyChanged -= OnItemPropertyChanged;
            _items.Remove(item);
        }

        foreach (InboxItemViewModel item in e.NewItems?.OfType<InboxItemViewModel>() ?? [])
        {
            WatchItem(item);
        }

        // The "already toasted" marks are kept until the session leaves the Inbox: a priority change moves an item with a
        // remove and an insert (two events), and must not toast it again. The marks are bounded by the Inbox's own limits.
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not InboxItemViewModel item)
        {
            return;
        }

        if (e.PropertyName == nameof(InboxItemViewModel.Priority))
        {
            Consider(item);
        }
        else if (e.PropertyName == nameof(InboxItemViewModel.IsWaitingForPerson) && !item.IsWaitingForPerson)
        {
            Withdraw(item); // answered (or being answered), or its session ended: the toast has nothing left to ask
        }
    }

    private void Watch(InboxSessionViewModel session)
    {
        if (_sessions.Add(session))
        {
            ((INotifyCollectionChanged)session.Items).CollectionChanged += OnItemsChanged;
            foreach (InboxItemViewModel item in session.Items)
            {
                WatchItem(item);
            }
        }
    }

    private void Unwatch(InboxSessionViewModel session)
    {
        if (_sessions.Remove(session))
        {
            ((INotifyCollectionChanged)session.Items).CollectionChanged -= OnItemsChanged;
            foreach (InboxItemViewModel item in session.Items)
            {
                item.PropertyChanged -= OnItemPropertyChanged;
                _items.Remove(item);
                Withdraw(item);
            }

            _toasted.RemoveWhere(i => !_items.Contains(i));
        }
    }

    private void WatchItem(InboxItemViewModel item)
    {
        if (_items.Add(item))
        {
            item.PropertyChanged += OnItemPropertyChanged;
            Consider(item);
        }
    }

    private void Consider(InboxItemViewModel item)
    {
        if (_toasts is null || !_toastsEnabled || !ShouldToast(item, _toasted.Contains(item)))
        {
            return;
        }

        _toasted.Add(item);
        if (_isFolioForeground())
        {
            return; // the person is in Folio: the badge and the status bar show it; no toast later either (once per item)
        }

        InboxSessionViewModel? session = _inbox.Sessions.FirstOrDefault(s => s.Items.Contains(item));
        var toast = new InboxToast(session?.SessionId ?? string.Empty, item.Id, session?.Name ?? string.Empty, item.Title);
        _shown[item] = toast;
        _toasts.Show(toast);
    }

    private void Withdraw(InboxItemViewModel item)
    {
        if (_toasts is not null && _shown.Remove(item, out InboxToast? toast))
        {
            _toasts.Withdraw(toast);
        }
    }

    private void Resync()
    {
        foreach (InboxSessionViewModel session in _sessions.ToList())
        {
            Unwatch(session);
        }

        foreach (InboxSessionViewModel session in _inbox.Sessions)
        {
            Watch(session);
        }
    }
}

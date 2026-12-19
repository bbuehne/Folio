using Folio.ViewModels.Notifications;

namespace Folio.App.Wpf.Notifications;

/// <summary>
/// Makes the real presenter (and with it the WinRT toast platform) only when the first toast is shown (owner answer q54): while the
/// <c>connections.inboxToasts</c> switch is off, <see cref="InboxNotifications"/> never calls <see cref="Show"/>, so no toast object,
/// notifier, setting read or history call exists at all. <see cref="Withdraw"/> and <see cref="Dispose"/> do nothing until a toast
/// was shown. UI thread, except <see cref="Activated"/>.
/// </summary>
internal sealed class LazyToastPresenter : IInboxToastPresenter, IDisposable
{
    private readonly Func<WindowsToastPresenter> _create;
    private WindowsToastPresenter? _inner;
    private bool _disposed;

    public LazyToastPresenter(Func<WindowsToastPresenter> create)
    {
        _create = create ?? throw new ArgumentNullException(nameof(create));
    }

    public event EventHandler<InboxToastActivatedEventArgs>? Activated;

    /// <summary>True once the real presenter was made (a toast was shown).</summary>
    public bool IsCreated => _inner is not null;

    public void Show(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        if (_disposed)
        {
            return;
        }

        if (_inner is null)
        {
            _inner = _create();
            _inner.Activated += OnInnerActivated;
        }

        _inner.Show(toast);
    }

    public void Withdraw(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        if (!_disposed)
        {
            _inner?.Withdraw(toast);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_inner is { } inner)
        {
            inner.Activated -= OnInnerActivated;
            inner.Dispose();
        }
    }

    private void OnInnerActivated(object? sender, InboxToastActivatedEventArgs e) => Activated?.Invoke(this, e);
}

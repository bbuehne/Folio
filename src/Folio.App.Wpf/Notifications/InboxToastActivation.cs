using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Notifications;

/// <summary>
/// Routes a toast click (folio-ltg.10, ADR 0844) onto the UI thread and into the shell's launch path: <paramref name="open"/> is
/// the primary's handling of a bare launch of Folio (the quiet start ends, the most recently active window comes forward, or a new
/// one opens), followed by the Inbox panel at the clicked item. The click is the person's own action, the only thing that may
/// bring Folio forward; nothing else here does.
/// </summary>
internal sealed class InboxToastActivation : IDisposable
{
    private readonly IInboxToastPresenter _presenter;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<InboxToastActivatedEventArgs, Task> _open;
    private readonly ILogger _log;
    private bool _disposed;

    public InboxToastActivation(IInboxToastPresenter presenter, IUiDispatcher dispatcher, Func<InboxToastActivatedEventArgs, Task> open, ILogger log)
    {
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _presenter.Activated += OnActivated;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _presenter.Activated -= OnActivated;
    }

    private void OnActivated(object? sender, InboxToastActivatedEventArgs e) => _dispatcher.Post(() => _ = OpenAsync(e));

    private async Task OpenAsync(InboxToastActivatedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await _open(e).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogError(ex, "Opening the Inbox for a toast click failed");
        }
    }
}

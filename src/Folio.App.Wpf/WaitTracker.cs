using System.Collections.Specialized;
using Folio.Core.Ipc;
using Folio.ViewModels;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// Completes <c>--wait</c> requests (SPEC 5.9, ADR 0041, ADR 0070): a request is done when none of the tabs opened
/// (or activated) for it is open in any window any more. Moving a tab between windows is not closing it: the check
/// runs after the move has finished (posted to the dispatcher), when the tab is in its new window.
/// </summary>
/// <remarks>UI-thread only. A waiting client that goes away is dropped (<see cref="OpenRequest.ClientDisconnected"/>).</remarks>
internal sealed class WaitTracker
{
    private readonly AppViewModel _app;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly List<Pending> _pending = [];
    private readonly HashSet<WindowViewModel> _watched = [];
    private bool _checkQueued;

    public WaitTracker(AppViewModel app, IUiDispatcher dispatcher, ILogger log)
    {
        _app = app;
        _dispatcher = dispatcher;
        _log = log;
        ((INotifyCollectionChanged)app.Windows).CollectionChanged += (_, _) => OnWindowsChanged();
        OnWindowsChanged();
    }

    /// <summary>Number of requests still waiting (diagnostics and logging).</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Tracks <paramref name="request"/> until every tab in <paramref name="tabs"/> is closed. With no tabs (every
    /// target failed to open, or only folders were given) there is nothing to wait for and it completes now.
    /// </summary>
    public void Track(OpenRequest request, IReadOnlyCollection<DocumentTabViewModel> tabs)
    {
        if (request.Completion is null)
        {
            return;
        }

        var pending = new Pending(request, [.. tabs]);
        _pending.Add(pending);
        request.ClientDisconnected.Register(() => _dispatcher.Post(() =>
        {
            if (_pending.Remove(pending))
            {
                _log.LogInformation("--wait client for request {RequestId} went away; no longer tracking it", request.RequestId);
            }
        }));
        CheckNow();
    }

    /// <summary>Runs the check synchronously. The shell calls it before shutting down so closed documents are reported.</summary>
    public void CheckNow()
    {
        _checkQueued = false;
        HashSet<DocumentTabViewModel> open = [.. _app.Windows.SelectMany(w => w.Tabs)];
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            Pending pending = _pending[i];
            if (!pending.Tabs.Any(open.Contains))
            {
                _pending.RemoveAt(i);
                _log.LogInformation("--wait request {RequestId} completed: its documents were closed", pending.Request.RequestId);
                pending.Request.Completion!.Complete();
            }
        }
    }

    private void OnWindowsChanged()
    {
        foreach (WindowViewModel window in _app.Windows.Where(_watched.Add))
        {
            ((INotifyCollectionChanged)window.Tabs).CollectionChanged += OnTabsChanged;
        }

        foreach (WindowViewModel gone in _watched.Where(w => !_app.Windows.Contains(w)).ToArray())
        {
            ((INotifyCollectionChanged)gone.Tabs).CollectionChanged -= OnTabsChanged;
            _watched.Remove(gone);
        }

        QueueCheck();
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueCheck();

    private void QueueCheck()
    {
        if (_pending.Count == 0 || _checkQueued)
        {
            return;
        }

        _checkQueued = true;
        _dispatcher.Post(CheckNow);
    }

    private sealed record Pending(OpenRequest Request, HashSet<DocumentTabViewModel> Tabs);
}

using Folio.Core.Recent;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>Where jump list entries go: the Windows shell in the app, a recording fake in tests (ADR 0184).</summary>
internal interface IJumpListSink
{
    /// <summary>Raised (on the UI thread) with the entries the user removed from the list through the shell's "Remove from this list".</summary>
    event EventHandler<IReadOnlyList<JumpListEntry>>? EntriesRemovedByUser;

    /// <summary>Replaces the whole list with <paramref name="entries"/> (an empty list clears it). UI thread only.</summary>
    void Apply(IReadOnlyList<JumpListEntry> entries);
}

/// <summary>
/// Keeps the taskbar jump list equal to the recent files and folders (SPEC 5.8): applies it once at start and again
/// whenever the Core store changes (an open, a pin, a prune, "Clear recent"). Changes come from any thread, so they are
/// coalesced into one apply on the UI thread; the apply reads the store at that time, so the newest state always wins.
/// An item the user removes from the jump list is removed from the recent list too, so the two stay one list.
/// </summary>
internal sealed class JumpListService : IDisposable
{
    private readonly RecentStore _store;
    private readonly IJumpListSink _sink;
    private readonly Action<Action> _postToUi;
    private readonly ILogger _log;
    private int _applyQueued;
    private volatile bool _disposed;

    /// <param name="postToUi">Runs an action on the UI thread, later (never inline from a store thread).</param>
    public JumpListService(RecentStore store, IJumpListSink sink, Action<Action> postToUi, ILogger log)
    {
        _store = store;
        _sink = sink;
        _postToUi = postToUi;
        _log = log;
    }

    /// <summary>Subscribes to the store and queues the first apply. Call once.</summary>
    public void Start()
    {
        _store.Changed += OnStoreChanged;
        _sink.EntriesRemovedByUser += OnRemovedByUser;
        QueueApply();
    }

    public void Dispose()
    {
        _disposed = true;
        _store.Changed -= OnStoreChanged;
        _sink.EntriesRemovedByUser -= OnRemovedByUser;
    }

    private void OnStoreChanged(object? sender, RecentChangedEventArgs e) => QueueApply();

    private void QueueApply()
    {
        if (Interlocked.Exchange(ref _applyQueued, 1) == 0)
        {
            _postToUi(Apply);
        }
    }

    private void Apply()
    {
        Interlocked.Exchange(ref _applyQueued, 0);
        if (_disposed)
        {
            return;
        }

        try
        {
            IReadOnlyList<JumpListEntry> entries = JumpListMapper.Map(_store.Files, _store.Folders);
            _sink.Apply(entries);
            _log.LogDebug("Jump list applied with {Count} entries", entries.Count);
        }
        catch (ObjectDisposedException)
        {
            // The store was disposed at shutdown while an apply was queued.
        }
        catch (Exception ex)
        {
            // The jump list is a convenience: a shell error must never reach the user or stop the app.
            _log.LogWarning(ex, "Applying the jump list failed; it keeps its previous content");
        }
    }

    private void OnRemovedByUser(object? sender, IReadOnlyList<JumpListEntry> removed)
    {
        foreach (JumpListEntry entry in removed)
        {
            _store.Remove(entry.Kind, entry.Path);
        }
    }
}

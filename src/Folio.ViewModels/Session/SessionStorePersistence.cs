using System.Diagnostics;
using Folio.Core.Session;

namespace Folio.ViewModels.Session;

/// <summary>
/// <see cref="ISessionPersistence"/> over Core's <see cref="SessionStore"/>. A store stops accepting updates after
/// <see cref="SessionStore.ExitAsync"/>; <see cref="Resume"/> therefore replaces it with a fresh store on the same
/// folders (ADR 0101), which is safe because writes are serialized here and the old store has finished its exit write.
/// </summary>
/// <remarks>Thread safe: <see cref="HotExitEnabled"/> may be set from the settings thread.</remarks>
public sealed class SessionStorePersistence : ISessionPersistence, IDisposable
{
    private readonly Func<bool, SessionStore> _createStore;
    private readonly object _gate = new();
    private SessionStore _store;
    private bool _hotExitEnabled;
    private bool _exited;
    private bool _disposed;

    /// <summary>Creates the first store with <paramref name="createStore"/>(<paramref name="hotExitEnabled"/>).</summary>
    /// <param name="createStore">Builds a store; the argument is the <c>hotExit</c> setting to start with.</param>
    /// <param name="hotExitEnabled">The <c>hotExit</c> setting at startup.</param>
    public SessionStorePersistence(Func<bool, SessionStore> createStore, bool hotExitEnabled)
    {
        _createStore = createStore ?? throw new ArgumentNullException(nameof(createStore));
        _hotExitEnabled = hotExitEnabled;
        _store = createStore(hotExitEnabled);
        _store.WriteCompleted += OnWriteCompleted;
    }

    /// <summary>Raised after every write attempt of the current store (thread pool).</summary>
    public event EventHandler<SessionFlushResult>? WriteCompleted;

    /// <summary>The current store (diagnostics and tests).</summary>
    public SessionStore Store
    {
        get
        {
            lock (_gate)
            {
                return _store;
            }
        }
    }

    /// <summary>The <c>hotExit</c> setting. Setting it applies to the current store and any store made by <see cref="Resume"/>.</summary>
    public bool HotExitEnabled
    {
        get
        {
            lock (_gate)
            {
                return _hotExitEnabled;
            }
        }

        set
        {
            lock (_gate)
            {
                _hotExitEnabled = value;
                _store.HotExitEnabled = value;
            }
        }
    }

    /// <summary>Reads the previous session (see <see cref="SessionStore.RestoreAsync"/>).</summary>
    public Task<SessionRestoreResult> RestoreAsync(CancellationToken cancellationToken = default) => Store.RestoreAsync(cancellationToken);

    /// <inheritdoc />
    public void Update(SessionSnapshot snapshot) => Store.Update(snapshot);

    /// <summary>Writes the latest snapshot now (see <see cref="SessionStore.FlushAsync"/>).</summary>
    public Task<SessionFlushResult> FlushAsync(CancellationToken cancellationToken = default) => Store.FlushAsync(cancellationToken);

    /// <inheritdoc />
    public Task<SessionFlushResult> ExitAsync(SessionSnapshot finalSnapshot, CancellationToken cancellationToken)
    {
        SessionStore store;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _exited = true;
            store = _store;
        }

        return store.ExitAsync(finalSnapshot, cancellationToken);
    }

    /// <inheritdoc />
    public SessionFlushResult? WriteNow(SessionSnapshot snapshot, TimeSpan timeout)
    {
        Resume(); // a prompt of the exit flow may be open: its exit write stopped the store
        SessionStore store = Store;
        long started = Stopwatch.GetTimestamp();
        store.Update(snapshot);
        CrashFlushResult result = store.FlushForCrash(timeout); // the same time-boxed write; it deletes nothing
        if (result.Outcome == CrashFlushOutcome.NothingToWrite)
        {
            // A background write took this snapshot first. Its result, with the tabs it could not protect, went elsewhere: write once more.
            TimeSpan left = timeout - Stopwatch.GetElapsedTime(started);
            store.Update(snapshot);
            result = store.FlushForCrash(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }

        return result.Outcome switch
        {
            CrashFlushOutcome.Written => result.Write,
            CrashFlushOutcome.NothingToWrite or CrashFlushOutcome.SkippedEmpty => SessionFlushResult.NothingToWrite,
            _ => null,
        };
    }

    /// <inheritdoc />
    public void CompleteRestore() => Store.CompleteRestore();

    /// <inheritdoc />
    public void Resume()
    {
        SessionStore old;
        lock (_gate)
        {
            if (!_exited || _disposed)
            {
                return;
            }

            old = _store;
            _store = _createStore(_hotExitEnabled);
            _store.WriteCompleted += OnWriteCompleted;
            _exited = false;
        }

        old.WriteCompleted -= OnWriteCompleted;
        old.Dispose(); // Already exited: disposing does not write.
    }

    /// <summary>Disposes the store; unless it exited, that flushes the latest snapshot (blocking).</summary>
    public void Dispose()
    {
        SessionStore store;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            store = _store;
        }

        store.Dispose();
        store.WriteCompleted -= OnWriteCompleted;
    }

    private void OnWriteCompleted(object? sender, SessionFlushResult e) => WriteCompleted?.Invoke(this, e);
}

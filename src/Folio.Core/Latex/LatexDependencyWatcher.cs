using Folio.Core.Logging;
using Folio.Core.Watching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Latex;

/// <summary>Tells the LaTeX build service when a file a document reads has changed (a seam: tests use a fake).</summary>
public interface ILatexDependencyWatcher : IAsyncDisposable
{
    /// <summary>
    /// Calls <paramref name="onChanged"/> (on any thread) whenever the content of <paramref name="path"/> changes, until the handle is
    /// disposed. The file, and its folder, need not exist: its creation is a change.
    /// </summary>
    IDisposable Watch(string path, Action onChanged);
}

/// <summary>
/// The real watcher: its own <see cref="FileChangeMonitor"/> (SPEC 5.4, ADR 0340), so a dependency change is a confirmed
/// content change (hashed), atomic saves arrive as one change, and Folio's document monitor is not shared.
/// </summary>
public sealed class FileChangeMonitorDependencyWatcher : ILatexDependencyWatcher
{
    /// <summary>
    /// Given to the monitor as the known hash of a file that does not exist. No content has it, so a file created before the monitor's
    /// first look is a change too; without it that content would silently become the baseline.
    /// </summary>
    private const string MissingHash = "missing";

    private readonly FileChangeMonitor _monitor;
    private readonly Dictionary<string, List<Action>> _callbacks = new(PathPolicy.Comparer);
    private readonly object _gate = new();
    private readonly ILogger _log;
    private readonly Task _loop;

    public FileChangeMonitorDependencyWatcher(FileChangeMonitorOptions? options = null, TimeProvider? timeProvider = null, ILogger? log = null)
    {
        _log = log ?? NullLogger.Instance;
        _monitor = new FileChangeMonitor(options, timeProvider, log);
        _loop = Task.Run(ReadEventsAsync);
    }

    /// <inheritdoc/>
    public IDisposable Watch(string path, Action onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        string key = PathPolicy.Normalize(path);
        bool first;
        lock (_gate)
        {
            if (!_callbacks.TryGetValue(key, out List<Action>? list))
            {
                _callbacks[key] = list = [];
            }

            first = list.Count == 0;
            list.Add(onChanged);
        }

        // Hash the file now, so a change between this call and the monitor's first look is reported, not taken as the baseline.
        // When it is watched already, the monitor knows better than "missing" what was there.
        string? known = File.Exists(key) ? TryHash(key) : first ? MissingHash : null;
        IDisposable monitorHandle = _monitor.WatchFile(key, known);
        return new Subscription(() =>
        {
            monitorHandle.Dispose();
            lock (_gate)
            {
                if (_callbacks.TryGetValue(key, out List<Action>? list) && list.Remove(onChanged) && list.Count == 0)
                {
                    _callbacks.Remove(key);
                }
            }
        });
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _monitor.DisposeAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The monitor failed; nothing to report on dispose.
        }
    }

    private static string? TryHash(string path)
    {
        try
        {
            const long Limit = 64L * 1024 * 1024;
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] bytes = IO.SharedFile.ReadUpTo(path, Limit + 1);
            return bytes.Length > Limit ? null : Text.ContentHash.Compute(bytes); // too large: let the monitor take its own baseline
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task ReadEventsAsync()
    {
        await foreach (ChangeEvent e in _monitor.Events.ReadAllAsync().ConfigureAwait(false))
        {
            if (e is not FileChange change)
            {
                continue;
            }

            bool relevant = change.Kind switch
            {
                FileChangeKind.Changed => true,
                FileChangeKind.Reappeared => change.ContentDiffers,
                FileChangeKind.Deleted => change.PreviousSha256 != MissingHash, // else it was never there
                _ => false,
            };
            if (!relevant)
            {
                continue;
            }

            Action[] targets;
            lock (_gate)
            {
                targets = _callbacks.TryGetValue(PathPolicy.Normalize(change.Path), out List<Action>? list) ? [.. list] : [];
            }

            foreach (Action target in targets)
            {
                try
                {
                    target();
                }
                catch (Exception ex)
                {
                    // A subscriber's failure must not stop change delivery to the others.
                    _log.LogError(ex, "Handling a change of the dependency {Path} failed", LogPrivacy.HashPath(change.Path));
                }
            }
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}

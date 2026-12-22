using System.Threading.Channels;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Watching;

/// <summary>What the lanes of a monitor share.</summary>
internal interface IWatchLaneOwner
{
    FileChangeMonitorOptions Options { get; }

    TimeProvider Time { get; }

    IFileSystemAccess FileSystem { get; }

    IDirectoryWatcherFactory Watchers { get; }

    SelfSaveSuppressor SelfSaves { get; }

    ILogger Log { get; }

    /// <summary>Cancelled when the monitor is disposed; stays usable after that.</summary>
    CancellationToken Stopped { get; }

    Action? PassStarting { get; }

    void Emit(ChangeEvent change);

    void OnFolderBaselined(string key, bool recursive);

    void OnFolderReleased(string key, bool recursive);

    /// <summary>The lane of the place, created when needed; null once the monitor is disposed.</summary>
    WatchLane? LaneFor(string place);

    /// <summary>Hands the end of a self-save to the lane that watches the file.</summary>
    void Complete(SelfSaveCompletion completion);

    /// <summary>A lane keeps failing (true), or works again (false).</summary>
    void OnLaneFailing(bool failing, string? error);

    /// <summary>A lane cannot go on at all.</summary>
    void OnLaneEnded(Exception failure);
}

/// <summary>
/// Watches everything on one place (a drive or share, <see cref="PathPolicy.PlaceOf"/>; ADR 0858): one queue, one
/// <see cref="ChangeMonitorEngine"/>, and one thread of its own that makes every file system call for the place. A call that does
/// not return therefore holds up this place only, and costs one thread however many files are watched there.
/// </summary>
/// <remarks>
/// A file goes to the lane its path names. That lane looks for a link on the way that leads to another place; when there is one it
/// passes the watch, and everything said about that path later, to the other place's lane (<see cref="_elsewhere"/>).
/// </remarks>
internal sealed class WatchLane : IDirectoryWatcherSink
{
    private readonly IWatchLaneOwner _owner;
    private readonly string _place;
    private readonly CancellationToken _stop;
    private readonly ILogger _log;
    private readonly Channel<Input> _inputs = Channel.CreateUnbounded<Input>(new UnboundedChannelOptions { SingleReader = true });
    private readonly PlaceCalls _calls;
    private readonly ITimer _timer;
    private readonly Dictionary<(WatchKind Kind, string Path), Elsewhere> _elsewhere; // lane thread only
    private ChangeMonitorEngine _engine; // replaced on the lane's thread after a failure
    private int _failures; // in a row; lane thread only
    private long _restartedAt; // lane thread only
    private bool _reportedFailing; // lane thread only

    public WatchLane(IWatchLaneOwner owner, string place)
    {
        _owner = owner;
        _place = place;
        _stop = owner.Stopped;
        _log = owner.Log;
        _elsewhere = new(new WatchKeyComparer(PathIdentity.ComparerFor(owner.Options.PathCase)));
        _calls = new PlaceCalls(place, owner.FileSystem, owner.Watchers, owner.Options, owner.Time, owner.Emit, _log);
        _engine = CreateEngine();
        _timer = owner.Time.CreateTimer(static state => ((WatchLane)state!).Post(TickInput.Instance), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        // A thread of its own, not a pool thread: a call on an unreachable share can keep it for a minute at a time.
        Completion = Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
    }

    /// <summary>Completes when the lane's thread ended. Never faults.</summary>
    public Task Completion { get; }

    /// <summary>Queues a command; any thread, never blocks. Ignored once the monitor is disposed.</summary>
    public void Post(Input input)
    {
        if (input is AddInput { Kind: WatchKind.File } add)
        {
            _calls.Watch(add.Path);
        }
        else if (input is RemoveInput { Kind: WatchKind.File } remove)
        {
            _calls.Unwatch(remove.Path);
        }

        _inputs.Writer.TryWrite(input);
    }

    /// <summary>No more commands. The thread ends when its call returns and it sees <see cref="IWatchLaneOwner.Stopped"/>.</summary>
    public void Close() => _inputs.Writer.TryComplete();

    /// <summary>Completes when every command posted before the call has been processed (tests).</summary>
    public Task FlushAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_inputs.Writer.TryWrite(new FlushInput(done)))
        {
            done.TrySetCanceled();
        }

        return done.Task;
    }

    /// <summary>Number of live directory watchers, read on the lane's thread (tests).</summary>
    public Task<int> CountWatchersAsync()
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        return _inputs.Writer.TryWrite(new QueryInput(() => done.TrySetResult(_engine.ActiveWatcherCount))) ? done.Task : Task.FromResult(0);
    }

    void IDirectoryWatcherSink.OnEvent(long watcherId, RawEvent rawEvent) => Post(new RawInput(watcherId, rawEvent));

    void IDirectoryWatcherSink.OnError(long watcherId, bool overflow, Exception error) => Post(new ErrorInput(watcherId, overflow));

    private ChangeMonitorEngine CreateEngine() =>
        new(_owner.Options, _owner.Time, _calls, _calls, this, _owner.SelfSaves, _owner.Emit, _stop, _log)
        {
            FolderBaselined = _owner.OnFolderBaselined,
            FolderReleased = _owner.OnFolderReleased,
            SaveExpired = _owner.Complete,
        };

    // Nothing may escape: the monitor may be gone when a call that was left behind returns, and nobody looks at this task then.
    private void Run()
    {
        try
        {
            RunUntilStopped();
        }
        catch (Exception ex)
        {
            if (!_stop.IsCancellationRequested)
            {
                _owner.OnLaneEnded(ex);
            }
        }
    }

    private void RunUntilStopped()
    {
        bool rebuild = false;
        try
        {
            while (true)
            {
                TimeSpan pause;
                try
                {
                    if (rebuild)
                    {
                        Rebuild();
                        rebuild = false;
                    }

                    Process();
                    return;
                }
                catch (Exception ex) when (!_stop.IsCancellationRequested)
                {
                    rebuild = true;
                    pause = OnFailed(ex);
                }

                Task.Delay(pause, _owner.Time, _stop).GetAwaiter().GetResult();
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _log.LogCritical(ex, "The change monitor stopped"); // Handling the failure failed: nothing left to try.
            _owner.OnLaneEnded(ex);
        }
        finally
        {
            Close();
            _timer.Dispose();
            _engine.Dispose();
            _calls.Dispose();
            while (_inputs.Reader.TryRead(out Input? left))
            {
                switch (left)
                {
                    case FlushInput flush:
                        flush.Done.TrySetCanceled();
                        break;
                    case QueryInput query:
                        query.Answer();
                        break;
                }
            }
        }
    }

    /// <summary>The lane failed: logs it, stops the watchers, says so when restarting does not help, and gives the pause before the next try.</summary>
    private TimeSpan OnFailed(Exception ex)
    {
        _failures++;
        FileChangeMonitorOptions options = _owner.Options;
        double factor = Math.Pow(2, Math.Min(_failures - 1, 30));
        var pause = TimeSpan.FromTicks((long)Math.Min(options.InitialRestartDelay.Ticks * factor, options.MaxRestartDelay.Ticks));
        _log.LogError(ex, "Watching files for changes failed ({Failures} in a row); restarting in {Pause}", _failures, pause);
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _engine.StopWatchers(); // their notifications would only pile up; the restart looks at everything again
        if (_failures >= options.RestartsBeforeReporting && !_reportedFailing)
        {
            _reportedFailing = true;
            _owner.OnLaneFailing(true, ex.Message);
        }

        return pause;
    }

    private void Rebuild()
    {
        ChangeMonitorEngine fresh = CreateEngine();
        try
        {
            fresh.TakeOver(_engine);
        }
        catch
        {
            fresh.Dispose();
            throw;
        }

        _engine.Dispose();
        _engine = fresh;
        _restartedAt = _owner.Time.GetTimestamp();
        Post(TickInput.Instance); // look at everything now
    }

    /// <summary>After a pass that worked: the failures are over once the lane has run long enough since the restart.</summary>
    private void NoteHealthy()
    {
        if (_failures == 0 || _owner.Time.GetElapsedTime(_restartedAt) < _owner.Options.RestartStableAfter)
        {
            return;
        }

        _failures = 0;
        _log.LogInformation("Watching files for changes works again");
        if (_reportedFailing)
        {
            _reportedFailing = false;
            _owner.OnLaneFailing(false, null);
        }
    }

    private void Process()
    {
        ChannelReader<Input> reader = _inputs.Reader;
        var flushes = new List<Action>();
        try
        {
            while (reader.WaitToReadAsync(_stop).AsTask().GetAwaiter().GetResult())
            {
                _owner.PassStarting?.Invoke();
                while (reader.TryRead(out Input? input))
                {
                    switch (input)
                    {
                        case FlushInput flush:
                            flushes.Add(() => flush.Done.TrySetResult());
                            break;
                        case QueryInput query:
                            flushes.Add(query.Answer);
                            break;
                        default:
                            Handle(input);
                            break;
                    }
                }

                _engine.ProcessDue();
                NoteHealthy();
                Reschedule();
                foreach (Action flush in flushes)
                {
                    flush();
                }

                flushes.Clear();
            }
        }
        finally
        {
            foreach (Action flush in flushes)
            {
                flush();
            }
        }
    }

    private void Handle(Input input)
    {
        switch (input)
        {
            case RawInput raw:
                _engine.OnRawEvent(raw.WatcherId, raw.Event);
                break;
            case ErrorInput error:
                _engine.OnWatcherError(error.WatcherId, error.Overflow);
                break;
            case CompletionInput completion when !PassOn(WatchKind.File, completion.Completion.Key, completion):
                _engine.OnSelfSaveCompleted(completion.Completion);
                break;
            case SetKnownInput known when !PassOn(WatchKind.File, known.Path, known):
                _engine.SetKnown(known.Path, known.Sha256);
                break;
            case AddInput add when !IsElsewhere(add):
                if (add.Kind == WatchKind.File)
                {
                    _engine.AddFile(add.Path, add.KnownSha256);
                }
                else
                {
                    _engine.AddFolder(add.Path, add.Exclude, recursive: add.Kind == WatchKind.Tree);
                }

                break;
            case RemoveInput remove when !PassOn(remove.Kind, remove.Path, remove):
                if (remove.Kind == WatchKind.File)
                {
                    _engine.RemoveFile(remove.Path);
                }
                else
                {
                    _engine.RemoveFolder(remove.Path, recursive: remove.Kind == WatchKind.Tree);
                }

                break;
            case RescanInput:
                _engine.RescanAll();
                break;
        }
    }

    /// <summary>True when links lead the path to another place: its lane then watches it.</summary>
    private bool IsElsewhere(AddInput add)
    {
        if (!_elsewhere.TryGetValue((add.Kind, add.Path), out Elsewhere? there))
        {
            if (_engine.IsWatched(add.Kind, add.Path) || LeavesPlace(add.Location) is not { } location)
            {
                return false;
            }

            // Links that come back to a place already passed end here, so commands never go round in a circle.
            string place = PathPolicy.PlaceOf(location);
            if (add.Passed.Contains(place, StringComparer.OrdinalIgnoreCase) || _owner.LaneFor(place) is not { } lane)
            {
                return false;
            }

            _elsewhere[(add.Kind, add.Path)] = there = new Elsewhere(lane, location);
        }

        there.Watches++;
        if (add.Kind == WatchKind.File)
        {
            _calls.Unwatch(add.Path, movedOn: true);
        }

        there.Lane.Post(add with { Location = there.Location, Passed = [.. add.Passed, _place] });
        return true;
    }

    /// <summary>Passes a command about a path on when another lane watches it.</summary>
    private bool PassOn(WatchKind kind, string path, Input input)
    {
        if (!_elsewhere.TryGetValue((kind, path), out Elsewhere? there))
        {
            return false;
        }

        there.Lane.Post(input);
        if (input is RemoveInput && --there.Watches == 0)
        {
            _elsewhere.Remove((kind, path));
        }

        return true;
    }

    private string? LeavesPlace(string path)
    {
        try
        {
            return _calls.LeavesPlace(path);
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            _log.LogWarning("Could not look for links on the way to {Path}: {Type}", LogPrivacy.HashPath(path), ex.GetType().Name);
            return null;
        }
    }

    private void Reschedule()
    {
        DateTimeOffset? next = _engine.NextDue;
        if (_failures > 0)
        {
            // Look in time to say that the failures are over, also when nothing else is due.
            DateTimeOffset stable = _owner.Time.GetUtcNow() + _owner.Options.RestartStableAfter - _owner.Time.GetElapsedTime(_restartedAt);
            next = next is null || stable < next ? stable : next;
        }

        if (next is null)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        TimeSpan delay = next.Value - _owner.Time.GetUtcNow();
        if (delay <= TimeSpan.Zero)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Post(TickInput.Instance);
            return;
        }

        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    internal abstract record Input;

    private sealed record RawInput(long WatcherId, RawEvent Event) : Input;

    private sealed record ErrorInput(long WatcherId, bool Overflow) : Input;

    internal sealed record CompletionInput(SelfSaveCompletion Completion) : Input;

    /// <summary>Starts a watch.</summary>
    /// <param name="Path">The path as the caller named it; events carry it.</param>
    /// <param name="Location">Where it leads as far as known: the path itself, or what the last link passed points to.</param>
    /// <param name="Passed">Places that passed the watch on.</param>
    internal sealed record AddInput(WatchKind Kind, string Path, string Location, IReadOnlyList<string> Passed, string? KnownSha256 = null, Func<string, bool>? Exclude = null) : Input;

    internal sealed record RemoveInput(WatchKind Kind, string Path) : Input;

    internal sealed record SetKnownInput(string Path, string Sha256) : Input;

    private sealed record FlushInput(TaskCompletionSource Done) : Input;

    private sealed record QueryInput(Action Answer) : Input;

    internal sealed record RescanInput : Input
    {
        public static RescanInput Instance { get; } = new();
    }

    private sealed record TickInput : Input
    {
        public static TickInput Instance { get; } = new();
    }

    private sealed class Elsewhere(WatchLane lane, string location)
    {
        public WatchLane Lane { get; } = lane;

        public string Location { get; } = location;

        public int Watches { get; set; }
    }

    private sealed class WatchKeyComparer(StringComparer paths) : IEqualityComparer<(WatchKind Kind, string Path)>
    {
        public bool Equals((WatchKind Kind, string Path) x, (WatchKind Kind, string Path) y) => x.Kind == y.Kind && paths.Equals(x.Path, y.Path);

        public int GetHashCode((WatchKind Kind, string Path) obj) => HashCode.Combine(obj.Kind, paths.GetHashCode(obj.Path));
    }
}

/// <summary>What a watch covers.</summary>
internal enum WatchKind
{
    File = 0,

    /// <summary>A folder and everything below it.</summary>
    Tree,

    /// <summary>A folder's direct children only.</summary>
    Children,
}

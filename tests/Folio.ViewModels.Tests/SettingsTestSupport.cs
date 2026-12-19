using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>A clock tests move by hand. Timers fire (inline, on the calling thread) when <see cref="Advance"/> passes their due time.</summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    // Timers are created and disposed from background continuations too (InboxGate disposes a request's timer after it is answered),
    // so the list is guarded; callbacks run outside the lock (CI run 50438026866: concurrent Dispose corrupted the list).
    private readonly List<FakeTimer> _timers = [];
    private readonly object _lock = new();
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Timers that are armed and have not fired.</summary>
    public int ActiveTimers
    {
        get
        {
            lock (_lock)
            {
                return _timers.Count(t => t.Armed);
            }
        }
    }

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>The fake clock's ticks, so elapsed-time checks (ExternalLinkGate) follow <see cref="Advance"/>.</summary>
    public override long GetTimestamp() => _now.UtcTicks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        lock (_lock)
        {
            _timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan by)
    {
        DateTimeOffset target = _now + by;
        while (true)
        {
            FakeTimer? next;
            lock (_lock)
            {
                next = _timers.Where(t => t.Armed && t.Due <= target).OrderBy(t => t.Due).FirstOrDefault();
            }

            if (next is null)
            {
                break;
            }

            _now = next.Due;
            next.Fire();
        }

        _now = target;
    }

    private sealed class FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public bool Armed { get; private set; }

        public DateTimeOffset Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Armed = dueTime != Timeout.InfiniteTimeSpan;
            Due = owner._now + (Armed ? dueTime : TimeSpan.Zero);
            return true;
        }

        public void Fire()
        {
            Armed = false;
            callback(state);
        }

        public void Dispose()
        {
            Armed = false;
            lock (owner._lock)
            {
                owner._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>A settings store over a throwaway data directory, optionally seeded with file content and watching.</summary>
internal sealed class SettingsHarness : IDisposable
{
    public SettingsHarness(string? initialJson = null, bool watch = false)
    {
        Temp = new TempDir();
        string dataDir = Temp.File("settings-data");
        Paths = AppPaths.Resolve(dataDir, _ => null, _ => dataDir);
        if (initialJson is not null)
        {
            WriteFile(initialJson);
        }

        Store = new SettingsStore(Paths, new SettingsStoreOptions { Debounce = TimeSpan.FromMilliseconds(20), ReadRetries = 3 });
        if (watch)
        {
            Store.StartWatching();
        }
    }

    public TempDir Temp { get; }

    public AppPaths Paths { get; }

    public SettingsStore Store { get; }

    public string FilePath => Paths.SettingsFile;

    public void WriteFile(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
    }

    public string? ReadFile() => File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;

    public void Dispose()
    {
        Store.Dispose();
        Temp.Dispose();
    }

    /// <summary>Polls (no fixed sleeps in the assertion path) until <paramref name="condition"/> holds or ten seconds pass.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Timed out waiting for " + what);
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}

internal sealed class FakeSettingsPresenter : ISettingsPresenter
{
    public List<SettingsViewModel> Shown { get; } = [];

    public void Show(SettingsViewModel viewModel) => Shown.Add(viewModel);
}

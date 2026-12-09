using Xunit;
using Folio.Core.Paths;
using Folio.Core.Settings;

namespace Folio.Core.Tests.Settings;

/// <summary>A throwaway data directory wired through <see cref="AppPaths.Resolve"/> so tests never touch real user data.</summary>
internal sealed class TempSettingsDir : IDisposable
{
    public TempSettingsDir()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-settings-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = AppPaths.Resolve(
            Root,
            _ => null,
            _ => throw new InvalidOperationException("Real known folders must not be used when an override is given."));
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public string SettingsFile => Paths.SettingsFile;

    public string SettingsDirectory => Path.GetDirectoryName(Paths.SettingsFile)!;

    public void WriteSettings(string content)
    {
        Directory.CreateDirectory(SettingsDirectory);
        File.WriteAllText(SettingsFile, content);
    }

    public string ReadSettings() => File.ReadAllText(SettingsFile);

    public string[] SettingsDirectoryFiles() =>
        Directory.Exists(SettingsDirectory)
            ? [.. Directory.GetFiles(SettingsDirectory).Select(Path.GetFileName).OfType<string>().Order()]
            : [];

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup of a temp folder.
        }
    }
}

/// <summary>Records store events and lets a test await one matching a predicate, with a timeout guard instead of sleeps.</summary>
internal sealed class StoreRecorder : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly SettingsStore _store;
    private readonly object _lock = new();
    private readonly List<SettingsChangedEventArgs> _changes = [];
    private readonly List<IReadOnlyList<SettingsDiagnostic>> _diagnostics = [];
    private readonly List<(Func<SettingsChangedEventArgs, bool> Predicate, TaskCompletionSource<SettingsChangedEventArgs> Source)> _changeWaiters = [];
    private readonly List<(Func<IReadOnlyList<SettingsDiagnostic>, bool> Predicate, TaskCompletionSource<IReadOnlyList<SettingsDiagnostic>> Source)> _diagnosticWaiters = [];

    public StoreRecorder(SettingsStore store)
    {
        _store = store;
        store.Changed += OnChanged;
        store.DiagnosticsChanged += OnDiagnosticsChanged;
    }

    public int ChangeCount
    {
        get
        {
            lock (_lock)
            {
                return _changes.Count;
            }
        }
    }

    public IReadOnlyList<SettingsChangedEventArgs> Changes
    {
        get
        {
            lock (_lock)
            {
                return [.. _changes];
            }
        }
    }

    public async Task<SettingsChangedEventArgs> WaitForChange(Func<SettingsChangedEventArgs, bool> predicate)
    {
        TaskCompletionSource<SettingsChangedEventArgs> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            SettingsChangedEventArgs? existing = _changes.FirstOrDefault(predicate);
            if (existing is not null)
            {
                return existing;
            }

            _changeWaiters.Add((predicate, source));
        }

        return await source.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    public async Task<IReadOnlyList<SettingsDiagnostic>> WaitForDiagnostics(Func<IReadOnlyList<SettingsDiagnostic>, bool> predicate)
    {
        TaskCompletionSource<IReadOnlyList<SettingsDiagnostic>> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            IReadOnlyList<SettingsDiagnostic>? existing = _diagnostics.FirstOrDefault(predicate);
            if (existing is not null)
            {
                return existing;
            }

            _diagnosticWaiters.Add((predicate, source));
        }

        return await source.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    /// <summary>Waits (condition poll with a timeout guard, not a fixed sleep) until <paramref name="condition"/> holds.</summary>
    public static async Task WaitUntil(Func<bool> condition)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    public void Dispose()
    {
        _store.Changed -= OnChanged;
        _store.DiagnosticsChanged -= OnDiagnosticsChanged;
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e)
    {
        lock (_lock)
        {
            _changes.Add(e);
            foreach (var waiter in _changeWaiters.Where(w => w.Predicate(e)).ToList())
            {
                waiter.Source.TrySetResult(e);
                _changeWaiters.Remove(waiter);
            }
        }
    }

    private void OnDiagnosticsChanged(object? sender, SettingsDiagnosticsChangedEventArgs e)
    {
        lock (_lock)
        {
            _diagnostics.Add(e.Diagnostics);
            foreach (var waiter in _diagnosticWaiters.Where(w => w.Predicate(e.Diagnostics)).ToList())
            {
                waiter.Source.TrySetResult(e.Diagnostics);
                _diagnosticWaiters.Remove(waiter);
            }
        }
    }
}

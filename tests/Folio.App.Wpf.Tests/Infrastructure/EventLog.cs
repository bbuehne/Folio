namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>Thread-safe record of events with condition waits (no fixed sleeps).</summary>
internal sealed class EventLog<T>
{
    private readonly object _gate = new();
    private readonly List<T> _items = [];
    private readonly List<(Func<T, bool> Match, TaskCompletionSource<T> Signal)> _waiters = [];

    public IReadOnlyList<T> Items
    {
        get
        {
            lock (_gate) return [.. _items];
        }
    }

    public void Add(T item)
    {
        List<TaskCompletionSource<T>> hit = [];
        lock (_gate)
        {
            _items.Add(item);
            foreach (var waiter in _waiters.ToList())
            {
                if (waiter.Match(item))
                {
                    _waiters.Remove(waiter);
                    hit.Add(waiter.Signal);
                }
            }
        }

        foreach (TaskCompletionSource<T> signal in hit) signal.TrySetResult(item);
    }

    /// <summary>Returns the first recorded or future item that matches, or throws <see cref="TimeoutException"/>.</summary>
    public Task<T> WaitForAsync(Func<T, bool> match, TimeSpan timeout, string what)
    {
        Task<T> wait;
        lock (_gate)
        {
            foreach (T item in _items)
            {
                if (match(item)) return Task.FromResult(item);
            }

            var signal = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((match, signal));
            wait = signal.Task;
        }

        return WithTimeoutAsync(wait, timeout, what);
    }

    private async Task<T> WithTimeoutAsync(Task<T> wait, TimeSpan timeout, string what)
    {
        try
        {
            return await wait.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"Timed out after {timeout.TotalSeconds:0.#} s waiting for {what}. Recorded: {string.Join(" | ", Items)}");
        }
    }
}

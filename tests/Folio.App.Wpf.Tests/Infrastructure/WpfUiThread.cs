using System.Windows.Threading;
using Folio.App.Wpf;

[assembly: AssemblyFixture(typeof(Folio.App.Wpf.Tests.Infrastructure.WpfUiThread))]

// One UI thread for every WebView2 test; timing measurements must not share it with other tests.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// A dedicated STA thread running a WPF dispatcher, like the app's UI thread. WebView2 objects
/// must be created and used on it; test bodies run there through <see cref="RunAsync"/>, and
/// their awaits continue on it (DispatcherSynchronizationContext).
/// </summary>
/// <remarks>
/// Every wait here is bounded (folio-04g, ADR 0843). A test body that has not finished after
/// <see cref="TestTimeouts.UiThreadTest"/> fails with a <see cref="TimeoutException"/> that says whether the UI thread
/// still answers (then the body waits for something that never completed, such as a WebView2 call) or is blocked (then
/// the message carries its native stack). A blocked UI thread cannot run another test, so every later
/// <see cref="RunAsync"/> fails at once, naming the test that blocked it, instead of each waiting out its own bound.
/// </remarks>
public sealed class WpfUiThread : IDisposable
{
    private readonly Thread _thread;
    private readonly uint _nativeThreadId;
    private volatile string? _blockedBy;

    public WpfUiThread()
    {
        // The shared fixture of every test that creates a real WebView2: a lapsed integrated-GPU pin fails the run here
        // with the guard's message (folio-wax, ADR 0852). Failing, not skipping.
        Folio.GpuPin.GpuPinGuard.ThrowIfRefused();
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        uint nativeThreadId = 0;
        _thread = new Thread(() =>
        {
            nativeThreadId = StuckThread.CurrentNativeId();
            dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Folio test UI thread",
            Priority = UiThreadPriority.Priority, // as the app's UI thread (ADR 0135)
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        if (!ready.Wait(TestTimeouts.ThreadStartStop))
        {
            throw new TimeoutException($"The test UI thread did not start its dispatcher within {TestTimeouts.ThreadStartStop.TotalSeconds:0} s.");
        }

        Dispatcher = dispatcher!;
        _nativeThreadId = nativeThreadId;
        // As the app does once its first window has painted (ADR 0816, folio-8gx.11): the framework images are paged in off
        // the UI thread, so a cold runner's first WPF layouts do not wait for disk reads of framework code. Run to the end
        // here because the tests' first window comes at once, where the app's user needs seconds to reach a panel.
        Warmup = Folio.App.Wpf.Services.FrameworkImageWarmup.Run();
    }

    public Dispatcher Dispatcher { get; }

    /// <summary>The startup warm-up of the framework images (for the logs of timing tests).</summary>
    internal Folio.App.Wpf.Services.FrameworkImageWarmup.Result Warmup { get; }

    /// <summary>Runs <paramref name="body"/> on the UI thread and waits for it at most <see cref="TestTimeouts.UiThreadTest"/>.</summary>
    public async Task RunAsync(Func<Task> body)
    {
        ThrowIfBlocked();
        Task test = Dispatcher.InvokeAsync(body).Task.Unwrap();
        await BoundAsync(test).ConfigureAwait(false);
        await test.ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="body"/> on the UI thread and waits for it at most <see cref="TestTimeouts.UiThreadTest"/>.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> body)
    {
        ThrowIfBlocked();
        Task<T> test = Dispatcher.InvokeAsync(body).Task.Unwrap();
        await BoundAsync(test).ConfigureAwait(false);
        return await test.ConfigureAwait(false);
    }

    public void Dispose()
    {
        // Not InvokeShutdown: from another thread it waits, without a bound, for the UI thread to run the shutdown.
        Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
        if (!_thread.Join(TestTimeouts.ThreadStartStop))
        {
            throw new TimeoutException(
                $"The test UI thread did not shut down within {TestTimeouts.ThreadStartStop.TotalSeconds:0} s after the last test" +
                (_blockedBy is null ? "" : $" (blocked since {_blockedBy})") +
                $". Its native stack: {StuckThread.NativeStackOf(_nativeThreadId)}");
        }
    }

    private void ThrowIfBlocked()
    {
        if (_blockedBy is { } blockedBy)
        {
            throw new InvalidOperationException($"The test UI thread is blocked since {blockedBy}; no later test can run on it.");
        }
    }

    /// <summary>
    /// Waits for <paramref name="test"/> at most <see cref="TestTimeouts.UiThreadTest"/>. The bound is a race with a
    /// delay rather than <c>WaitAsync</c>, so a <see cref="TimeoutException"/> thrown by the test itself stays its own.
    /// </summary>
    private async Task BoundAsync(Task test)
    {
        using var cancel = new CancellationTokenSource();
        Task bound = Task.Delay(TestTimeouts.UiThreadTest, cancel.Token);
        if (await Task.WhenAny(test, bound).ConfigureAwait(false) == test)
        {
            await cancel.CancelAsync().ConfigureAwait(false);
            return;
        }

        string name = TestContext.Current.Test?.TestDisplayName ?? "an unnamed test";
        Task answer = Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Send).Task;
        bool responsive = await Task.WhenAny(answer, Task.Delay(TestTimeouts.ResponsivenessProbe)).ConfigureAwait(false) == answer;
        string limit = $"{TestTimeouts.UiThreadTest.TotalMinutes:0} min";
        if (responsive)
        {
            throw new TimeoutException(
                $"The test did not finish within {limit} (folio-04g). The UI thread still answers, so the test body is waiting for " +
                "something that never completed (a WebView2 call, work posted to the WebView2 thread, a browser process, an event).");
        }

        _blockedBy = $"'{name}' timed out at {DateTime.Now:HH:mm:ss}";
        throw new TimeoutException(
            $"The test did not finish within {limit} (folio-04g) and the UI thread does not answer within " +
            $"{TestTimeouts.ResponsivenessProbe.TotalSeconds:0} s: it is blocked. Its native stack: {StuckThread.NativeStackOf(_nativeThreadId)}");
    }
}

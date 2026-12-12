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
public sealed class WpfUiThread : IDisposable
{
    private readonly Thread _thread;

    public WpfUiThread()
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        _thread = new Thread(() =>
        {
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
        ready.Wait();
        Dispatcher = dispatcher!;
        // As the app does once its first window has painted (ADR 0816, folio-8gx.11): the framework images are paged in off
        // the UI thread, so a cold runner's first WPF layouts do not wait for disk reads of framework code. Run to the end
        // here because the tests' first window comes at once, where the app's user needs seconds to reach a panel.
        Warmup = Folio.App.Wpf.Services.FrameworkImageWarmup.Run();
    }

    public Dispatcher Dispatcher { get; }

    /// <summary>The startup warm-up of the framework images (for the logs of timing tests).</summary>
    internal Folio.App.Wpf.Services.FrameworkImageWarmup.Result Warmup { get; }

    public Task RunAsync(Func<Task> body) => Dispatcher.InvokeAsync(body).Task.Unwrap();

    public Task<T> RunAsync<T>(Func<Task<T>> body) => Dispatcher.InvokeAsync(body).Task.Unwrap();

    public void Dispose()
    {
        Dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
    }
}

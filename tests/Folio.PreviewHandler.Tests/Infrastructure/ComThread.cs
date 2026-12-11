using System.Windows.Threading;

namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>An STA thread with a dispatcher: where a test makes its COM calls to the handler, as Explorer makes them from an STA.</summary>
internal sealed class ComThread : IDisposable
{
    private readonly Thread _thread;
    private readonly Dispatcher _dispatcher;

    public ComThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        _thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Test COM client (STA)",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    public T Invoke<T>(Func<T> call) => _dispatcher.Invoke(call, DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(30));

    public void Dispose()
    {
        // Every RCW made on this thread is released with its apartment.
        _dispatcher.Invoke(() =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            _dispatcher.InvokeShutdown();
        });
        _thread.Join(TimeSpan.FromSeconds(10));
    }
}

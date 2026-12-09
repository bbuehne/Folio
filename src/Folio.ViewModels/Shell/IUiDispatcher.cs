namespace Folio.ViewModels.Shell;

/// <summary>
/// Marshals work onto the UI thread. Core services raise events on thread-pool threads
/// (ARCHITECTURE 7); view models must touch their state only on the UI thread, so they post through
/// this seam. The WPF shell wraps <c>Dispatcher</c>; tests run work inline.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>True when the caller is already on the UI thread.</summary>
    bool CheckAccess();

    /// <summary>Queues <paramref name="action"/> for the UI thread and returns without waiting.</summary>
    void Post(Action action);

    /// <summary>Runs <paramref name="action"/> on the UI thread; the task completes when it has run (or faulted).</summary>
    Task InvokeAsync(Action action);
}

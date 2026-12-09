using System.Windows.Threading;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary><see cref="IUiDispatcher"/> over the WPF <see cref="Dispatcher"/> of the UI thread.</summary>
internal sealed class WpfUiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public bool CheckAccess() => dispatcher.CheckAccess();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        dispatcher.BeginInvoke(action);
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return dispatcher.InvokeAsync(action).Task;
    }
}

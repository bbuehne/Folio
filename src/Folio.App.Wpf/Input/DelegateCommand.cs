using System.Windows.Input;

namespace Folio.App.Wpf.Input;

/// <summary>
/// A view-local command whose parameter selects what to act on (the close button of a specific tab). Application
/// commands come from the registry (ADR 0064); this is only for parameterized chrome actions.
/// </summary>
internal sealed class DelegateCommand<T>(Func<T, Task> execute) : ICommand
    where T : class
{
    // Never raised: these commands are always enabled.
    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => parameter is T;

    // async void is the ICommand contract; failures reach the dispatcher's unhandled-exception handler (logged).
    public async void Execute(object? parameter)
    {
        if (parameter is T value)
        {
            await execute(value).ConfigureAwait(true);
        }
    }
}

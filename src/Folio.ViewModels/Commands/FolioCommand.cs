using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Folio.ViewModels.Commands;

/// <summary>
/// One named action of the application (ADR 0025). It serves three callers with one definition: menus and
/// buttons (it is an <see cref="ICommand"/>), the command palette (id, name, gesture, enabled state) and
/// the bridge's <c>command.invoke</c> (<see cref="ICommandRegistry.ExecuteAsync"/>).
/// </summary>
public sealed class FolioCommand : ObservableObject, ICommand
{
    private readonly Func<object?, CancellationToken, Task> _execute;
    private readonly Func<bool> _canExecute;
    private string? _shortcut;
    private string? _scopedGesture;

    /// <summary>Creates a command.</summary>
    /// <param name="id">Stable dotted id such as <c>file.save</c>; never shown, never localized.</param>
    /// <param name="displayName">Palette and menu text.</param>
    /// <param name="category">Palette group, for example "File".</param>
    /// <param name="defaultGesture">Default keyboard shortcut as a framework-neutral string (see <see cref="Gesture"/>), or null.</param>
    /// <param name="execute">The action; receives the optional argument and a cancellation token.</param>
    /// <param name="canExecute">Enabled state; evaluated on demand. Null means always enabled.</param>
    public FolioCommand(
        string id,
        string displayName,
        string category,
        string? defaultGesture,
        Func<object?, CancellationToken, Task> execute,
        Func<bool>? canExecute = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentNullException.ThrowIfNull(execute);
        if (defaultGesture is not null)
        {
            Gesture.Validate(defaultGesture);
        }

        Id = id;
        DisplayName = displayName;
        Category = category;
        DefaultGesture = defaultGesture;
        _shortcut = defaultGesture;
        _execute = execute;
        _canExecute = canExecute ?? (() => true);
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <summary>Stable id, for example <c>file.save</c>.</summary>
    public string Id { get; }

    /// <summary>Human-readable name for menus and the palette.</summary>
    public string DisplayName { get; }

    /// <summary>Group name for the palette.</summary>
    public string Category { get; }

    /// <summary>
    /// The shortcut this command ships with, such as <c>Ctrl+Shift+S</c>, or null. Only the resolver and the Keyboard settings page read
    /// it; everything that binds, forwards or shows a shortcut reads <see cref="Shortcut"/> (ADR 0866).
    /// </summary>
    public string? DefaultGesture { get; private set; }

    /// <summary>Whose keyboard this command's shortcuts are for. Set by <see cref="CommandRegistry.Register"/>.</summary>
    public ShortcutPlatform Platform { get; private set; }

    /// <summary>Gives the command the shortcut it ships with on <paramref name="platform"/>; before anybody reads it (ADR 0871).</summary>
    internal void UsePlatform(ShortcutPlatform platform)
    {
        Platform = platform;
        if (platform != ShortcutPlatform.Mac || MacShortcuts.Find(Id) is not { } gesture)
        {
            return;
        }

        Gesture.Validate(gesture);
        if (_scopedGesture is not null)
        {
            _scopedGesture = gesture;
        }
        else
        {
            DefaultGesture = _shortcut = gesture;
        }
    }

    /// <summary>
    /// The window-wide shortcut in effect now: the user's, else <see cref="DefaultGesture"/>, or null for none (ADR 0866). Set by the
    /// registry on the UI thread, which then raises <see cref="ICommandRegistry.ShortcutsChanged"/> once for all commands.
    /// </summary>
    public string? Shortcut
    {
        get => _shortcut;
        internal set => SetProperty(ref _shortcut, value);
    }

    /// <summary>The shortcut to show for this command: <see cref="Shortcut"/>, else the one that works in one part of the window.</summary>
    public string? ShownShortcut => _shortcut ?? ScopedGesture;

    /// <summary>
    /// A shortcut that works only while one part of the window has the keyboard (<c>F2</c> while the folder tree has
    /// it), or null. It is not a window key binding (F2 in the editor is the editor's); the shell binds it on that part
    /// only, and the palette shows it with <see cref="GestureScope"/> so every shortcut is listed (folio-8gx.2, ADR 0815).
    /// </summary>
    public string? ScopedGesture
    {
        get => _scopedGesture;
        init
        {
            if (value is not null)
            {
                Gesture.Validate(value);
            }

            _scopedGesture = value;
        }
    }

    /// <summary>The <see cref="GestureScope"/> of shortcuts that work only while the folder tree has the keyboard.</summary>
    public const string FolderTreeScope = "in the folder tree";

    /// <summary>The <see cref="GestureScope"/> of shortcuts the editor page takes itself while a document has the keyboard (F8, ADR 0834).</summary>
    public const string DocumentScope = "in the document";

    /// <summary>
    /// The <see cref="GestureScope"/> of the Edit menu's shortcuts (Ctrl+Z, Ctrl+C and the rest, folio-tdo, ADR 0851): the editor, the
    /// rendered views and every text box take those keys themselves. Shown in menus and the palette, never bound by the shell.
    /// </summary>
    public const string EditingScope = "in the document and text boxes";

    /// <summary>Where <see cref="ScopedGesture"/> works, as shown after it (<see cref="FolderTreeScope"/>).</summary>
    public string? GestureScope { get; init; }

    /// <summary>Whether the command can run right now. Raises <see cref="ObservableObject.PropertyChanged"/> through <see cref="NotifyEnabledChanged"/>.</summary>
    public bool IsEnabled => _canExecute();

    /// <summary>Tells listeners that <see cref="IsEnabled"/> may have changed (call after the state it depends on changes).</summary>
    public void NotifyEnabledChanged()
    {
        OnPropertyChanged(nameof(IsEnabled));
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Runs the command.</summary>
    /// <exception cref="InvalidOperationException">The command is disabled; check <see cref="IsEnabled"/> or use <see cref="ICommandRegistry.ExecuteAsync"/>.</exception>
    public Task ExecuteAsync(object? argument = null, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            throw new InvalidOperationException($"Command '{Id}' is disabled.");
        }

        return _execute(argument, cancellationToken);
    }

    bool ICommand.CanExecute(object? parameter) => IsEnabled;

    /// <summary>
    /// Raised when a command started through <see cref="ICommand.Execute"/> (menus, buttons, gestures) throws.
    /// The exception is not rethrown (an <c>async void</c> rethrow would take the process down); it goes to
    /// this event and to the registry's failure reporter, which shows it through <c>IDialogService.ShowErrorAsync</c>.
    /// </summary>
    public event EventHandler<CommandFailedEventArgs>? Failed;

    /// <summary>Set by <see cref="CommandRegistry.Register"/>: shows an unhandled command failure to the user.</summary>
    internal Func<FolioCommand, Exception, Task>? FailureReporter { get; set; }

    // async void is the ICommand contract (Execute returns nothing), so nothing can await it. An exception
    // would be rethrown on the synchronization context and crash the process, so it is caught here, raised
    // as Failed and shown to the user. Cancellation is a normal outcome and is not reported. Callers that
    // need the result or the exception use ExecuteAsync.
    async void ICommand.Execute(object? parameter)
    {
        if (!IsEnabled)
        {
            return;
        }

        try
        {
            await ExecuteAsync(parameter).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Cancelled: a normal outcome.
        }
        catch (Exception ex)
        {
            await ReportFailureAsync(ex).ConfigureAwait(true);
        }
    }

    private async Task ReportFailureAsync(Exception ex)
    {
        try
        {
            Failed?.Invoke(this, new CommandFailedEventArgs(this, ex));
            if (FailureReporter is { } reporter)
            {
                await reporter(this, ex).ConfigureAwait(true);
            }
        }
        catch (Exception reporting)
        {
            // A failing handler or error dialog must not become the crash it was meant to prevent.
            System.Diagnostics.Trace.TraceError($"Reporting the failure of command '{Id}' failed: {reporting}");
        }
    }
}

/// <summary>Describes a command that threw when started through <see cref="ICommand.Execute"/>.</summary>
public sealed class CommandFailedEventArgs(FolioCommand command, Exception exception) : EventArgs
{
    /// <summary>The command that failed.</summary>
    public FolioCommand Command { get; } = command;

    /// <summary>What it threw.</summary>
    public Exception Exception { get; } = exception;
}

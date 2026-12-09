namespace Folio.ViewModels.Commands;

/// <summary>What happened when a command was invoked by id.</summary>
public enum CommandExecutionResult
{
    /// <summary>The command ran to completion.</summary>
    Executed = 0,

    /// <summary>No command has that id.</summary>
    UnknownCommand,

    /// <summary>The command exists but is disabled right now; it did not run.</summary>
    Disabled,
}

/// <summary>
/// The table of all application commands (ADR 0025), keyed by id. The palette lists it, menus bind to its
/// entries, and <c>command.invoke</c> from a page runs through <see cref="ExecuteAsync"/>.
/// </summary>
public interface ICommandRegistry
{
    /// <summary>All commands, ordered by category then display name.</summary>
    IReadOnlyList<FolioCommand> Commands { get; }

    /// <summary>Looks a command up by id (ordinal, case-sensitive).</summary>
    bool TryGet(string id, out FolioCommand? command);

    /// <summary>Runs a command by id. Unknown or disabled commands are reported, not thrown.</summary>
    Task<CommandExecutionResult> ExecuteAsync(string id, object? argument = null, CancellationToken cancellationToken = default);

    /// <summary>Re-evaluates every command's enabled state and notifies listeners of each.</summary>
    void NotifyAllEnabledChanged();
}

/// <summary>The default <see cref="ICommandRegistry"/>.</summary>
public sealed class CommandRegistry : ICommandRegistry
{
    private readonly Dictionary<string, FolioCommand> _byId = new(StringComparer.Ordinal);
    private IReadOnlyList<FolioCommand>? _sorted;

    /// <summary>Shows a command failure (from <see cref="System.Windows.Input.ICommand.Execute"/>) to the user; assigned to every command registered afterwards.</summary>
    internal Func<FolioCommand, Exception, Task>? FailureReporter { get; set; }

    /// <inheritdoc />
    public IReadOnlyList<FolioCommand> Commands =>
        _sorted ??= [.. _byId.Values.OrderBy(c => c.Category, StringComparer.CurrentCulture).ThenBy(c => c.DisplayName, StringComparer.CurrentCulture)];

    /// <summary>Adds a command.</summary>
    /// <exception cref="ArgumentException">A command with the same id is already registered.</exception>
    public void Register(FolioCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!_byId.TryAdd(command.Id, command))
        {
            throw new ArgumentException($"A command with id '{command.Id}' is already registered.", nameof(command));
        }

        command.FailureReporter = FailureReporter;
        _sorted = null;
    }

    /// <inheritdoc />
    public bool TryGet(string id, out FolioCommand? command) => _byId.TryGetValue(id, out command);

    /// <inheritdoc />
    public async Task<CommandExecutionResult> ExecuteAsync(string id, object? argument = null, CancellationToken cancellationToken = default)
    {
        if (!_byId.TryGetValue(id, out FolioCommand? command))
        {
            return CommandExecutionResult.UnknownCommand;
        }

        if (!command.IsEnabled)
        {
            return CommandExecutionResult.Disabled;
        }

        await command.ExecuteAsync(argument, cancellationToken).ConfigureAwait(true);
        return CommandExecutionResult.Executed;
    }

    /// <inheritdoc />
    public void NotifyAllEnabledChanged()
    {
        foreach (FolioCommand command in _byId.Values)
        {
            command.NotifyEnabledChanged();
        }
    }
}

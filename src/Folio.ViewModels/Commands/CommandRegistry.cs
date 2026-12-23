using Folio.Core.Settings;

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

    /// <summary>Whose keyboard the shortcuts are for (ADR 0871).</summary>
    ShortcutPlatform Platform { get; }

    /// <summary>The user's shortcuts as last applied, and what of them could not be used (ADR 0866).</summary>
    ResolvedShortcuts Shortcuts { get; }

    /// <summary>
    /// Raised on the UI thread after the <see cref="FolioCommand.Shortcut"/> of one or more commands, or the problems, changed: once per
    /// change, when all commands already have their new value. Whoever binds, forwards or shows shortcuts listens to this and reads
    /// all of them again.
    /// </summary>
    event EventHandler? ShortcutsChanged;
}

/// <summary>The default <see cref="ICommandRegistry"/>.</summary>
/// <param name="platform">Whose keyboard the shortcuts are for.</param>
public sealed class CommandRegistry(ShortcutPlatform platform = ShortcutPlatform.Windows) : ICommandRegistry
{
    private readonly Dictionary<string, FolioCommand> _byId = new(StringComparer.Ordinal);
    private IReadOnlyList<FolioCommand>? _sorted;
    private ShortcutOverrides _overrides = ShortcutOverrides.Empty;

    /// <inheritdoc />
    public ShortcutPlatform Platform { get; } = platform;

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
        command.UsePlatform(Platform);
        _sorted = null;
        if (_overrides.Count > 0)
        {
            ApplyShortcuts(_overrides); // a command that comes later: its own override, or a default somebody else already has
        }
    }

    /// <inheritdoc />
    public ResolvedShortcuts Shortcuts { get; private set; } = ResolvedShortcuts.Empty;

    /// <inheritdoc />
    public event EventHandler? ShortcutsChanged;

    /// <summary>Gives every command the shortcut that follows from its default and <paramref name="overrides"/>. UI thread. False when nothing changed.</summary>
    public bool ApplyShortcuts(ShortcutOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        _overrides = overrides;
        ResolvedShortcuts resolved = ShortcutResolver.Resolve(_byId.Values, overrides, Platform);
        bool changed = !resolved.Problems.SequenceEqual(Shortcuts.Problems);
        Shortcuts = resolved;
        foreach (FolioCommand command in _byId.Values)
        {
            string? shortcut = resolved.Effective[command.Id];
            changed |= command.Shortcut != shortcut;
            command.Shortcut = shortcut;
        }

        if (changed)
        {
            ShortcutsChanged?.Invoke(this, EventArgs.Empty);
        }

        return changed;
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

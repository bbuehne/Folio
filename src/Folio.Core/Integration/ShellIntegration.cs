using Folio.Core.Settings;
using Folio.Core.Updates;

namespace Folio.Core.Integration;

/// <summary>What one integration step did (for the log).</summary>
public sealed record ShellIntegrationResult(bool AssociationsChanged, UserPathChange? Path);

/// <summary>
/// Folio's per-user Windows integration for one install root (ADR 0720 to 0724): file associations and "Open with Folio"
/// (<see cref="FileAssociations"/>, pointing at <c>&lt;root&gt;\current\Folio.exe</c>), and the <c>folio</c> command
/// (<c>&lt;root&gt;\current\bin</c> on the user's PATH, <see cref="UserPath"/>). Called by Velopack's install, after-update
/// and before-uninstall hooks and, for the association toggles, by <see cref="FileAssociationFollower"/>. Windows is told
/// about a change only when something was actually written.
/// </summary>
public sealed class ShellIntegration
{
    private readonly IRegistryAccess _registry;
    private readonly IShellChangeNotifier _notifier;

    public ShellIntegration(IRegistryAccess registry, IShellChangeNotifier notifier, string installRoot)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        ExePath = InstallLayout.CurrentExePath(installRoot);
        CommandFolder = InstallLayout.CommandFolderPath(installRoot);
    }

    /// <summary>What the associations start.</summary>
    public string ExePath { get; }

    /// <summary>The folder put on the user's PATH.</summary>
    public string CommandFolder { get; }

    /// <summary>The install hook: associations as the settings say (all off by default), and <c>folio</c> on PATH.</summary>
    public ShellIntegrationResult Install(FileAssociationSettings settings) => Ensure(settings);

    /// <summary>
    /// The after-update hook (runs in the new version): the same as <see cref="Install"/>, so an update repairs anything
    /// missing and brings values written by an older version up to date. Idempotent: nothing is written when all is in place.
    /// </summary>
    public ShellIntegrationResult Updated(FileAssociationSettings settings) => Ensure(settings);

    /// <summary>The before-uninstall hook: removes every association Folio can write and its PATH entry, whatever the settings say.</summary>
    public ShellIntegrationResult Uninstall()
    {
        bool associations = FileAssociations.UnregisterAll(_registry);
        UserPathChange path = UserPath.Remove(_registry, CommandFolder);
        Notify(associations, path == UserPathChange.Removed);
        return new ShellIntegrationResult(associations, path);
    }

    /// <summary>The settings toggles: registers the enabled types, unregisters the others. PATH is not touched.</summary>
    public ShellIntegrationResult ApplyAssociations(FileAssociationSettings settings)
    {
        bool associations = FileAssociations.Apply(_registry, settings, ExePath);
        Notify(associations, environment: false);
        return new ShellIntegrationResult(associations, null);
    }

    private ShellIntegrationResult Ensure(FileAssociationSettings settings)
    {
        bool associations = FileAssociations.Apply(_registry, settings, ExePath);
        UserPathChange path = UserPath.Add(_registry, CommandFolder);
        Notify(associations, path == UserPathChange.Added);
        return new ShellIntegrationResult(associations, path);
    }

    private void Notify(bool associations, bool environment)
    {
        if (associations)
        {
            _notifier.AssociationsChanged();
        }

        if (environment)
        {
            _notifier.EnvironmentChanged();
        }
    }
}

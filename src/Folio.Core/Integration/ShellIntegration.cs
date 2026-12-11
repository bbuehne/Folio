using Folio.Core.Settings;
using Folio.Core.Updates;

namespace Folio.Core.Integration;

/// <summary>
/// What one integration step did (for the log). <see cref="Path"/> is null when PATH was not looked at;
/// <see cref="ExplorerPreview"/> says what happened to the Explorer preview handler (ADR 0736).
/// </summary>
public sealed record ShellIntegrationResult(bool AssociationsChanged, UserPathChange? Path, ExplorerPreviewResult? ExplorerPreview = null);

/// <summary>What <see cref="ShellIntegration.MigratePathSetting"/> found and did (ADR 0731).</summary>
public enum PathSettingMigrationOutcome
{
    /// <summary><c>shell.folioOnPath</c> is in the settings file: the user's choice stands; nothing was written.</summary>
    KeySet,

    /// <summary>The key is not in the file and the PATH entry is not there: the default (off) applies; nothing was written.</summary>
    EntryAbsent,

    /// <summary>The key was not in the file but the PATH entry was (an install from before the setting): true was written.</summary>
    Migrated,

    /// <summary>
    /// As <see cref="Migrated"/>, but the settings file could not be written (unusable, locked). The entry is kept for this
    /// run (<see cref="PathSettingMigration.FolioOnPath"/> is true) and the migration is tried again next time.
    /// </summary>
    NotWritten,
}

/// <summary>The migration's outcome and the PATH choice to apply now.</summary>
public sealed record PathSettingMigration(PathSettingMigrationOutcome Outcome, bool FolioOnPath, string? Error = null);

/// <summary>One application of the settings to the registry: the migration, the settings applied, and what changed.</summary>
public sealed record ShellIntegrationRun(PathSettingMigration Migration, FileAssociationSettings Associations, bool FolioOnPath, ShellIntegrationResult Result)
{
    /// <summary>The <c>shell.explorerPreview</c> value that was applied (ADR 0736).</summary>
    public bool ExplorerPreview { get; init; }
}

/// <summary>
/// Folio's per-user Windows integration for one install root (ADR 0720 to 0724, 0731): file associations and "Open with
/// Folio" (<see cref="FileAssociations"/>, pointing at <c>&lt;root&gt;\current\Folio.exe</c>), and the <c>folio</c> command
/// (<c>&lt;root&gt;\current\bin</c> on the user's PATH, <see cref="UserPath"/>). Both follow the settings
/// (<c>fileAssociations.*</c>, <c>shell.folioOnPath</c>; all off by default): Velopack's install and after-update hooks and,
/// in a running installed Folio, <see cref="ShellIntegrationFollower"/> apply them; the before-uninstall hook removes
/// everything whatever they say. Windows is told about a change only when something was actually written.
/// </summary>
public sealed class ShellIntegration
{
    /// <summary>The settings key of the PATH choice.</summary>
    public const string FolioOnPathKey = "shell.folioOnPath";

    private readonly IRegistryAccess _registry;
    private readonly IShellChangeNotifier _notifier;

    public ShellIntegration(IRegistryAccess registry, IShellChangeNotifier notifier, string installRoot)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        ExePath = InstallLayout.CurrentExePath(installRoot);
        CommandFolder = InstallLayout.CommandFolderPath(installRoot);
        PreviewHandlerPath = InstallLayout.CurrentPreviewHandlerPath(installRoot);
    }

    /// <summary>What the associations start.</summary>
    public string ExePath { get; }

    /// <summary>The Explorer preview handler's COM server, registered when <c>shell.explorerPreview</c> is on (ADR 0736).</summary>
    public string PreviewHandlerPath { get; }

    /// <summary>The folder put on the user's PATH when <c>shell.folioOnPath</c> is on.</summary>
    public string CommandFolder { get; }

    /// <summary>True when <see cref="CommandFolder"/> is on the user's PATH now.</summary>
    public bool IsCommandFolderOnPath() => UserPath.Contains(_registry, CommandFolder);

    /// <summary>
    /// The install and after-update hooks, and every step of the follower: the PATH migration, then the settings applied
    /// (<see cref="Apply"/>). The settings file is written only by the migration, and only when it adds
    /// <c>"shell": { "folioOnPath": true }</c> for an install that had the PATH entry before the setting existed.
    /// </summary>
    public ShellIntegrationRun ApplySettings(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        PathSettingMigration migration = MigratePathSetting(store);
        FileAssociationSettings associations = store.Current.FileAssociations;
        bool explorerPreview = store.Current.Shell.ExplorerPreview;
        ShellIntegrationResult result = Apply(associations, migration.FolioOnPath, explorerPreview);
        return new ShellIntegrationRun(migration, associations, migration.FolioOnPath, result) { ExplorerPreview = explorerPreview };
    }

    /// <summary>
    /// Registers the enabled types and unregisters the others; adds <see cref="CommandFolder"/> to PATH when
    /// <paramref name="folioOnPath"/>, removes it otherwise; registers the Explorer preview handler when
    /// <paramref name="explorerPreview"/>, removes it otherwise (ADR 0736). Idempotent: nothing is written when all is in place.
    /// </summary>
    public ShellIntegrationResult Apply(FileAssociationSettings associations, bool folioOnPath, bool explorerPreview = false)
    {
        ArgumentNullException.ThrowIfNull(associations);
        bool changed = FileAssociations.Apply(_registry, associations, ExePath);
        ExplorerPreviewResult preview = ExplorerPreviewRegistration.Apply(_registry, explorerPreview, PreviewHandlerPath);
        UserPathChange path = folioOnPath ? UserPath.Add(_registry, CommandFolder) : UserPath.Remove(_registry, CommandFolder);
        Notify(changed || preview.Changed, path is UserPathChange.Added or UserPathChange.Removed);
        return new ShellIntegrationResult(changed, path, preview);
    }

    /// <summary>
    /// The before-uninstall hook: removes every association Folio can write, the Explorer preview handler and the PATH
    /// entry, whatever the settings say.
    /// </summary>
    public ShellIntegrationResult Uninstall()
    {
        bool associations = FileAssociations.UnregisterAll(_registry);
        bool preview = ExplorerPreviewRegistration.Unregister(_registry);
        UserPathChange path = UserPath.Remove(_registry, CommandFolder);
        Notify(associations || preview, path == UserPathChange.Removed);
        return new ShellIntegrationResult(associations, path, new ExplorerPreviewResult(preview, [], []));
    }

    /// <summary>
    /// Keeps the <c>folio</c> command of an install made before <c>shell.folioOnPath</c> existed (ADR 0731): such an
    /// install put <see cref="CommandFolder"/> on PATH unconditionally, and its settings file has no such key. When the key
    /// is not in the file and the entry is on PATH, writes true (so the Settings window shows the truth, and turning it off
    /// later removes the entry). A key in the file, with any value, is the user's choice and is never overridden. An
    /// absent key never removes an existing entry: if the file cannot be written the entry is kept for this run.
    /// </summary>
    public PathSettingMigration MigratePathSetting(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        bool? inFile = store.IsSetInFile(FolioOnPathKey);
        if (inFile == true)
        {
            return new PathSettingMigration(PathSettingMigrationOutcome.KeySet, store.Current.Shell.FolioOnPath);
        }

        if (!IsCommandFolderOnPath())
        {
            return new PathSettingMigration(PathSettingMigrationOutcome.EntryAbsent, store.Current.Shell.FolioOnPath);
        }

        if (inFile is null)
        {
            return new PathSettingMigration(PathSettingMigrationOutcome.NotWritten, FolioOnPath: true, "The settings file cannot be read or used.");
        }

        SettingsUpdateResult written = store.Update(s => s with { Shell = s.Shell with { FolioOnPath = true } });
        return written.Success
            ? new PathSettingMigration(PathSettingMigrationOutcome.Migrated, FolioOnPath: true)
            : new PathSettingMigration(PathSettingMigrationOutcome.NotWritten, FolioOnPath: true, written.Error);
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

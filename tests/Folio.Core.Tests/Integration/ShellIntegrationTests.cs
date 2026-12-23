using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Integration;

/// <summary>
/// The install, after-update and uninstall hooks' integration logic (ADR 0724, 0731) against an in-memory registry: the
/// hooks call <see cref="ShellIntegration.ApplySettings"/> (install, update) and <see cref="ShellIntegration.Uninstall"/>.
/// </summary>
public sealed class ShellIntegrationTests
{
    private const string Root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";
    private const string UserPathBefore = @"%USERPROFILE%\bin;C:\Tools";
    private const string CommandFolder = Root + @"\current\bin";

    private static InMemoryRegistry Hive(string path = UserPathBefore)
    {
        var registry = new InMemoryRegistry();
        registry.SeedKey(FileAssociations.ClassesKey);
        registry.Seed(UserPath.EnvironmentKey, UserPath.ValueName, RegistryData.ExpandString(path));
        return registry;
    }

    [Fact]
    public void Paths_follow_the_install_s_current_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        Assert.Equal(Root + @"\current\Folio.exe", integration.ExePath);
        Assert.Equal(CommandFolder, integration.CommandFolder);
        Assert.Equal(InstallLayout.CurrentExePath(Root), integration.ExePath);
    }

    [Fact]
    public void A_fresh_install_with_default_settings_changes_nothing_and_writes_no_settings_file()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive();
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.EntryAbsent, run.Migration.Outcome);
        Assert.False(run.FolioOnPath);
        Assert.False(run.Result.AssociationsChanged);
        Assert.Equal(UserPathChange.NotPresent, run.Result.Path);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal((0, 0), (notifier.Associations, notifier.Environment));
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void Install_adds_PATH_only_when_the_setting_is_on()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "folioOnPath": true } }""");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.KeySet, run.Migration.Outcome);
        Assert.Equal(UserPathChange.Added, run.Result.Path);
        Assert.Equal(RegistryData.ExpandString(UserPathBefore + ";" + CommandFolder), registry.GetValue("Environment", "Path"));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.Equal((0, 1), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Install_registers_the_types_the_user_enabled_before_a_reinstall()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "fileAssociations": { "markdown": true } }""");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.True(run.Result.AssociationsChanged);
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, integration.ExePath));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Html"));
        Assert.Equal(RegistryData.ExpandString(UserPathBefore), registry.GetValue("Environment", "Path"));
        Assert.Equal((1, 0), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void An_update_of_an_older_install_keeps_its_PATH_entry_and_records_the_choice()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        // An install from before shell.folioOnPath existed: PATH holds the entry, settings.json does not hold the key.
        using var dir = new TempSettingsDir();
        const string original = """
            {
              // the user's own comment
              "schemaVersion": 1,
              "theme": "dark"
            }
            """;
        dir.WriteSettings(original);
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive(UserPathBefore + ";" + CommandFolder);
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.Migrated, run.Migration.Outcome);
        Assert.True(run.FolioOnPath);
        Assert.Equal(UserPathChange.AlreadyPresent, run.Result.Path);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal((0, 0), (notifier.Associations, notifier.Environment));
        Assert.True(store.Current.Shell.FolioOnPath);
        Assert.True(store.IsSetInFile(ShellIntegration.FolioOnPathKey));
        Assert.Equal(ThemeMode.Dark, store.Current.Theme); // the rest of the file is kept

        // The next update finds the key and leaves the file alone.
        string migrated = dir.ReadSettings();
        ShellIntegrationRun again = integration.ApplySettings(store);
        Assert.Equal(PathSettingMigrationOutcome.KeySet, again.Migration.Outcome);
        Assert.Equal(migrated, dir.ReadSettings());
    }

    [Fact]
    public void An_update_of_an_older_install_without_a_settings_file_creates_it_with_the_choice()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive(UserPathBefore + ";" + CommandFolder);
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.Migrated, run.Migration.Outcome);
        Assert.Equal(UserPathChange.AlreadyPresent, run.Result.Path);
        Assert.Contains("\"folioOnPath\": true", dir.ReadSettings(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_explicit_off_is_the_user_s_choice_and_removes_the_entry()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "folioOnPath": false } }""");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive(UserPathBefore + ";" + CommandFolder);
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.KeySet, run.Migration.Outcome);
        Assert.Equal(UserPathChange.Removed, run.Result.Path);
        Assert.Equal(RegistryData.ExpandString(UserPathBefore), registry.GetValue("Environment", "Path"));
        Assert.Equal((0, 1), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void An_unusable_settings_file_never_removes_an_existing_entry_and_is_left_untouched()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        using var dir = new TempSettingsDir();
        dir.WriteSettings("{ not json");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive(UserPathBefore + ";" + CommandFolder);
        IReadOnlyList<string> before = registry.Snapshot();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.Equal(PathSettingMigrationOutcome.NotWritten, run.Migration.Outcome);
        Assert.True(run.FolioOnPath);
        Assert.NotNull(run.Migration.Error);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal("{ not json", dir.ReadSettings());
    }

    [Fact]
    public void Re_applying_writes_and_notifies_nothing()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "folioOnPath": true }, "fileAssociations": { "markdown": true, "html": true } }""");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        integration.ApplySettings(store);
        IReadOnlyList<string> installed = registry.Snapshot();

        ShellIntegrationRun updated = integration.ApplySettings(store);

        Assert.False(updated.Result.AssociationsChanged);
        Assert.Equal(UserPathChange.AlreadyPresent, updated.Result.Path);
        Assert.Equal(installed, registry.Snapshot());
        Assert.Equal((1, 1), (notifier.Associations, notifier.Environment)); // only the first run notified
    }

    [Fact]
    public void An_update_repairs_a_missing_value()
    {
        InMemoryRegistry registry = Hive();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);
        var settings = new FileAssociationSettings { Html = true };
        integration.Apply(settings, folioOnPath: true);
        IReadOnlyList<string> installed = registry.Snapshot();
        registry.DeleteKeyTree(@"Software\Classes\Folio.Html\shell");

        Assert.True(integration.Apply(settings, folioOnPath: true).AssociationsChanged);
        Assert.Equal(installed, registry.Snapshot());
    }

    [Fact]
    public void Uninstall_removes_everything_whatever_the_settings_say()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(@"Software\Classes\.md\OpenWithProgids", "VSCode.md", RegistryData.Empty);
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        integration.Apply(new FileAssociationSettings { Markdown = true, Html = true }, folioOnPath: true);

        // The settings file still says "on": uninstall removes everything regardless (it is not a toggle).
        ShellIntegrationResult result = integration.Uninstall();

        Assert.True(result.AssociationsChanged);
        Assert.Equal(UserPathChange.Removed, result.Path);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal((2, 2), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Uninstall_removes_the_Text_registration_whatever_the_settings_say()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(@"Software\Classes\.txt\OpenWithProgids", "txtfile", RegistryData.Empty);
        IReadOnlyList<string> before = registry.Snapshot();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);
        Assert.True(integration.Apply(new FileAssociationSettings { Text = true }, folioOnPath: false).AssociationsChanged);
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Text, integration.ExePath));

        Assert.True(integration.Uninstall().AssociationsChanged);

        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Text"));
        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void Install_adds_the_folder_verbs_only_when_the_setting_is_on_and_uninstall_removes_them()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(@"Software\Classes\Directory\shell\VSCode\command", null, RegistryData.String("\"C:\\Code.exe\" \"%V\""));
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        Assert.False(integration.Apply(new FileAssociationSettings(), folioOnPath: false).AssociationsChanged);
        Assert.Equal(before, registry.Snapshot());

        Assert.True(integration.Apply(new FileAssociationSettings { Folders = true }, folioOnPath: false).AssociationsChanged);
        Assert.Equal(
            RegistryData.String("\"" + integration.ExePath + "\" \"%V\""),
            registry.GetValue(@"Software\Classes\Directory\Background\shell\Folio.Open\command", null));

        // The settings file still says "on": uninstall removes the verbs regardless, and only Folio's.
        Assert.True(integration.Uninstall().AssociationsChanged);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal(2, notifier.Associations);
    }

    [Fact]
    public void Uninstall_of_an_install_without_PATH_leaves_PATH_alone()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationResult result = integration.Uninstall();

        Assert.Equal(UserPathChange.NotPresent, result.Path);
        Assert.Equal(RegistryData.ExpandString(UserPathBefore), registry.GetValue("Environment", "Path"));
        Assert.Equal(0, notifier.Environment);
    }

    [Fact]
    public void Turning_PATH_on_and_off_adds_and_removes_only_Folio_s_entry()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationResult on = integration.Apply(new FileAssociationSettings(), folioOnPath: true);
        Assert.True(integration.IsCommandFolderOnPath());
        ShellIntegrationResult off = integration.Apply(new FileAssociationSettings(), folioOnPath: false);

        Assert.Equal((UserPathChange.Added, UserPathChange.Removed), (on.Path, off.Path));
        Assert.False(on.AssociationsChanged || off.AssociationsChanged);
        Assert.False(integration.IsCommandFolderOnPath());
        Assert.Equal(RegistryData.ExpandString(UserPathBefore), registry.GetValue("Environment", "Path"));
        Assert.Equal((0, 2), (notifier.Associations, notifier.Environment));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void Only_a_normally_started_installed_copy_follows_the_settings(bool installed, bool overridden, bool automation, bool expected)
    {
        Assert.Equal(expected, ShellIntegrationPolicy.FollowsSettings(installed ? Root : null, overridden, automation));
    }

    [Fact]
    public void The_preview_handler_path_is_in_the_install_s_current_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        Assert.Equal(Root + @"\current\Folio.PreviewHandler.exe", integration.PreviewHandlerPath);
        Assert.Equal(InstallLayout.CurrentPreviewHandlerPath(Root), integration.PreviewHandlerPath);
    }

    [Fact]
    public void Install_registers_the_Explorer_preview_only_when_the_setting_is_on()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "explorerPreview": true } }""");
        using var store = new SettingsStore(dir.Paths);
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationRun run = integration.ApplySettings(store);

        Assert.True(run.ExplorerPreview);
        Assert.NotNull(run.Result.ExplorerPreview);
        Assert.True(run.Result.ExplorerPreview!.Changed);
        Assert.Equal([".md", ".markdown"], ExplorerPreviewRegistration.RegisteredExtensions(registry, integration.PreviewHandlerPath));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.Equal((1, 0), (notifier.Associations, notifier.Environment));

        // Again: nothing to write, nothing to announce.
        ShellIntegrationRun again = integration.ApplySettings(store);
        Assert.False(again.Result.ExplorerPreview!.Changed);
        Assert.Equal((1, 0), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Uninstall_removes_the_Explorer_preview_but_not_another_apps_handler()
    {
        InMemoryRegistry registry = ExplorerPreviewRegistrationTests.Hive(Hive());
        const string other = "{45C61D60-1D4B-4D3F-A1D2-ACDB4F6EC0F0}";
        registry.Seed(ExplorerPreviewRegistration.HandlerKey(".markdown"), null, RegistryData.String(other));
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        ShellIntegrationResult applied = integration.Apply(new FileAssociationSettings { Markdown = true }, folioOnPath: false, explorerPreview: true);
        Assert.Equal([".markdown"], applied.ExplorerPreview!.Blocked);

        ShellIntegrationResult result = integration.Uninstall();

        Assert.True(result.AssociationsChanged || result.ExplorerPreview?.Changed == true);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal(RegistryData.String(other), registry.GetValue(ExplorerPreviewRegistration.HandlerKey(".markdown"), null));
    }
}

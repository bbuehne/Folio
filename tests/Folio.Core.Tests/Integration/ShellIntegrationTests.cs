using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class ShellIntegrationTests
{
    private const string Root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";

    private static InMemoryRegistry Hive()
    {
        var registry = new InMemoryRegistry();
        registry.SeedKey(FileAssociations.ClassesKey);
        registry.Seed(UserPath.EnvironmentKey, UserPath.ValueName, RegistryData.ExpandString(@"%USERPROFILE%\bin;C:\Tools"));
        return registry;
    }

    [Fact]
    public void Paths_follow_the_install_s_current_folder()
    {
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        Assert.Equal(Root + @"\current\Folio.exe", integration.ExePath);
        Assert.Equal(Root + @"\current\bin", integration.CommandFolder);
        Assert.Equal(InstallLayout.CurrentExePath(Root), integration.ExePath);
    }

    [Fact]
    public void Install_with_default_settings_adds_only_the_PATH_entry_and_notifies_only_the_environment()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationResult result = integration.Install(new FileAssociationSettings());

        Assert.False(result.AssociationsChanged);
        Assert.Equal(UserPathChange.Added, result.Path);
        Assert.Equal(RegistryData.ExpandString(@"%USERPROFILE%\bin;C:\Tools;" + Root + @"\current\bin"), registry.GetValue("Environment", "Path"));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.Equal((0, 1), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Install_registers_the_types_the_user_enabled_before_a_reinstall()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationResult result = integration.Install(new FileAssociationSettings { Markdown = true });

        Assert.True(result.AssociationsChanged);
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, integration.ExePath));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Html"));
        Assert.Equal((1, 1), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void An_update_keeps_everything_and_re_running_writes_and_notifies_nothing()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        var settings = new FileAssociationSettings { Markdown = true, Html = true };
        integration.Install(settings);
        IReadOnlyList<string> installed = registry.Snapshot();

        ShellIntegrationResult updated = integration.Updated(settings);
        ShellIntegrationResult again = integration.Install(settings);

        Assert.False(updated.AssociationsChanged);
        Assert.Equal(UserPathChange.AlreadyPresent, updated.Path);
        Assert.False(again.AssociationsChanged);
        Assert.Equal(installed, registry.Snapshot());
        Assert.Equal((1, 1), (notifier.Associations, notifier.Environment)); // only the first install notified
    }

    [Fact]
    public void An_update_repairs_a_missing_value()
    {
        InMemoryRegistry registry = Hive();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);
        var settings = new FileAssociationSettings { Html = true };
        integration.Install(settings);
        IReadOnlyList<string> installed = registry.Snapshot();
        registry.DeleteKeyTree(@"Software\Classes\Folio.Html\shell");

        Assert.True(integration.Updated(settings).AssociationsChanged);
        Assert.Equal(installed, registry.Snapshot());
    }

    [Fact]
    public void Uninstall_removes_exactly_what_install_and_the_toggles_added()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(@"Software\Classes\.md\OpenWithProgids", "VSCode.md", RegistryData.Empty);
        IReadOnlyList<string> before = registry.Snapshot();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        integration.Install(new FileAssociationSettings());
        integration.ApplyAssociations(new FileAssociationSettings { Markdown = true, Html = true });

        // The settings file still says "on": uninstall removes everything regardless (it is not a toggle).
        ShellIntegrationResult result = integration.Uninstall();

        Assert.True(result.AssociationsChanged);
        Assert.Equal(UserPathChange.Removed, result.Path);
        Assert.Equal(before, registry.Snapshot());
        Assert.Equal((2, 2), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Toggles_never_touch_PATH()
    {
        InMemoryRegistry registry = Hive();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);

        ShellIntegrationResult on = integration.ApplyAssociations(new FileAssociationSettings { Html = true });
        ShellIntegrationResult off = integration.ApplyAssociations(new FileAssociationSettings());

        Assert.Null(on.Path);
        Assert.True(on.AssociationsChanged && off.AssociationsChanged);
        Assert.Equal(RegistryData.ExpandString(@"%USERPROFILE%\bin;C:\Tools"), registry.GetValue("Environment", "Path"));
        Assert.Equal((2, 0), (notifier.Associations, notifier.Environment));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void Only_a_normally_started_installed_copy_follows_the_toggles(bool installed, bool overridden, bool automation, bool expected)
    {
        Assert.Equal(expected, ShellIntegrationPolicy.FollowsSettings(installed ? Root : null, overridden, automation));
    }
}

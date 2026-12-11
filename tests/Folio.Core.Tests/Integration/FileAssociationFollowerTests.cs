using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class FileAssociationFollowerTests
{
    private const string Root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";

    [Fact]
    public void Start_applies_toggles_saved_while_Folio_was_closed()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "fileAssociations": { "markdown": true } }""");
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        using var follower = new FileAssociationFollower(store, integration, NullLogger.Instance, work => work());

        follower.Start();

        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, integration.ExePath));
        Assert.Equal(1, notifier.Associations);
        Assert.Equal(0, notifier.Environment);
    }

    [Fact]
    public void Turning_a_toggle_on_and_off_registers_and_unregisters_that_type()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        using var follower = new FileAssociationFollower(store, integration, NullLogger.Instance, work => work());
        follower.Start();
        Assert.Equal(0, notifier.Associations); // all off by default: nothing written, nothing announced
        IReadOnlyList<string> empty = registry.Snapshot();

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Html = true } });
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, integration.ExePath));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Html = false } });
        Assert.Equal(empty, registry.Snapshot().Where(k => !k.Equals("Software", StringComparison.Ordinal) && !k.Equals(FileAssociations.ClassesKey, StringComparison.Ordinal)));
        Assert.Equal(2, notifier.Associations);
    }

    [Fact]
    public void Other_settings_changes_do_not_touch_the_registry()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        int runs = 0;
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        using var follower = new FileAssociationFollower(store, integration, NullLogger.Instance, work => { runs++; work(); });

        store.Update(s => s with { HotExit = !s.HotExit });

        Assert.Equal(0, runs);
    }

    [Fact]
    public void After_dispose_nothing_is_applied()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var follower = new FileAssociationFollower(store, new ShellIntegration(registry, new RecordingNotifier(), Root), NullLogger.Instance, work => work());
        follower.Dispose();

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Markdown = true } });
        follower.Start();

        Assert.Empty(registry.Keys);
    }
}

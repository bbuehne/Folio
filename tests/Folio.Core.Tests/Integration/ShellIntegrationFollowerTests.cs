using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class ShellIntegrationFollowerTests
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
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());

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
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());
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
    public void Turning_folders_on_and_off_adds_and_removes_the_folder_verbs_and_tells_Windows()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        registry.SeedKey(FileAssociations.ClassesKey);
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());
        follower.Start();
        IReadOnlyList<string> empty = registry.Snapshot();
        Assert.False(registry.KeyExists(@"Software\Classes\Directory")); // off by default

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Folders = true } });
        Assert.True(FileAssociations.AreFoldersRegistered(registry, integration.ExePath));
        Assert.Equal(1, notifier.Associations);

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Folders = false } });
        Assert.Equal(empty, registry.Snapshot());
        Assert.Equal(2, notifier.Associations);
    }

    [Fact]
    public void Start_applies_a_folders_toggle_saved_while_Folio_was_closed()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "fileAssociations": { "folders": true } }""");
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());

        follower.Start();

        Assert.True(FileAssociations.AreFoldersRegistered(registry, integration.ExePath));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
    }

    [Fact]
    public void Other_settings_changes_do_not_touch_the_registry()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        int runs = 0;
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => { runs++; work(); });

        store.Update(s => s with { HotExit = !s.HotExit });

        Assert.Equal(0, runs);
    }

    [Fact]
    public void The_default_app_offer_setting_does_not_touch_the_registry()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        int runs = 0;
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => { runs++; work(); });

        store.Update(s => s with { FileAssociations = s.FileAssociations with { AskToMakeDefault = false } });

        Assert.Equal(0, runs); // fileAssociations.askToMakeDefault is read by the offer alone (ADR 0735)
    }

    [Fact]
    public void After_dispose_nothing_is_applied()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var follower = new ShellIntegrationFollower(store, new ShellIntegration(registry, new RecordingNotifier(), Root), NullLogger.Instance, work => work());
        follower.Dispose();

        store.Update(s => s with { FileAssociations = s.FileAssociations with { Markdown = true } });
        follower.Start();

        Assert.Empty(registry.Keys);
    }

    [Fact]
    public void Turning_PATH_on_and_off_in_the_settings_adds_and_removes_the_entry()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        registry.Seed(UserPath.EnvironmentKey, UserPath.ValueName, RegistryData.ExpandString(@"C:\Tools"));
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());
        follower.Start();
        Assert.False(integration.IsCommandFolderOnPath()); // off by default (owner decision q15)

        store.Update(s => s with { Shell = s.Shell with { FolioOnPath = true } });
        Assert.Equal(RegistryData.ExpandString(@"C:\Tools;" + integration.CommandFolder), registry.GetValue("Environment", "Path"));

        store.Update(s => s with { Shell = s.Shell with { FolioOnPath = false } });
        Assert.Equal(RegistryData.ExpandString(@"C:\Tools"), registry.GetValue("Environment", "Path"));
        Assert.Equal((0, 2), (notifier.Associations, notifier.Environment));
    }

    [Fact]
    public void Start_migrates_an_older_install_s_PATH_entry_instead_of_removing_it()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var integration = new ShellIntegration(registry, new RecordingNotifier(), Root);
        registry.Seed(UserPath.EnvironmentKey, UserPath.ValueName, RegistryData.ExpandString(@"C:\Tools;" + integration.CommandFolder));
        IReadOnlyList<string> before = registry.Snapshot();
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());

        follower.Start();

        Assert.Equal(before, registry.Snapshot());
        Assert.True(store.Current.Shell.FolioOnPath);
        Assert.True(store.IsSetInFile(ShellIntegration.FolioOnPathKey));
    }

    [Fact]
    public void Turning_the_Explorer_preview_on_and_off_registers_and_removes_the_handler()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        var registry = new InMemoryRegistry();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(registry, notifier, Root);
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());
        follower.Start();
        Assert.Empty(registry.Keys); // off by default

        store.Update(s => s with { Shell = s.Shell with { ExplorerPreview = true } });
        Assert.Equal([".md", ".markdown"], ExplorerPreviewRegistration.RegisteredExtensions(registry, integration.PreviewHandlerPath));

        store.Update(s => s with { Shell = s.Shell with { ExplorerPreview = false } });
        Assert.Empty(ExplorerPreviewRegistration.RegisteredExtensions(registry, integration.PreviewHandlerPath));
        Assert.False(registry.KeyExists(ExplorerPreviewRegistration.ClsidKey));
        Assert.Equal((2, 0), (notifier.Associations, notifier.Environment));
    }

    private static string SeedPreviewHandlerFolder(TempSettingsDir dir)
    {
        string log = Path.Combine(dir.Paths.PreviewHandlerLogsDirectory, "preview-handler-20261211.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, "log\n");
        Directory.CreateDirectory(dir.Paths.PreviewHandlerWebView2Directory);
        return log;
    }

    [Fact]
    public void Turning_the_Explorer_preview_off_removes_its_LocalLow_folder_once_no_handler_runs()
    {
        // folio-4x5.18: the handler's logs and WebView2 user data go with it, but never under a running handler.
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "explorerPreview": true } }""");
        using var store = new SettingsStore(dir.Paths);
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        bool running = true;
        using var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work(), dir.Paths, () => running);
        follower.Start();
        SeedPreviewHandlerFolder(dir);

        store.Update(s => s with { Shell = s.Shell with { ExplorerPreview = false } });
        Assert.True(Directory.Exists(dir.Paths.PreviewHandlerDirectory), "Kept while a handler process runs.");

        running = false;
        follower.Start(); // the next application (next start of Folio, or the next settings change)
        Assert.False(Directory.Exists(dir.Paths.PreviewHandlerDirectory));
    }

    [Fact]
    public void The_LocalLow_folder_stays_while_the_Explorer_preview_is_on_or_no_paths_were_given()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "explorerPreview": true } }""");
        using var store = new SettingsStore(dir.Paths);
        var integration = new ShellIntegration(new InMemoryRegistry(), new RecordingNotifier(), Root);
        string log = SeedPreviewHandlerFolder(dir);
        using (var follower = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work(), dir.Paths, () => false))
        {
            follower.Start();
            Assert.True(File.Exists(log));
        }

        store.Update(s => s with { Shell = s.Shell with { ExplorerPreview = false } });
        using var withoutPaths = new ShellIntegrationFollower(store, integration, NullLogger.Instance, work => work());
        withoutPaths.Start();
        Assert.True(File.Exists(log));
    }
}

using Folio.Core.Integration;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary><c>shell.folioOnPath</c> (ADR 0731, owner decision q15) and <see cref="SettingsStore.IsSetInFile"/>.</summary>
public sealed class ShellSettingsTests
{
    [Fact]
    public void The_folio_command_is_off_by_default()
    {
        Assert.False(FolioSettings.Defaults.Shell.FolioOnPath);
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.False(store.Current.Shell.FolioOnPath); // a file without the key gets the default
    }

    [Fact]
    public void The_key_is_read_and_written_as_shell_folioOnPath()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "folioOnPath": true } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Current.Shell.FolioOnPath);
            Assert.True(store.Update(s => s with { Shell = s.Shell with { FolioOnPath = false } }).Success);
        }

        Assert.Contains("\"folioOnPath\": false", dir.ReadSettings(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_default_app_offer_is_on_by_default_and_kept_as_fileAssociations_askToMakeDefault()
    {
        Assert.True(FolioSettings.Defaults.FileAssociations.AskToMakeDefault);
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "fileAssociations": { "markdown": true, "askToMakeDefault": "no" } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Current.FileAssociations.AskToMakeDefault); // invalid: the default, with a diagnostic
            Assert.Contains(store.Diagnostics, d => d.Key == "fileAssociations.askToMakeDefault" && d.Code == SettingsDiagnosticCode.InvalidValue);
            Assert.True(store.Update(s => s with { FileAssociations = s.FileAssociations with { AskToMakeDefault = false } }).Success);
        }

        Assert.Contains("\"askToMakeDefault\": false", dir.ReadSettings(), StringComparison.Ordinal);
        using var reread = new SettingsStore(dir.Paths);
        Assert.False(reread.Current.FileAssociations.AskToMakeDefault);
        Assert.True(reread.Current.FileAssociations.Markdown);
    }

    [Fact]
    public void An_invalid_value_uses_the_default_with_a_diagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "folioOnPath": "yes" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.False(store.Current.Shell.FolioOnPath);
        Assert.Contains(store.Diagnostics, d => d.Key == ShellIntegration.FolioOnPathKey && d.Code == SettingsDiagnosticCode.InvalidValue);
    }

    [Fact]
    public void IsSetInFile_tells_a_missing_key_from_one_the_user_wrote()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        Assert.False(store.IsSetInFile(ShellIntegration.FolioOnPathKey)); // no file

        dir.WriteSettings("""{ "shell": { } }""");
        Assert.False(store.IsSetInFile(ShellIntegration.FolioOnPathKey));

        dir.WriteSettings("""{ "shell": { "folioOnPath": false } }""");
        Assert.True(store.IsSetInFile(ShellIntegration.FolioOnPathKey));

        dir.WriteSettings("""{ "shell": 3 }""");
        Assert.False(store.IsSetInFile(ShellIntegration.FolioOnPathKey));

        dir.WriteSettings("{ broken");
        Assert.Null(store.IsSetInFile(ShellIntegration.FolioOnPathKey)); // cannot be used: unknown

        Assert.Throws<ArgumentException>(() => store.IsSetInFile("shell.nope"));
    }

    [Fact]
    public void The_Explorer_preview_is_off_by_default_and_kept_as_shell_explorerPreview()
    {
        Assert.False(FolioSettings.Defaults.Shell.ExplorerPreview);
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "shell": { "explorerPreview": true } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Current.Shell.ExplorerPreview);
            Assert.True(store.IsSetInFile("shell.explorerPreview"));
            Assert.True(store.Update(s => s with { Shell = s.Shell with { ExplorerPreview = false } }).Success);
        }

        Assert.Contains("\"explorerPreview\": false", dir.ReadSettings(), StringComparison.Ordinal);

        dir.WriteSettings("""{ "shell": { "explorerPreview": "yes" } }""");
        using var invalid = new SettingsStore(dir.Paths);
        Assert.False(invalid.Current.Shell.ExplorerPreview);
    }

    [Fact]
    public void Open_with_Folio_for_folders_is_off_by_default_and_kept_as_fileAssociations_folders()
    {
        Assert.False(FolioSettings.Defaults.FileAssociations.Folders);
        using var dir = new TempSettingsDir();
        // A version 1 file from before the key: no migration needed, the default applies (ADR 0737).
        dir.WriteSettings("""{ "schemaVersion": 1, "fileAssociations": { "markdown": true } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.False(store.Current.FileAssociations.Folders);
            Assert.True(store.Current.FileAssociations.Markdown);
            Assert.False(store.IsSetInFile("fileAssociations.folders"));
            Assert.True(store.Update(s => s with { FileAssociations = s.FileAssociations with { Folders = true } }).Success);
            Assert.True(store.IsSetInFile("fileAssociations.folders"));
        }

        string written = dir.ReadSettings();
        Assert.Contains("\"folders\": true", written, StringComparison.Ordinal);
        Assert.Contains("\"markdown\": true", written, StringComparison.Ordinal);

        dir.WriteSettings("""{ "fileAssociations": { "folders": "yes" } }""");
        using var invalid = new SettingsStore(dir.Paths);
        Assert.False(invalid.Current.FileAssociations.Folders);
        Assert.Contains(invalid.Diagnostics, d => d.Key == "fileAssociations.folders");
    }
}

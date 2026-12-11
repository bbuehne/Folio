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
}

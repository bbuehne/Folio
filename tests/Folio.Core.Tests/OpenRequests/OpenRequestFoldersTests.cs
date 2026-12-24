using Folio.Core.OpenRequests;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Xunit;

namespace Folio.Core.Tests.OpenRequests;

/// <summary>The switch and the allowed project folders in the settings file (ADR 0881).</summary>
public sealed class OpenRequestFoldersTests
{
    [Fact]
    public void Validate_takes_a_full_local_folder_and_refuses_a_whole_drive_and_anything_else()
    {
        string folder = OperatingSystem.IsWindows() ? @"c:\Projects\Site\" : "/projects/site/";
        Assert.Null(OpenRequestFolders.Validate(folder));
        Assert.Equal(OperatingSystem.IsWindows() ? @"C:\Projects\Site" : "/projects/site", OpenRequestFolders.Normalize(folder));
        foreach (string? bad in new[] { null, "", "Site", @"..\Site", Path.GetPathRoot(folder) })
        {
            Assert.NotNull(OpenRequestFolders.Validate(bad));
        }
    }

    [Fact]
    public void Folders_are_compared_by_the_platforms_rule() =>
        Assert.Equal(PathIdentity.Equals("/caf\u00e9/A", "/cafe\u0301/a"), OpenRequestFolders.Comparer.Equals("/caf\u00e9/A", "/cafe\u0301/a"));

    [Fact]
    public void Network_folders_are_refused() => Assert.NotNull(OpenRequestFolders.Validate(@"\\server\share\site"));

    [Fact]
    public void The_settings_start_off_and_empty_are_kept_and_an_unusable_list_allows_nothing()
    {
        const string key = "connections.openRequestFolders";
        string folder = OpenRequestFolders.Normalize(Path.Combine(Path.GetTempPath(), "site"));
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.False(store.Current.Connections.OpenRequests);
            Assert.Empty(store.Current.Connections.OpenRequestFolders);
            Assert.True(store.Update(s => s with { Connections = s.Connections with { OpenRequests = true, OpenRequestFolders = [folder] } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.True(again.Current.Connections.OpenRequests);
        Assert.Equal([folder], again.Current.Connections.OpenRequestFolders);
        Assert.True(again.ResetToDefault(key).Success);
        Assert.Empty(again.Current.Connections.OpenRequestFolders);

        dir.WriteSettings("""{ "connections": { "openRequestFolders": ["Site"] } }""");
        using var bad = new SettingsStore(dir.Paths);
        Assert.Empty(bad.Current.Connections.OpenRequestFolders);
        Assert.Single(bad.Diagnostics, d => d.Key == key);
    }
}

using System.Runtime.Versioning;
using Folio.Core.Integration;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class DefaultAppsTests
{
    private const string Exe = @"C:\Users\Ada\AppData\Local\FolioApp\current\Folio.exe";

    [Fact]
    public void The_settings_page_is_Windows_Default_apps_for_Folio_s_per_user_registration()
    {
        Assert.Equal("ms-settings:defaultapps?registeredAppUser=Folio", DefaultApps.SettingsPageUri.OriginalString);
        Assert.Equal("ms-settings", DefaultApps.SettingsPageUri.Scheme);
        Assert.Equal(FileAssociations.RegisteredAppName, "Folio");
    }

    [Fact]
    public void Folio_s_ProgID_as_the_default_counts_as_Folio()
    {
        var query = new FakeAssociationQuery();
        query.ProgIds[".md"] = "Folio.Markdown";
        query.ProgIds[".markdown"] = "folio.markdown"; // ProgIDs compare case-insensitively

        FileTypeDefault result = DefaultApps.Check(query, FileAssociations.Markdown, exePath: null);

        Assert.True(result.IsFolioForPrimary);
        Assert.True(result.IsFolioForAll);
        Assert.Equal([".md", ".markdown"], result.FolioExtensions);
    }

    [Fact]
    public void This_Folio_s_exe_as_the_default_counts_as_Folio_whatever_the_ProgID()
    {
        var query = new FakeAssociationQuery();
        query.ProgIds[".html"] = "Applications\\Folio.exe";
        query.Executables[".html"] = @"c:\users\ada\appdata\local\FolioApp\current\FOLIO.EXE";
        query.Executables[".htm"] = @"C:\Other\Folio.exe";

        FileTypeDefault result = DefaultApps.Check(query, FileAssociations.Html, Exe);

        Assert.True(result.IsFolioForPrimary);
        Assert.False(result.IsFolioForAll);
        Assert.Equal([".html"], result.FolioExtensions);
    }

    [Fact]
    public void Another_app_or_no_default_is_not_Folio()
    {
        var query = new FakeAssociationQuery();
        query.ProgIds[".md"] = "VSCode.md";
        query.Executables[".md"] = @"C:\Code\Code.exe";

        FileTypeDefault result = DefaultApps.Check(query, FileAssociations.Markdown, Exe);

        Assert.False(result.IsFolioForPrimary);
        Assert.False(result.IsFolioForAll);
        Assert.Empty(result.FolioExtensions);
        Assert.Equal("VSCode.md", result.Extensions[0].ProgId);
        Assert.Null(result.Extensions[1].ProgId);
        Assert.Equal(FileAssociations.All.Count, DefaultApps.CheckAll(query, Exe).Count);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void The_real_query_reads_without_failing_and_answers_null_for_an_unknown_extension()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "AssocQueryString is Windows only");
        var query = new WindowsAssociationQuery();

        // Read only (ADR 0735): AssocQueryString never writes, so the developer's real defaults are safe.
        Assert.Null(query.DefaultProgId(".folio-test-no-such-extension"));
        Assert.Null(query.DefaultExecutable(".folio-test-no-such-extension"));
        string? txt = query.DefaultExecutable(".txt");
        Assert.True(txt is null || Path.IsPathFullyQualified(txt), txt);
        Assert.Throws<ArgumentException>(() => query.DefaultProgId("md"));
    }

    private sealed class FakeAssociationQuery : IAssociationQuery
    {
        public Dictionary<string, string> ProgIds { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Executables { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? DefaultProgId(string extension) => ProgIds.GetValueOrDefault(extension);

        public string? DefaultExecutable(string extension) => Executables.GetValueOrDefault(extension);
    }
}

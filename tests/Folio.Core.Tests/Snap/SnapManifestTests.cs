using Folio.Core.Ipc;
using Folio.Snap;
using Xunit;

namespace Folio.Core.Tests.Snap;

/// <summary>Folio.Snap manifest parsing (ADR 0113). Inputs are temp files; fixtures/ is only read.</summary>
public sealed class SnapManifestTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-snap-tests", Guid.NewGuid().ToString("N"));

    public SnapManifestTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.md"), "# a\n");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SnapManifest Parse(string json) => SnapManifest.Parse(json, _dir);

    private string Fails(string json) => Assert.Throws<SnapException>(() => Parse(json)).Message;

    [Fact]
    public void ValidManifest_AppliesDefaultsAndResolvesRelativePaths()
    {
        SnapManifest manifest = Parse(
            """
            // comments are allowed
            {
              "version": 1,
              "defaults": { "width": 1000, "themes": ["dark"] },
              "shots": [
                { "name": "one", "files": [ { "path": "a.md" } ], "viewMode": "split" },
                { "name": "two-b", "files": [ { "name": "x.md", "base64": "AAEC" } ], "height": 500, "themes": ["light", "dark"] },
                { "name": "empty" },
              ]
            }
            """);

        Assert.Collection(
            manifest.Shots,
            one =>
            {
                Assert.Equal("one", one.Name);
                SnapInput input = Assert.Single(one.Inputs);
                Assert.Equal("a.md", input.FileName);
                Assert.Equal(Path.Combine(_dir, "a.md"), input.SourcePath);
                Assert.Equal(AutomationViewMode.Split, one.ViewMode);
                Assert.Equal((1000, SnapManifest.DefaultHeight), (one.Width, one.Height));
                Assert.Equal([AutomationTheme.Dark], one.Themes);
            },
            two =>
            {
                SnapInput input = Assert.Single(two.Inputs);
                Assert.Equal("x.md", input.FileName);
                Assert.Null(input.SourcePath);
                Assert.Equal([0, 1, 2], input.Bytes);
                Assert.Null(two.ViewMode);
                Assert.Equal((1000, 500), (two.Width, two.Height));
                Assert.Equal([AutomationTheme.Light, AutomationTheme.Dark], two.Themes);
            },
            empty =>
            {
                Assert.Empty(empty.Inputs);
                Assert.Equal([AutomationTheme.Dark], empty.Themes);
            });
    }

    [Fact]
    public void ThemesDefaultToLightAndDark()
    {
        SnapShot shot = Assert.Single(Parse("""{ "version": 1, "shots": [ { "name": "s" } ] }""").Shots);

        Assert.Equal([AutomationTheme.Light, AutomationTheme.Dark], shot.Themes);
        Assert.Equal((SnapManifest.DefaultWidth, SnapManifest.DefaultHeight), (shot.Width, shot.Height));
    }

    [Theory]
    [InlineData("""{ "version": 2, "shots": [ { "name": "s" } ] }""", "version 2")]
    [InlineData("""{ "version": 1, "shots": [] }""", "no shots")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "colour": "red" } ] }""", "not valid")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "Bad Name" } ] }""", "lowercase")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s" }, { "name": "s" } ] }""", "used twice")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "viewMode": "preview" } ] }""", "viewMode")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "width": 100 } ] }""", "outside")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": [] } ] }""", "themes is empty")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": ["sepia"] } ] }""", "sepia")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": ["dark", "dark"] } ] }""", "twice")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "missing.md" } ] } ] }""", "does not exist")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md", "base64": "AA==" } ] } ] }""", "exactly one")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "base64": "AA==" } ] } ] }""", "needs a 'name'")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "name": "x.md", "base64": "!!" } ] } ] }""", "not valid")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "name": "..", "base64": "AA==" } ] } ] }""", "not a valid file name")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" }, { "path": "a.md" } ] } ] }""", "two files")]
    [InlineData("""{ "version": 1 }""", "not valid")]
    public void InvalidManifests_AreRejectedWithAClearMessage(string json, string expected)
    {
        Assert.Contains(expected, Fails(json), StringComparison.Ordinal);
    }

    [Fact]
    public void OutputFileNames_CarryTheTheme()
    {
        Assert.Equal("shot-light.png", SnapManifest.OutputFileName("shot", AutomationTheme.Light));
        Assert.Equal("shot-dark.png", SnapManifest.OutputFileName("shot", AutomationTheme.Dark));
    }

    [Fact]
    public void TheCommittedM1Manifest_IsValid_AndItsFixturesExist()
    {
        string manifest = Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m1.snap.json");

        SnapManifest parsed = SnapManifest.Load(manifest);

        Assert.Contains(parsed.Shots, s => s.Name == "empty-window" && s.Inputs.Count == 0);
        Assert.Contains(parsed.Shots, s => s.Inputs.Any(i => i.Bytes is not null));
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs).Where(i => i.SourcePath is not null), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void CommandLine_RequiresExeOutAndManifest()
    {
        Assert.Contains("required", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--exe", "f.exe"])).Message, StringComparison.Ordinal);
        Assert.Contains("Unknown", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--fast"])).Message, StringComparison.Ordinal);
        Assert.Contains("whole number", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--step-timeout", "0"])).Message, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root not found.");
    }
}

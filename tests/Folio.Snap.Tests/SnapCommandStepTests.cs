using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The <c>command</c> step and the <c>captureWindow</c> shot option (folio-wju): manifest validation, and the committed
/// M5 manifest's use of them.</summary>
public sealed class SnapCommandStepTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-snap-command-tests", Guid.NewGuid().ToString("N"));

    public SnapCommandStepTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.md"), "# a\n");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SnapManifest Parse(string json) => SnapManifest.Parse(json, _dir);

    private string Fails(string json) => Assert.Throws<SnapException>(() => Parse(json)).Message;

    private static string Shot(string extra) =>
        $$"""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" } ], {{extra}} } ] }""";

    [Fact]
    public void ACommandStep_IsParsedWithItsId_InOrderWithTheOtherSteps()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "afterLoad": [
              { "step": "command", "id": "view.toggleOutline" },
              { "step": "waitElement", "id": "OutlinePanel" },
              { "step": "command", "id": "app.quickOpen" }
            ]
            """)).Shots);

        Assert.True(shot.NeedsOwnProcess);
        Assert.Equal([typeof(CommandStep), typeof(WaitElementStep), typeof(CommandStep)], shot.AfterLoad.Select(s => s.GetType()));
        Assert.Equal("view.toggleOutline", ((CommandStep)shot.AfterLoad[0]).CommandId);
        Assert.Equal("command app.quickOpen", shot.AfterLoad[2].Describe());
        Assert.Equal(3, shot.AfterLoad[2].Number);
    }

    [Theory]
    [InlineData("""{ "step": "command" }""", "needs 'id'")]
    [InlineData("""{ "step": "command", "id": "" }""", "needs 'id'")]
    [InlineData("""{ "step": "command", "id": "view toggle" }""", "needs 'id'")]
    [InlineData("""{ "step": "command", "id": "1view" }""", "needs 'id'")]
    [InlineData("""{ "step": "command", "id": "view/toggleOutline" }""", "needs 'id'")]
    [InlineData("""{ "step": "command", "name": "Toggle Outline" }""", "'name' is not used by this step")]
    [InlineData("""{ "step": "command", "id": "view.toggleOutline", "timeoutSeconds": 5 }""", "'timeoutSeconds' is not used by this step")]
    [InlineData("""{ "step": "command", "id": "view.toggleOutline", "text": "x" }""", "'text' is not used by this step")]
    public void ABadCommandStep_IsRejectedWithAMessageNamingTheStep(string step, string expected)
    {
        string message = Fails(Shot($$"""  "afterLoad": [ {{step}} ] """));

        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.Contains("shot 's'", message, StringComparison.Ordinal);
    }

    [Fact]
    public void CaptureWindow_IsKeptOnTheShot_AndNeedsTheStepsThatOpenIt()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "captureWindow": "QuickOpen",
            "afterLoad": [ { "step": "command", "id": "app.quickOpen" } ]
            """)).Shots);

        Assert.Equal("QuickOpen", shot.CaptureWindow);
        Assert.Null(Assert.Single(Parse(Shot("\"viewMode\": \"raw\"")).Shots).CaptureWindow);
    }

    [Theory]
    [InlineData("\"captureWindow\": \"QuickOpen\"", "captureWindow needs afterLoad steps")]
    [InlineData("\"captureWindow\": \"Quick Open\", \"afterLoad\": [ { \"step\": \"command\", \"id\": \"app.quickOpen\" } ]", "not an AutomationId")]
    [InlineData("\"captureWindow\": \"\", \"afterLoad\": [ { \"step\": \"command\", \"id\": \"app.quickOpen\" } ]", "not an AutomationId")]
    public void ABadCaptureWindow_IsRejected(string extra, string expected)
    {
        Assert.Contains(expected, Fails(Shot(extra)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheCommittedM5Manifest_UsesCommandStepsAndOwnedWindowCaptures_AndItsFixturesExist()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m5.snap.json"));

        SnapShot outline = parsed.Shots.Single(s => s.Name == "outline-markdown");
        Assert.Contains(outline.AfterLoad, s => s is CommandStep { CommandId: "view.toggleOutline" });
        SnapShot quickOpen = parsed.Shots.Single(s => s.Name == "quick-open");
        Assert.Equal("QuickOpen", quickOpen.CaptureWindow);
        Assert.Contains(quickOpen.AfterLoad, s => s is CommandStep { CommandId: "app.quickOpen" });
        Assert.All(parsed.Shots, s =>
        {
            Assert.Equal([Folio.Core.Ipc.AutomationTheme.Light, Folio.Core.Ipc.AutomationTheme.Dark], s.Themes);
            Assert.All(s.Inputs.Concat(s.SupportFiles), i => Assert.True(File.Exists(i.SourcePath), i.SourcePath));
        });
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

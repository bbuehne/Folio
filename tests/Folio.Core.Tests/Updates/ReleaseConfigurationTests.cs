using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Folio.Core.Tests.Documents;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>
/// ADR 0700, 0705: the packaging script, the release workflow and the app agree on pack id, channel and feed, the Velopack
/// library and the vpk tool have the same pinned version, and publishing can only start by hand.
/// </summary>
public sealed class ReleaseConfigurationTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([TestFiles.RepoRoot, .. parts]));

    [Fact]
    public void The_packaging_script_packs_the_id_and_channel_the_app_updates_from()
    {
        string script = Read("tools", "packaging", "Pack-Folio.ps1");

        Assert.Equal(UpdateFeed.PackId, ScriptValue(script, "PackId"));
        Assert.Equal(UpdateFeed.StableChannel, ScriptValue(script, "Channel"));
        Assert.Equal("Folio.exe", ScriptValue(script, "MainExe"));
        Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_release_workflow_uploads_to_the_feed_the_app_reads()
    {
        string workflow = Read(".github", "workflows", "release.yml");

        Assert.Contains("FOLIO_REPO_URL: " + UpdateFeed.DefaultRepositoryUrl + "\n", workflow.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("FOLIO_CHANNEL: " + UpdateFeed.StableChannel + "\n", workflow.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_release_workflow_runs_only_on_a_manual_trigger_and_uploads_a_draft()
    {
        string workflow = Read(".github", "workflows", "release.yml").ReplaceLineEndings("\n");
        string on = Regex.Match(workflow, @"^on:\n((?:  .*\n|\n)+)", RegexOptions.Multiline).Groups[1].Value;

        // The trigger names are the keys indented by exactly two spaces under "on:"; the only one allowed is a manual run.
        string[] triggers = [.. Regex.Matches(on, @"^  ([A-Za-z_]+):", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        Assert.Equal(["workflow_dispatch"], triggers);
        Assert.DoesNotContain("tags:", on, StringComparison.Ordinal);

        // vpk upload without --publish creates a draft (comment lines may mention the flag; commands may not).
        string commands = string.Join('\n', workflow.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
        Assert.Contains("'upload', 'github'", commands, StringComparison.Ordinal);
        Assert.DoesNotContain("--publish", commands, StringComparison.Ordinal);
        Assert.DoesNotContain("VPK_PUBLISH", commands, StringComparison.Ordinal);
    }

    [Fact]
    public void The_delta_is_built_from_the_latest_published_release_never_from_a_draft()
    {
        string workflow = Read(".github", "workflows", "release.yml");
        string script = Read("tools", "packaging", "Get-PreviousRelease.ps1");

        // vpk's own download sees drafts with the workflow's token (folio-9qg).
        Assert.DoesNotContain("download github", workflow, StringComparison.Ordinal);
        Assert.Contains("./tools/packaging/Get-PreviousRelease.ps1", workflow, StringComparison.Ordinal);
        Assert.Contains("Where-Object isLatest", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_version_is_checked_against_the_changelog_before_anything_is_built()
    {
        string workflow = Read(".github", "workflows", "release.yml");

        int check = workflow.IndexOf("'tools/release/next-version.mjs', '--previous', $previous, '--check', $env:VERSION", StringComparison.Ordinal);
        int build = workflow.IndexOf("dotnet build Folio.slnx", StringComparison.Ordinal);
        Assert.True(check > 0, "the release workflow no longer checks the version (folio-dum)");
        Assert.True(check < build, "the check must come before the build");
    }

    [Fact]
    public void Continuous_integration_never_uploads_a_release()
    {
        string ci = Read(".github", "workflows", "ci.yml");

        Assert.DoesNotContain("upload github", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("contents: write", ci, StringComparison.Ordinal);
    }

    [Fact]
    public void The_package_has_Folio_s_icon_and_splash_and_the_app_ships_its_file_type_icons()
    {
        string script = Read("tools", "packaging", "Pack-Folio.ps1");
        Assert.Contains("'--icon', (Join-Path $RepoRoot 'src\\Folio.App.Wpf\\Assets\\Folio.ico')", script, StringComparison.Ordinal);
        Assert.Contains("'--splashImage', (Join-Path $RepoRoot 'assets\\brand\\installer-splash.png')", script, StringComparison.Ordinal);
        Assert.Contains("'Assets\\Markdown.ico', 'Assets\\Html.ico', 'Assets\\Latex.ico', 'Assets\\Text.ico'", script, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(TestFiles.RepoRoot, "src", "Folio.App.Wpf", "Assets", "Folio.ico")));
        Assert.True(File.Exists(Path.Combine(TestFiles.RepoRoot, "assets", "brand", "installer-splash.png")));

        XDocument project = XDocument.Parse(Read("src", "Folio.App.Wpf", "Folio.App.Wpf.csproj"));
        Assert.Equal(@"Assets\Folio.ico", project.Descendants("ApplicationIcon").Single().Value);
        Assert.Contains(project.Descendants("None"), n =>
            (string?)n.Attribute("Include") == @"Assets\Markdown.ico;Assets\Html.ico;Assets\Latex.ico;Assets\Text.ico"
            && (string?)n.Attribute("CopyToPublishDirectory") == "PreserveNewest");
    }

    [Fact]
    public void The_app_and_the_launcher_ship_a_dotnet_runtime_with_the_Brotli_fix()
    {
        // GHSA-p3jp-9v83-76w9 (fixed in .NET 10.0.14): the SDK's bundled 10.0.10 runtime must not be packed (folio-4x5.10).
        string script = Read("tools", "packaging", "Pack-Folio.ps1");
        Version pinned = Version.Parse(ScriptValue(script, "RuntimeVersion"));
        Assert.True(pinned >= new Version(10, 0, 14), $"Pack-Folio.ps1 pins .NET {pinned}");

        string[] publishes = script.Split('\n').Where(l => l.TrimStart().StartsWith("dotnet publish ", StringComparison.Ordinal)).ToArray(); // commands, not the help text
        Assert.Equal(4, publishes.Length); // the app, the launcher, Folio-Setup.exe and the Explorer preview handler (ADR 0736)
        Assert.All(publishes, l => Assert.Contains("-p:RuntimeFrameworkVersion=$RuntimeVersion", l, StringComparison.Ordinal));
        Assert.Contains("runtimepack.*", script, StringComparison.Ordinal); // the shipped runtime packs are checked after publishing
    }

    [Fact]
    public void The_release_offers_Folio_Setup_exe_with_Velopack_s_Setup_inside_instead_of_Velopack_s_Setup()
    {
        // Owner decision q15, ADR 0732: users download Folio-Setup.exe, which asks before Velopack's Setup runs.
        string script = Read("tools", "packaging", "Pack-Folio.ps1");
        Assert.Equal("Folio-Setup.exe", ScriptValue(script, "BootstrapperName"));
        Assert.Contains("$VelopackSetupName = \"$PackId-$Channel-Setup.exe\"", script, StringComparison.Ordinal);

        // Velopack's Setup is embedded and moved out of the release folder; the bootstrapper takes its place in the asset list.
        Assert.Contains("-p:FolioPublishSetup=true `", script, StringComparison.Ordinal);
        Assert.Contains("\"-p:FolioSetupPayload=$embeddedSetup\"", script, StringComparison.Ordinal);
        Assert.Contains("Move-Item -LiteralPath $velopackSetup -Destination $embeddedSetup", script, StringComparison.Ordinal);
        Assert.Contains("$installers[0].RelativeFileName = $BootstrapperName", script, StringComparison.Ordinal);
        Assert.Contains("must not be in the release folder", script, StringComparison.Ordinal);

        // The shipped exe is checked without showing anything, and signed like the rest when signing is configured.
        Assert.Contains("-ArgumentList '--dry-run'", script, StringComparison.Ordinal);
        Assert.Contains("Invoke-SignFile $bootstrapper", script, StringComparison.Ordinal);

        // The payload property is the one the project embeds.
        string project = Read("src", "Folio.Setup", "Folio.Setup.csproj");
        Assert.Contains("<EmbeddedResource Include=\"$(FolioSetupPayload)\"", project, StringComparison.Ordinal);
        Assert.Contains("<PublishAot Condition=\"'$(FolioPublishSetup)' == 'true'\">true</PublishAot>", project, StringComparison.Ordinal);
        Assert.Contains("requestedExecutionLevel level=\"asInvoker\"", Read("src", "Folio.Setup", "app.manifest"), StringComparison.Ordinal);

        // The release workflow refuses to upload a draft that would offer Velopack's Setup directly.
        string workflow = Read(".github", "workflows", "release.yml");
        Assert.Contains("Check that the release offers Folio-Setup.exe", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_Velopack_library_and_the_vpk_tool_are_pinned_to_the_same_exact_version()
    {
        XDocument props = XDocument.Parse(Read("Directory.Packages.props"));
        string library = props.Descendants("PackageVersion").Single(e => (string?)e.Attribute("Include") == "Velopack").Attribute("Version")!.Value;

        using JsonDocument tools = JsonDocument.Parse(Read("dotnet-tools.json"));
        string tool = tools.RootElement.GetProperty("tools").GetProperty("vpk").GetProperty("version").GetString()!;

        Assert.Matches(@"^\d+\.\d+\.\d+$", library); // exact, no range or prerelease
        Assert.Equal(library, tool);
    }

    private static string ScriptValue(string script, string name)
    {
        Match match = Regex.Match(script, @"^\$" + name + @"\s*=\s*'([^']*)'", RegexOptions.Multiline);
        Assert.True(match.Success, $"${name} = '...' not found in Pack-Folio.ps1");
        return match.Groups[1].Value;
    }
}

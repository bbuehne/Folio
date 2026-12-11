using Folio.Core.Integration;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Integration;

/// <summary>When the first-run Welcome is shown (ADR 0731).</summary>
public sealed class FirstRunWelcomeTests
{
    private const string Root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";

    private static WelcomeInstallInfo? Decide(
        bool firstRun = true,
        string? installRoot = Root,
        bool overridden = false,
        bool automation = false,
        bool background = false,
        string? testRoot = null) =>
        FirstRunWelcome.Decide(firstRun, installRoot, overridden, automation, background, testRoot, UpdateFeed.Default);

    [Fact]
    public void A_real_first_run_describes_the_install()
    {
        WelcomeInstallInfo info = Assert.IsType<WelcomeInstallInfo>(Decide());

        Assert.Equal(Root, info.InstallRoot);
        Assert.Equal(Root + @"\current\bin", info.CommandFolder);
        Assert.Equal("Folio", info.StartMenuShortcut);
        Assert.Equal(new Uri("https://github.com/bbuehne/Folio/releases"), info.UpdateSource);
        Assert.False(info.Simulated);
    }

    [Theory]
    [InlineData(false, true, false, false, false)] // not Velopack's first run: every later start
    [InlineData(true, false, false, false, false)] // not installed (dev build)
    [InlineData(true, true, true, false, false)] // --data-dir / FOLIO_DATA_DIR
    [InlineData(true, true, false, true, false)] // --automation
    [InlineData(true, true, false, false, true)] // a --wait background primary
    public void It_is_not_shown_otherwise(bool firstRun, bool installed, bool overridden, bool automation, bool background)
    {
        Assert.Null(Decide(firstRun, installed ? Root : null, overridden, automation, background));
    }

    [Fact]
    public void The_test_hook_needs_an_overridden_data_folder_and_an_absolute_path()
    {
        const string fake = @"C:\Users\Ada\AppData\Local\FolioApp";
        Assert.Null(Decide(firstRun: false, installRoot: null, overridden: false, testRoot: fake)); // a real profile ignores it
        Assert.Null(Decide(firstRun: false, installRoot: null, overridden: true, testRoot: @"relative\FolioApp"));
        Assert.Null(Decide(firstRun: false, installRoot: null, overridden: true, testRoot: " "));
        Assert.Null(Decide(firstRun: false, installRoot: null, overridden: true, background: true, testRoot: fake));

        WelcomeInstallInfo info = Assert.IsType<WelcomeInstallInfo>(Decide(firstRun: false, installRoot: null, overridden: true, automation: true, testRoot: fake));
        Assert.True(info.Simulated);
        Assert.Equal(fake, info.InstallRoot);
    }

    [Fact]
    public void An_overridden_data_folder_never_shows_the_real_first_run()
    {
        Assert.Null(Decide(overridden: true, testRoot: null));
    }
}

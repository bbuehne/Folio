using Folio.Core.Integration;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Integration;

/// <summary>What the first-run notice describes and when it shows (ADR 0731 and its 2026-12-20 amendment).</summary>
public sealed class FirstRunWelcomeTests
{
    private const string Root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";
    private const string Fake = @"C:\Users\Ada\AppData\Local\FolioApp";

    private static WelcomeInstallInfo? Describe(string? installRoot = Root, bool overridden = false, bool automation = false, string? testRoot = null) =>
        FirstRunWelcome.Describe(installRoot, overridden, automation, testRoot, UpdateFeed.Default);

    [Fact]
    public void An_installed_copy_describes_its_install()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        WelcomeInstallInfo info = Assert.IsType<WelcomeInstallInfo>(Describe());

        Assert.Equal(Root, info.InstallRoot);
        Assert.Equal(Root + @"\current\bin", info.CommandFolder);
        Assert.Equal("Folio", info.StartMenuShortcut);
        Assert.Equal(new Uri("https://github.com/bbuehne/Folio/releases"), info.UpdateSource);
        Assert.False(info.Simulated);
    }

    [Theory]
    [InlineData(false, false, false)] // not installed (dev build)
    [InlineData(true, true, false)] // --data-dir / FOLIO_DATA_DIR
    [InlineData(true, false, true)] // --automation
    public void Other_copies_have_nothing_to_describe(bool installed, bool overridden, bool automation)
    {
        Assert.Null(Describe(installed ? Root : null, overridden, automation));
    }

    [Fact]
    public void The_simulated_install_needs_an_overridden_data_folder_and_an_absolute_path()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        Assert.Null(Describe(installRoot: null, overridden: false, testRoot: Fake)); // a real profile ignores the hook
        Assert.Null(Describe(installRoot: null, overridden: true, testRoot: @"relative\FolioApp"));
        Assert.Null(Describe(installRoot: null, overridden: true, testRoot: " "));
        Assert.Null(Describe(installRoot: Root, overridden: true, testRoot: null)); // even an installed copy run with --data-dir

        WelcomeInstallInfo info = Assert.IsType<WelcomeInstallInfo>(Describe(installRoot: null, overridden: true, automation: true, testRoot: Fake));
        Assert.True(info.Simulated);
        Assert.Equal(Fake, info.InstallRoot);
    }

    [Fact]
    public void It_opens_by_itself_only_on_Velopack_s_first_run_of_a_real_install()
    {
        WelcomeInstallInfo real = Describe()!;
        Assert.True(FirstRunWelcome.ShowAtStart(real, velopackFirstRun: true, testFirstRun: null, backgroundPrimary: false));
        Assert.False(FirstRunWelcome.ShowAtStart(real, velopackFirstRun: false, testFirstRun: null, backgroundPrimary: false)); // every later start
        Assert.False(FirstRunWelcome.ShowAtStart(real, velopackFirstRun: false, testFirstRun: "1", backgroundPrimary: false)); // the hook cannot fake a real one
        Assert.False(FirstRunWelcome.ShowAtStart(real, velopackFirstRun: true, testFirstRun: null, backgroundPrimary: true)); // --wait background primary
        Assert.False(FirstRunWelcome.ShowAtStart(null, velopackFirstRun: true, testFirstRun: "1", backgroundPrimary: false)); // nothing to describe
    }

    [Fact]
    public void A_simulated_install_opens_it_only_with_the_first_run_hook()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        WelcomeInstallInfo simulated = Describe(installRoot: null, overridden: true, testRoot: Fake)!;
        Assert.True(FirstRunWelcome.ShowAtStart(simulated, velopackFirstRun: false, testFirstRun: "1", backgroundPrimary: false));
        Assert.False(FirstRunWelcome.ShowAtStart(simulated, velopackFirstRun: false, testFirstRun: null, backgroundPrimary: false));
        Assert.False(FirstRunWelcome.ShowAtStart(simulated, velopackFirstRun: false, testFirstRun: "true", backgroundPrimary: false));
        Assert.False(FirstRunWelcome.ShowAtStart(simulated, velopackFirstRun: true, testFirstRun: null, backgroundPrimary: false));
    }
}

using Folio.Core.Updates;

namespace Folio.Core.Integration;

/// <summary>What the first-run notice tells the user was installed, and where (ADR 0731 and its 2026-12-20 amendment).</summary>
/// <param name="InstallRoot">The install folder, e.g. <c>%LOCALAPPDATA%\FolioApp</c>.</param>
/// <param name="CommandFolder"><c>&lt;root&gt;\current\bin</c>: what "Add folio to my PATH" (Settings > Windows integration) adds.</param>
/// <param name="StartMenuShortcut">The Start menu entry Setup created.</param>
/// <param name="UpdateSource">Where updates come from (the GitHub Releases page of the feed).</param>
/// <param name="Simulated">True for the test hook's simulated install (<see cref="FirstRunWelcome.TestInstallRootVariable"/>), not a real one.</param>
public sealed record WelcomeInstallInfo(string InstallRoot, string CommandFolder, string StartMenuShortcut, Uri UpdateSource, bool Simulated);

/// <summary>
/// The first run's rules (ADR 0731; since the 2026-12-20 amendment a notice under the menu and Getting Started in a tab, not a
/// Welcome window). What it describes (<see cref="Describe"/>): an installed copy that follows its settings
/// (<see cref="ShellIntegrationPolicy.FollowsSettings"/>: no <c>--data-dir</c>, no <c>--automation</c>), or, only with an
/// overridden data directory, a simulated install named by <see cref="TestInstallRootVariable"/>; otherwise nothing. When it
/// shows (<see cref="ShowAtStart"/>): once per install, on the start Velopack marks as the first run after Setup
/// (<c>VelopackApp.OnFirstRun</c>), or with <see cref="TestFirstRunVariable"/> for a simulated install; never in a background
/// primary.
/// </summary>
public static class FirstRunWelcome
{
    /// <summary>
    /// Test hook: a simulated install in the folder this variable names (absolute path), for the first-run notice's text.
    /// Honoured only when the data directory is overridden; the registry is never touched in that mode
    /// (<see cref="ShellIntegrationPolicy"/>).
    /// </summary>
    public const string TestInstallRootVariable = "FOLIO_TEST_INSTALL_ROOT";

    /// <summary>Test hook: with <see cref="TestInstallRootVariable"/>, value <c>1</c> shows the first-run notice and Getting Started at start as on a first run.</summary>
    public const string TestFirstRunVariable = "FOLIO_TEST_FIRST_RUN";

    /// <summary>The Start menu shortcut Setup creates (<c>--packTitle Folio</c>, <c>--shortcuts StartMenuRoot</c>).</summary>
    public const string StartMenuShortcutName = "Folio";

    /// <summary>The install the first-run notice describes, or null when this copy has none to describe (dev and test builds).</summary>
    /// <param name="installRoot">The detected install root, or null.</param>
    /// <param name="testInstallRoot">The value of <see cref="TestInstallRootVariable"/>.</param>
    public static WelcomeInstallInfo? Describe(
        string? installRoot,
        bool dataDirectoryOverridden,
        bool automationMode,
        string? testInstallRoot,
        UpdateFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        if (dataDirectoryOverridden)
        {
            return !string.IsNullOrWhiteSpace(testInstallRoot) && Path.IsPathFullyQualified(testInstallRoot)
                ? Create(testInstallRoot, feed, simulated: true)
                : null;
        }

        return ShellIntegrationPolicy.FollowsSettings(installRoot, dataDirectoryOverridden, automationMode)
            ? Create(installRoot!, feed, simulated: false)
            : null;
    }

    /// <summary>True when this start shows the first-run notice and Getting Started.</summary>
    /// <param name="install">What <see cref="Describe"/> returned.</param>
    /// <param name="velopackFirstRun">Velopack's OnFirstRun hook fired in this process.</param>
    /// <param name="testFirstRun">The value of <see cref="TestFirstRunVariable"/>.</param>
    public static bool ShowAtStart(WelcomeInstallInfo? install, bool velopackFirstRun, string? testFirstRun, bool backgroundPrimary) =>
        install is not null && !backgroundPrimary && (install.Simulated ? testFirstRun == "1" : velopackFirstRun);

    private static WelcomeInstallInfo Create(string root, UpdateFeed feed, bool simulated) => new(
        Path.GetFullPath(root),
        InstallLayout.CommandFolderPath(root),
        StartMenuShortcutName,
        new Uri(feed.RepositoryUrl.AbsoluteUri.TrimEnd('/') + "/releases"),
        simulated);
}

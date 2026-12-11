using Folio.Core.Updates;

namespace Folio.Core.Integration;

/// <summary>What the first-run Welcome tells the user was installed, and where (ADR 0731).</summary>
/// <param name="InstallRoot">The install folder, e.g. <c>%LOCALAPPDATA%\FolioApp</c>.</param>
/// <param name="CommandFolder"><c>&lt;root&gt;\current\bin</c>: what "Add the folio command to my PATH" adds.</param>
/// <param name="StartMenuShortcut">The Start menu entry Setup created.</param>
/// <param name="UpdateSource">Where updates come from (the GitHub Releases page of the feed).</param>
/// <param name="Simulated">True when shown by the test hook (<see cref="FirstRunWelcome.TestEnvironmentVariable"/>), not a real install.</param>
public sealed record WelcomeInstallInfo(string InstallRoot, string CommandFolder, string StartMenuShortcut, Uri UpdateSource, bool Simulated);

/// <summary>
/// When Folio shows the first-run Welcome (ADR 0731): once per install, on the start Velopack marks as the first run after
/// Setup (<c>VelopackApp.OnFirstRun</c>), only in an installed copy that follows its settings (no <c>--data-dir</c>, no
/// <c>--automation</c>: <see cref="ShellIntegrationPolicy.FollowsSettings"/>) and never in a background primary. Tests and
/// Folio.Snap show it with <see cref="TestEnvironmentVariable"/>, honoured only with an overridden data directory.
/// </summary>
public static class FirstRunWelcome
{
    /// <summary>
    /// Test hook: shows the Welcome as on a first run, describing a simulated install in the folder this variable names
    /// (absolute path). Honoured only when the data directory is overridden; the registry is never touched in that mode
    /// (<see cref="ShellIntegrationPolicy"/>), so Done only writes the test's settings.json.
    /// </summary>
    public const string TestEnvironmentVariable = "FOLIO_TEST_FIRST_RUN";

    /// <summary>The Start menu shortcut Setup creates (<c>--packTitle Folio</c>, <c>--shortcuts StartMenuRoot</c>).</summary>
    public const string StartMenuShortcutName = "Folio";

    /// <summary>The Welcome to show on this start, or null.</summary>
    /// <param name="velopackFirstRun">Velopack's OnFirstRun hook fired in this process.</param>
    /// <param name="installRoot">The detected install root, or null (dev and test builds).</param>
    /// <param name="testInstallRoot">The value of <see cref="TestEnvironmentVariable"/>.</param>
    public static WelcomeInstallInfo? Decide(
        bool velopackFirstRun,
        string? installRoot,
        bool dataDirectoryOverridden,
        bool automationMode,
        bool backgroundPrimary,
        string? testInstallRoot,
        UpdateFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        if (backgroundPrimary)
        {
            return null;
        }

        if (dataDirectoryOverridden)
        {
            return !string.IsNullOrWhiteSpace(testInstallRoot) && Path.IsPathFullyQualified(testInstallRoot)
                ? Describe(testInstallRoot, feed, simulated: true)
                : null;
        }

        return velopackFirstRun && ShellIntegrationPolicy.FollowsSettings(installRoot, dataDirectoryOverridden, automationMode)
            ? Describe(installRoot!, feed, simulated: false)
            : null;
    }

    private static WelcomeInstallInfo Describe(string root, UpdateFeed feed, bool simulated) => new(
        Path.GetFullPath(root),
        InstallLayout.CommandFolderPath(root),
        StartMenuShortcutName,
        new Uri(feed.RepositoryUrl.AbsoluteUri.TrimEnd('/') + "/releases"),
        simulated);
}

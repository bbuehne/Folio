namespace Folio.Core.Paths;

/// <summary>
/// The single place that knows where Folio keeps its data (ARCHITECTURE section 8, ADR 0026).
/// Settings live in the roaming root; state, hot-exit buffers, logs and caches in the local root.
/// <c>--data-dir</c> (highest precedence) or <c>FOLIO_DATA_DIR</c> redirects both roots to
/// <c>&lt;dir&gt;\roaming</c> and <c>&lt;dir&gt;\local</c> so tests never touch real user data.
/// This type only computes paths; it never creates directories or files.
/// </summary>
public sealed class AppPaths
{
    /// <summary>Environment variable that redirects all data for tests and tools.</summary>
    public const string DataDirEnvironmentVariable = "FOLIO_DATA_DIR";

    private const string AppFolderName = "Folio";

    private AppPaths(string roamingRoot, string localRoot, string? overrideRoot)
    {
        RoamingRoot = roamingRoot;
        LocalRoot = localRoot;
        OverrideRoot = overrideRoot;
    }

    /// <summary>Root for roaming data: <c>%APPDATA%\Folio</c> unless overridden.</summary>
    public string RoamingRoot { get; }

    /// <summary>Root for machine-local data: <c>%LOCALAPPDATA%\Folio</c> unless overridden.</summary>
    public string LocalRoot { get; }

    /// <summary>The override directory in effect, or null when the real user folders are used.</summary>
    public string? OverrideRoot { get; }

    /// <summary>True when <c>--data-dir</c> or <c>FOLIO_DATA_DIR</c> redirected the roots.</summary>
    public bool IsOverridden => OverrideRoot is not null;

    public string SettingsFile => Path.Combine(RoamingRoot, "settings.json");
    public string StylesDirectory => Path.Combine(RoamingRoot, "styles");
    public string StateDirectory => Path.Combine(LocalRoot, "State");
    public string SessionFile => Path.Combine(StateDirectory, "session.json");
    public string RecentFile => Path.Combine(StateDirectory, "recent.json");
    public string HotExitDirectory => Path.Combine(LocalRoot, "HotExit");
    public string LogsDirectory => Path.Combine(LocalRoot, "Logs");
    public string CrashDirectory => Path.Combine(LocalRoot, "Crash");
    public string CacheDirectory => Path.Combine(LocalRoot, "Cache");
    public string WebView2AppDataDirectory => Path.Combine(CacheDirectory, "WebView2", "App");
    public string WebView2UserContentDataDirectory => Path.Combine(CacheDirectory, "WebView2", "UserContent");
    public string TectonicDirectory => Path.Combine(CacheDirectory, "Tectonic");

    /// <summary>Window captures written by the automation channel (<c>--automation</c>, ADR 0110). Only ever
    /// used with an overridden data directory, so captures never land in a real user profile.</summary>
    public string AutomationCapturesDirectory => Path.Combine(LocalRoot, "Automation", "Captures");

    /// <summary>Resolves paths from the real process environment.</summary>
    /// <param name="cliDataDir">Value of <c>--data-dir</c>, or null when not given.</param>
    public static AppPaths FromEnvironment(string? cliDataDir) =>
        Resolve(cliDataDir, Environment.GetEnvironmentVariable, folder => Environment.GetFolderPath(folder));

    /// <summary>Resolves paths from explicit inputs (used directly by tests).</summary>
    /// <exception cref="ArgumentException">An override is not an absolute path.</exception>
    /// <exception cref="InvalidOperationException">A required Windows known folder is unavailable.</exception>
    public static AppPaths Resolve(
        string? cliDataDir,
        Func<string, string?> getEnvironmentVariable,
        Func<Environment.SpecialFolder, string> getFolderPath)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(getFolderPath);

        string? overrideRoot = FirstNonBlank(cliDataDir, getEnvironmentVariable(DataDirEnvironmentVariable));
        if (overrideRoot is not null)
        {
            if (!Path.IsPathFullyQualified(overrideRoot))
            {
                throw new ArgumentException(
                    $"The data directory override must be an absolute path, but was '{overrideRoot}'.",
                    nameof(cliDataDir));
            }

            string root = Path.GetFullPath(overrideRoot);
            return new AppPaths(Path.Combine(root, "roaming"), Path.Combine(root, "local"), root);
        }

        string roaming = RequireFolder(getFolderPath, Environment.SpecialFolder.ApplicationData);
        string local = RequireFolder(getFolderPath, Environment.SpecialFolder.LocalApplicationData);
        return new AppPaths(Path.Combine(roaming, AppFolderName), Path.Combine(local, AppFolderName), null);
    }

    private static string? FirstNonBlank(params string?[] values)
    {
        foreach (string? value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static string RequireFolder(Func<Environment.SpecialFolder, string> getFolderPath, Environment.SpecialFolder folder)
    {
        string path = getFolderPath(folder);
        if (string.IsNullOrEmpty(path))
        {
            throw new InvalidOperationException($"The Windows known folder {folder} is not available for this user.");
        }

        return path;
    }
}

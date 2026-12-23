namespace Folio.Core.Paths;

/// <summary>
/// The single place that knows where Folio keeps its data (ARCHITECTURE section 8, ADR 0026).
/// Settings live in the roaming root; state, hot-exit buffers, logs and caches in the local root.
/// <c>--data-dir</c> (highest precedence) or <c>FOLIO_DATA_DIR</c> redirects both roots to
/// <c>&lt;dir&gt;\roaming</c> and <c>&lt;dir&gt;\local</c> so tests never touch real user data. The Low-integrity root
/// (<see cref="LowIntegrityRoot"/>, the Explorer preview handler's writable state) moves to <c>&lt;dir&gt;\locallow</c>.
/// This type only computes paths; it never creates directories or files.
/// <para>On macOS both roots are <c>~/Library/Application Support/Folio</c>, logs go to <c>~/Library/Logs/Folio</c> and caches
/// to <c>~/Library/Caches/Folio</c> (folio-kgc.10, ADR 0026). An override has the same layout on every platform.</para>
/// </summary>
public sealed class AppPaths
{
    /// <summary>Environment variable that redirects all data for tests and tools.</summary>
    public const string DataDirEnvironmentVariable = "FOLIO_DATA_DIR";

    private const string AppFolderName = "Folio";

    private AppPaths(string roamingRoot, string localRoot, string lowIntegrityRoot, string? overrideRoot, string? logs = null, string? cache = null)
    {
        RoamingRoot = roamingRoot;
        LocalRoot = localRoot;
        LowIntegrityRoot = lowIntegrityRoot;
        OverrideRoot = overrideRoot;
        LogsDirectory = logs ?? Path.Combine(localRoot, "Logs");
        CacheDirectory = cache ?? Path.Combine(localRoot, "Cache");
        // macOS may empty its cache folder to free space, also while Folio runs, and these originals cannot be made again.
        ReplaceInFilesUndoDirectory = Path.Combine(cache is null ? CacheDirectory : localRoot, "ReplaceInFiles");
    }

    /// <summary>Root for roaming data: <c>%APPDATA%\Folio</c> unless overridden.</summary>
    public string RoamingRoot { get; }

    /// <summary>Root for machine-local data: <c>%LOCALAPPDATA%\Folio</c> unless overridden.</summary>
    public string LocalRoot { get; }

    /// <summary>
    /// Root for state written by Folio processes that run at Low integrity: <c>%USERPROFILE%\AppData\LocalLow\Folio</c>
    /// (FOLDERID_LocalAppDataLow) unless overridden (<c>&lt;dir&gt;\locallow</c>). Only the Explorer preview handler writes
    /// here: COM starts it with the token of Explorer's Low-integrity preview host, and a Low process cannot write
    /// <see cref="LocalRoot"/> (folio-4x5.18, ADR 0736). It reads <see cref="SettingsFile"/> from the normal root.
    /// </summary>
    public string LowIntegrityRoot { get; }

    /// <summary>The Explorer preview handler's own folder (logs and WebView2 user data); removed on uninstall and when the handler is turned off.</summary>
    public string PreviewHandlerDirectory => Path.Combine(LowIntegrityRoot, "PreviewHandler");

    /// <summary>Where the Explorer preview handler writes <c>preview-handler-*.log</c>.</summary>
    public string PreviewHandlerLogsDirectory => Path.Combine(PreviewHandlerDirectory, "Logs");

    /// <summary>The Explorer preview handler's WebView2 user data folder (its own, never the app's).</summary>
    public string PreviewHandlerWebView2Directory => Path.Combine(PreviewHandlerDirectory, "WebView2");

    /// <summary>The override directory in effect, or null when the real user folders are used.</summary>
    public string? OverrideRoot { get; }

    /// <summary>True when <c>--data-dir</c> or <c>FOLIO_DATA_DIR</c> redirected the roots.</summary>
    public bool IsOverridden => OverrideRoot is not null;

    public string SettingsFile => Path.Combine(RoamingRoot, "settings.json");
    public string StylesDirectory => Path.Combine(RoamingRoot, "styles");
    public string StateDirectory => Path.Combine(LocalRoot, "State");
    public string SessionFile => Path.Combine(StateDirectory, "session.json");
    public string WindowPlacementsFile => Path.Combine(StateDirectory, "window-placements.json");
    public string RecentFile => Path.Combine(StateDirectory, "recent.json");

    /// <summary>Folder and project tab color rules (folio-7s4, ADR 0823).</summary>
    public string TabColorsFile => Path.Combine(StateDirectory, "tab-colors.json");

    /// <summary>The answers the person gave in the Inbox, kept 30 days (ADR 0844, owner answer q7). Folio's own file.</summary>
    public string InboxHistoryFile => Path.Combine(StateDirectory, "inbox-history.json");

    /// <summary>The version of the Folio that last started, for the one-time "What's new" (ADR 0822).</summary>
    public string LastRunVersionFile => Path.Combine(StateDirectory, "last-run-version.txt");

    /// <summary>Where the release notes Folio shows in a read-only tab are written (ADR 0822); Folio's own files, never a user's.</summary>
    public string ReleaseNotesDirectory => Path.Combine(CacheDirectory, "ReleaseNotes");

    /// <summary>
    /// Where Folio copies the help documents that ship with it (User Guide, Getting Started; folio-tdo) before showing them in a
    /// read-only tab, so a tab never shows the shipped copy itself. Folio's own files, never a user's.
    /// </summary>
    public string HelpDirectory => Path.Combine(CacheDirectory, "Help");
    public string HotExitDirectory => Path.Combine(LocalRoot, "HotExit");

    /// <summary>Hot-exit buffers that could not be loaded at a restore, kept for a while because they hold unsaved text (ADR 0855).</summary>
    public string UnreadableBuffersDirectory => Path.Combine(HotExitDirectory, "Unreadable");

    /// <summary>
    /// Local history (ADR 0833): versions of documents, kept across updates and uninstall like settings. Not under
    /// <see cref="CacheDirectory"/>: history cannot be regenerated.
    /// </summary>
    public string HistoryDirectory => Path.Combine(LocalRoot, "History");

    /// <summary>
    /// Review comments (ADR 0869): the person's own text, one file for each commented document. Not under
    /// <see cref="CacheDirectory"/>: they cannot be regenerated.
    /// </summary>
    public string CommentsDirectory => Path.Combine(LocalRoot, "Comments");

    /// <summary>
    /// Versions another program wrote while Folio was saving the same file, when local history does not hold them (ADR 0853). Not under
    /// <see cref="CacheDirectory"/>: they cannot be regenerated.
    /// </summary>
    public string KeptVersionsDirectory => Path.Combine(LocalRoot, "KeptVersions");

    /// <summary>Copies of issue lists from Eponine (ADR 0882); deleted when that source is switched off.</summary>
    public string IssueListsDirectory => Path.Combine(LocalRoot, "IssueLists");

    /// <summary>Encrypted secrets (ADR 0882), where the platform keeps them in files.</summary>
    public string SecretsDirectory => Path.Combine(LocalRoot, "Secrets");
    public string LogsDirectory { get; }
    public string CrashDirectory => Path.Combine(LocalRoot, "Crash");

    /// <summary>What Folio can make or download again. Not inside <see cref="LocalRoot"/> on macOS.</summary>
    public string CacheDirectory { get; }
    public string WebView2AppDataDirectory => Path.Combine(CacheDirectory, "WebView2", "App");
    public string WebView2UserContentDataDirectory => Path.Combine(CacheDirectory, "WebView2", "UserContent");
    public string TectonicDirectory => Path.Combine(CacheDirectory, "Tectonic");

    /// <summary>Originals kept for Undo Replace in Files until Folio closes (ADR 0825).</summary>
    public string ReplaceInFilesUndoDirectory { get; }

    /// <summary>Window captures written by the automation channel (<c>--automation</c>, ADR 0110). Only ever
    /// used with an overridden data directory, so captures never land in a real user profile.</summary>
    public string AutomationCapturesDirectory => Path.Combine(LocalRoot, "Automation", "Captures");

    /// <summary>Resolves paths from the real process environment.</summary>
    /// <param name="cliDataDir">Value of <c>--data-dir</c>, or null when not given.</param>
    public static AppPaths FromEnvironment(string? cliDataDir) =>
        Resolve(cliDataDir, Environment.GetEnvironmentVariable, folder => Environment.GetFolderPath(folder), KnownFolders.LocalAppDataLow);

    /// <summary>
    /// The user's <c>Library</c> folder on macOS (the one in its container for a sandboxed app); null on other platforms.
    /// </summary>
    /// <remarks>
    /// It is found as the parent of the caches folder, because that is the only one of the folders needed here that .NET reports
    /// the same way in both kinds of Mac app: in a Mac Catalyst app the application data folders are in <c>Documents</c>.
    /// </remarks>
    internal static string? MacLibrary(Func<Environment.SpecialFolder, string> getFolderPath) => IsMac ? LibraryOf(getFolderPath) : null;

    // IsMacOS is false in a Mac Catalyst app.
    private static bool IsMac => OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst();

    private static string LibraryOf(Func<Environment.SpecialFolder, string> getFolderPath)
    {
        string caches = RequireFolder(getFolderPath, Environment.SpecialFolder.InternetCache);
        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(caches))
            ?? throw new InvalidOperationException($"The caches folder '{caches}' is not inside a Library folder.");
    }

    /// <summary>The macOS layout, below the user's <c>Library</c> folder.</summary>
    internal static AppPaths ForMacLibrary(string library)
    {
        string data = Path.Combine(library, "Application Support", AppFolderName);
        return new AppPaths(
            data,
            data,
            Path.Combine(data, "LocalLow"), // no integrity levels on macOS: never created, but the property must not lead outside Folio's folder
            null,
            Path.Combine(library, "Logs", AppFolderName),
            Path.Combine(library, "Caches", AppFolderName));
    }

    /// <summary>Resolves paths from explicit inputs (used directly by tests).</summary>
    /// <param name="cliDataDir">Value of <c>--data-dir</c>, or null.</param>
    /// <param name="getEnvironmentVariable">Reads an environment variable.</param>
    /// <param name="getFolderPath">Resolves a .NET special folder.</param>
    /// <param name="getLocalAppDataLow">
    /// Resolves FOLDERID_LocalAppDataLow (no <see cref="Environment.SpecialFolder"/> exists for it). Null, or a null or
    /// empty result, falls back to the <c>LocalLow</c> sibling of the local application data folder (its default place).
    /// </param>
    /// <exception cref="ArgumentException">An override is not an absolute path.</exception>
    /// <exception cref="InvalidOperationException">A required folder of the system is unavailable.</exception>
    public static AppPaths Resolve(
        string? cliDataDir,
        Func<string, string?> getEnvironmentVariable,
        Func<Environment.SpecialFolder, string> getFolderPath,
        Func<string?>? getLocalAppDataLow = null) =>
        Resolve(IsMac, cliDataDir, getEnvironmentVariable, getFolderPath, getLocalAppDataLow);

    /// <summary>As the public overload, with the macOS or the Windows layout whatever the platform (for tests).</summary>
    internal static AppPaths Resolve(
        bool mac,
        string? cliDataDir,
        Func<string, string?> getEnvironmentVariable,
        Func<Environment.SpecialFolder, string> getFolderPath,
        Func<string?>? getLocalAppDataLow = null)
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
            return new AppPaths(Path.Combine(root, "roaming"), Path.Combine(root, "local"), Path.Combine(root, "locallow"), root);
        }

        if (mac)
        {
            return ForMacLibrary(LibraryOf(getFolderPath));
        }

        string roaming = RequireFolder(getFolderPath, Environment.SpecialFolder.ApplicationData);
        string local = RequireFolder(getFolderPath, Environment.SpecialFolder.LocalApplicationData);
        string? low = getLocalAppDataLow?.Invoke();
        if (string.IsNullOrEmpty(low))
        {
            string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(local));
            low = parent is null ? local + "Low" : Path.Combine(parent, "LocalLow");
        }

        return new AppPaths(Path.Combine(roaming, AppFolderName), Path.Combine(local, AppFolderName), Path.Combine(low, AppFolderName), null);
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
            throw new InvalidOperationException($"The system folder {folder} is not available for this user.");
        }

        return path;
    }
}

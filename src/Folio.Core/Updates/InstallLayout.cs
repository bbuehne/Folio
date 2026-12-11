using Folio.Core.Paths;

namespace Folio.Core.Updates;

/// <summary>
/// The Velopack install layout as Folio sees it (ADR 0009, 0010, 0700): <c>&lt;root&gt;\Update.exe</c> next to
/// <c>&lt;root&gt;\current\Folio.exe</c>. Setup installs to <c>%LOCALAPPDATA%\FolioApp</c>; the portable zip unpacks the same
/// layout anywhere. Pure path logic, no Velopack dependency: the shell uses it to decide whether to touch Velopack at all,
/// so a dev or test build never initializes Velopack (which would write a log to <c>%LOCALAPPDATA%\velopack</c>).
/// </summary>
public static class InstallLayout
{
    /// <summary>The folder Velopack replaces on every update and runs the app from.</summary>
    public const string CurrentFolderName = "current";

    /// <summary>Velopack's updater in the install root.</summary>
    public const string UpdateExeName = "Update.exe";

    /// <summary>Prefix of the arguments Velopack passes to the app for its install, update and uninstall hooks.</summary>
    public const string HookArgumentPrefix = "--veloapp-";

    /// <summary>
    /// The install root when <paramref name="exePath"/> runs from a Velopack layout, otherwise null. A folder named
    /// <c>current</c> alone is not enough: the root must also hold <c>Update.exe</c>.
    /// </summary>
    public static string? Detect(string? exePath, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);
        if (string.IsNullOrEmpty(exePath) || !Path.IsPathFullyQualified(exePath))
        {
            return null;
        }

        string? exeDir = Path.GetDirectoryName(Path.GetFullPath(exePath));
        if (exeDir is null || !string.Equals(Path.GetFileName(exeDir), CurrentFolderName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? root = Path.GetDirectoryName(exeDir);
        return root is not null && fileExists(Path.Combine(root, UpdateExeName)) ? root : null;
    }

    /// <summary>
    /// True when <c>VelopackApp.Run()</c> must run at the start of Main: always for a hook invocation (whatever the layout,
    /// so install, update and uninstall hooks are never skipped, and <c>vpk pack</c>'s check of the exe works), and for any
    /// start from an install layout (Velopack's first-run and restarted handling). False for dev and test builds.
    /// </summary>
    public static bool ShouldRunVelopackStartup(IReadOnlyList<string> args, string? installRoot)
    {
        ArgumentNullException.ThrowIfNull(args);
        return installRoot is not null || args.Any(a => a.StartsWith(HookArgumentPrefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The app exe Velopack runs, inside <see cref="CurrentFolderName"/>.</summary>
    public const string MainExeName = "Folio.exe";

    /// <summary>The folder inside <c>current</c> that holds only the <c>folio</c> command and goes on the user's PATH (ADR 0722).</summary>
    public const string CommandFolderName = "bin";

    /// <summary>
    /// <c>&lt;root&gt;\current\Folio.exe</c>: what file associations start (ADR 0721). Velopack replaces <c>current</c> in place on
    /// every update, so this path stays the same across versions.
    /// </summary>
    public static string CurrentExePath(string installRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        return Path.Combine(Path.GetFullPath(installRoot), CurrentFolderName, MainExeName);
    }

    /// <summary>The Explorer preview pane handler, a COM local server beside <see cref="MainExeName"/> (ADR 0736).</summary>
    public const string PreviewHandlerExeName = "Folio.PreviewHandler.exe";

    /// <summary><c>&lt;root&gt;\current\Folio.PreviewHandler.exe</c>: what the preview handler's <c>LocalServer32</c> names (ADR 0706, 0736).</summary>
    public static string CurrentPreviewHandlerPath(string installRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        return Path.Combine(Path.GetFullPath(installRoot), CurrentFolderName, PreviewHandlerExeName);
    }

    /// <summary><c>&lt;root&gt;\current\bin</c>: the folder Folio adds to the user's PATH (ADR 0722).</summary>
    public static string CommandFolderPath(string installRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        return Path.Combine(Path.GetFullPath(installRoot), CurrentFolderName, CommandFolderName);
    }

    /// <summary>Where Setup.exe installs by default: <c>%LOCALAPPDATA%\FolioApp</c>.</summary>
    public static string DefaultInstallRoot(string localAppData)
    {
        ArgumentException.ThrowIfNullOrEmpty(localAppData);
        return Path.Combine(localAppData, UpdateFeed.PackId);
    }

    /// <summary>
    /// Folio data locations that lie inside (or are) <paramref name="installRoot"/>. Must be empty: Velopack deletes the
    /// whole install root on uninstall, so any data there (hot-exit buffers above all) would be lost (ADR 0010).
    /// </summary>
    public static IReadOnlyList<string> DataPathsInside(AppPaths paths, string installRoot)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrEmpty(installRoot);
        string[] data =
        [
            paths.RoamingRoot, paths.LocalRoot, paths.SettingsFile, paths.StateDirectory, paths.HotExitDirectory,
            paths.LogsDirectory, paths.CrashDirectory, paths.CacheDirectory, paths.LowIntegrityRoot,
        ];
        return [.. data.Where(p => IsSameOrInside(p, installRoot))];
    }

    /// <summary>True when <paramref name="path"/> equals <paramref name="root"/> or lies below it (case-insensitive, Windows rules).</summary>
    public static bool IsSameOrInside(string path, string root)
    {
        string p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return string.Equals(p, r, StringComparison.OrdinalIgnoreCase)
            || p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}

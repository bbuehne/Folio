using Folio.Core.Paths;

namespace Folio.Core.Updates;

/// <summary>What the uninstall hook did.</summary>
/// <param name="Deleted">True when the cache folder is gone (or never existed).</param>
/// <param name="Attempts">How many delete attempts were made.</param>
/// <param name="Error">The last error when <paramref name="Deleted"/> is false, else null.</param>
public sealed record UninstallCleanupResult(bool Deleted, int Attempts, string? Error);

/// <summary>
/// The work of Velopack's before-uninstall hook (ADR 0010): delete <c>%LOCALAPPDATA%\Folio\Cache</c> (WebView2 user data
/// folders and other regenerable caches) and nothing else. Settings, session, recent lists, hot-exit buffers, logs and crash
/// reports stay, so a reinstall picks up where the user left off; RELEASING.md tells users where they are.
/// Never throws: the hook has 30 seconds, no UI and cannot cancel the uninstall.
/// </summary>
public static class UninstallCleanup
{
    /// <summary>Default time budget, well inside Velopack's 30 s hook limit.</summary>
    public static TimeSpan DefaultBudget { get; } = TimeSpan.FromSeconds(10);

    /// <summary>Pause between attempts while a file in the cache is still locked.</summary>
    public static TimeSpan RetryDelay { get; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Deletes <see cref="AppPaths.CacheDirectory"/>, retrying while files are still locked (a WebView2 process that has not
    /// exited yet) until <paramref name="budget"/> is spent. Refuses (returns not deleted) when the cache folder is not inside
    /// the local data root, or when the local data root lies inside <paramref name="installRoot"/> (that would mean the data
    /// layout is broken and Velopack is about to delete it anyway; nothing extra is touched).
    /// </summary>
    public static UninstallCleanupResult DeleteCache(AppPaths paths, string? installRoot, TimeSpan budget, Action<TimeSpan>? sleep = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        sleep ??= Thread.Sleep;
        try
        {
            string cache = paths.CacheDirectory;
            if (!InstallLayout.IsSameOrInside(cache, paths.LocalRoot) || InstallLayout.IsSameOrInside(paths.LocalRoot, cache))
            {
                return new UninstallCleanupResult(false, 0, $"Refused: the cache folder '{cache}' is not below the local data folder.");
            }

            if (installRoot is not null && InstallLayout.IsSameOrInside(paths.LocalRoot, installRoot))
            {
                return new UninstallCleanupResult(false, 0, $"Refused: the local data folder lies inside the install folder '{installRoot}'.");
            }

            // Attempts are spaced RetryDelay apart; the budget bounds their number (deterministic, and the time spent deleting
            // adds little: an attempt that fails on a locked file fails fast).
            int maxAttempts = Math.Max(1, (int)(budget.Ticks / RetryDelay.Ticks));
            int attempts = 0;
            string? error = null;
            while (true)
            {
                attempts++;
                try
                {
                    if (Directory.Exists(cache))
                    {
                        ClearReadOnly(cache);
                        Directory.Delete(cache, recursive: true);
                    }

                    return new UninstallCleanupResult(true, attempts, null);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    error = ex.Message;
                }

                if (attempts >= maxAttempts)
                {
                    return new UninstallCleanupResult(false, attempts, error);
                }

                sleep(RetryDelay);
            }
        }
        catch (Exception ex)
        {
            // A hook must never throw (it would only end the hook process, but the log should say why).
            return new UninstallCleanupResult(false, 0, ex.Message);
        }
    }

    private static void ClearReadOnly(string directory)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            FileAttributes attributes = File.GetAttributes(file);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
        }
    }
}

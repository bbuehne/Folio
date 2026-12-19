namespace Folio.App.Wpf.Notifications;

/// <summary>
/// Whether this copy of Folio may show toasts (folio-ltg.10, owner decision q53): only an installed copy, whose Start menu shortcut
/// (made by Velopack's installer) carries the app id Windows needs. A portable copy (no shortcut), a development or test build (no
/// install), and any run with its own data folder (<c>--data-dir</c>, <c>FOLIO_DATA_DIR</c>: tests and automation) show none,
/// quietly; the badge, the taskbar overlay and the taskbar flash remain. Pure decision, no Windows calls.
/// </summary>
/// <param name="IsAvailable">True when a toast presenter is made.</param>
/// <param name="Reason">Why not, for the log; "installed" when available.</param>
internal sealed record ToastAvailability(bool IsAvailable, string Reason)
{
    /// <param name="installed">Velopack's startup ran for an install layout (its locator is set).</param>
    /// <param name="portable">The install is the portable zip (Velopack's <c>.portable</c> marker): it has no shortcut.</param>
    /// <param name="appUserModelId">The app id Velopack set for the process and put on the shortcut, or null.</param>
    /// <param name="dataDirectoryOverridden"><c>--data-dir</c> or <c>FOLIO_DATA_DIR</c> was given.</param>
    public static ToastAvailability Decide(bool installed, bool portable, string? appUserModelId, bool dataDirectoryOverridden)
    {
        if (dataDirectoryOverridden)
        {
            return new(false, "a separate data folder is in use (--data-dir or FOLIO_DATA_DIR)");
        }

        if (!installed)
        {
            return new(false, "not an installed copy");
        }

        if (portable)
        {
            return new(false, "a portable copy (no Start menu shortcut)");
        }

        if (string.IsNullOrWhiteSpace(appUserModelId))
        {
            return new(false, "the installer gave no app id");
        }

        return new(true, "installed");
    }
}

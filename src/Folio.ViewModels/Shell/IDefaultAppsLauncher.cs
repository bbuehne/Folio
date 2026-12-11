namespace Folio.ViewModels.Shell;

/// <summary>
/// Opens Windows' own Default apps page (ADR 0735), where the user confirms Folio as the default app. The real
/// implementation hands an <c>ms-settings:</c> URI to the shell; tests and test runs use a recording fake, so no test ever
/// opens Windows Settings.
/// </summary>
public interface IDefaultAppsLauncher
{
    /// <summary>Opens <paramref name="settingsPage"/>. Returns null on success, else why it could not be opened.</summary>
    string? Open(Uri settingsPage);
}

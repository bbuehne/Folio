namespace Folio.ViewModels.Welcome;

/// <summary>The shell's Welcome window (ADR 0731).</summary>
public interface IWelcomePresenter
{
    /// <summary>
    /// Shows <paramref name="model"/>'s window, or brings it forward when it is already open. The task completes when the
    /// window closes (by Done, Not now or the title bar).
    /// </summary>
    Task ShowAsync(WelcomeViewModel model);
}

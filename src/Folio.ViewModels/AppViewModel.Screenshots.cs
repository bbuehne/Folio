using Folio.Core.Ipc;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>The MCP <c>screenshot</c> tool's per-session question (ADR 0715 amendment, owner answer q55).</summary>
public sealed partial class AppViewModel
{
    private ScreenshotPermissionPromptViewModel? _screenshotPermission;

    /// <summary>MCP sessions that ask to see screenshots (ADR 0715 amendment), or null until <see cref="AttachScreenshotConsent"/>.
    /// The shell shows it as a bar in the most recently active window only.</summary>
    public ScreenshotPermissionPromptViewModel? ScreenshotPermission => _screenshotPermission;

    /// <summary>
    /// Attaches the display endpoint's screenshot consent: its waiting sessions are asked in a bar of the most recently active window.
    /// Call once at startup, before <see cref="AttachInbox"/> (whose badge then counts them too) and before the first window opens.
    /// </summary>
    /// <param name="consent">The display endpoint's screenshot consent.</param>
    /// <param name="attention">Flashes the taskbar button, without activation, when a session asks; null flashes nothing.</param>
    public void AttachScreenshotConsent(ScreenshotConsent consent, ITaskbarAttention? attention = null)
    {
        ArgumentNullException.ThrowIfNull(consent);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screenshotPermission is not null)
        {
            throw new InvalidOperationException("The screenshot consent is already attached.");
        }

        _screenshotPermission = new ScreenshotPermissionPromptViewModel(consent, _dispatcher, attention);
        OnPropertyChanged(nameof(ScreenshotPermission));
    }

    private void DisposeScreenshotConsent() => _screenshotPermission?.Dispose();
}

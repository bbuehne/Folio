using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The one link prompt of the app (ADR 0857), shared by every HTML view through <see cref="EditorHostContext.LinkConsent"/>: at most
/// one is open at a time, and "Always" is stored through <paramref name="rememberSite"/>. UI thread.
/// </summary>
/// <param name="prompt">Shows the question.</param>
/// <param name="rememberSite">Adds a site to <c>html.openLinksWithoutAsking</c>; false when it could not be saved.</param>
public sealed class ExternalLinkConsent(IExternalLinkPrompt prompt, Func<string, bool> rememberSite)
{
    private readonly IExternalLinkPrompt _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
    private readonly Func<string, bool> _rememberSite = rememberSite ?? throw new ArgumentNullException(nameof(rememberSite));

    /// <summary>True while a prompt is open anywhere in the app: every other link is dropped.</summary>
    public bool IsAsking { get; private set; }

    /// <summary>Asks. The caller has checked <see cref="IsAsking"/>.</summary>
    public async Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
    {
        if (IsAsking)
        {
            return ExternalLinkChoice.Cancel;
        }

        IsAsking = true;
        try
        {
            return await _prompt.AskAsync(request).ConfigureAwait(true);
        }
        finally
        {
            IsAsking = false;
        }
    }

    /// <summary>Stores <paramref name="site"/> as always opened; false when it could not be saved.</summary>
    public bool Remember(string site) => _rememberSite(site);
}

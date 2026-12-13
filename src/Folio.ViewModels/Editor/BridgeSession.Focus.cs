using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Focus;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Region cycling inside the editor page (folio-1nw, ADR 0821): Focus Next Region / Focus Previous Region ask the page which of
/// its regions are shown (<c>view.regions</c>) and tell it which one gets the keyboard (<c>view.focusRegion</c>). The page's
/// own F6 reaches the host as <c>command.invoke</c> (ADR 0123), like every function-key gesture.
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Asks the page which regions it shows and which one holds its focused element. Null when the page is not ready, answers
    /// late (the catalogue's 2 s timeout), refuses or closes meanwhile: the caller then works from the tab's view mode. Never
    /// throws for a page that is gone. Call on the UI thread.
    /// </summary>
    public async Task<PageRegionsAnswer?> GetPageRegionsAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
        {
            return null;
        }

        ViewRegionsResult result;
        try
        {
            result = await endpoint.RequestAsync(BridgeMessages.ViewRegions, new ViewRegionsPayload { DocId = DocId }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e)
        {
            _log.LogInformation("The editor of {Title} did not say which regions it shows: {Code} {Message}", _tab.Title, e.Code, e.Message);
            return null;
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            return null;
        }

        // The page is not trusted to send each region once or in order: Visible puts them in the fixed order.
        FocusRegion[] regions = [.. result.Regions.Select(FocusRegions.FromPage).Distinct()];
        return new PageRegionsAnswer(regions, result.Focused is { } focused ? FocusRegions.FromPage(focused) : null);
    }

    /// <summary>
    /// Tells the page to give <paramref name="region"/> the keyboard (<c>view.focusRegion</c>). The caller gives the page itself
    /// the system focus. False for a shell region or when no document is open in the page.
    /// </summary>
    public bool FocusPageRegion(FocusRegion region)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } || FocusRegions.ToPage(region) is not { } pageRegion)
        {
            return false;
        }

        Send(BridgeMessages.ViewFocusRegion, new ViewFocusRegionPayload { DocId = DocId, Region = pageRegion });
        return true;
    }

    /// <inheritdoc cref="GetPageRegionsAsync"/>
    Task<PageRegionsAnswer?> IEditorPageLink.GetPageRegionsAsync(CancellationToken cancellationToken) => GetPageRegionsAsync(cancellationToken);

    /// <inheritdoc cref="FocusPageRegion"/>
    bool IEditorPageLink.FocusPageRegion(FocusRegion region) => FocusPageRegion(region);
}

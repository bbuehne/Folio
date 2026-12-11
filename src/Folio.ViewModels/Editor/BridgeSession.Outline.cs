using Folio.Core.Bridge.Protocol;
using Folio.Core.Preview;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The outline's two bridge messages (folio-y2u.7, ADR 0533, 0534): the View > Outline command reaches the page as
/// <c>view.toggleOutline</c>, and an outline entry of an HTML document picked in the page arrives as <c>view.revealPreview</c>
/// and is handed to the tab, whose <see cref="HtmlPreviewSession"/> scrolls the isolated view. The page never talks to the
/// isolated view itself: it has no bridge (ADR 0400).
/// </summary>
public sealed partial class BridgeSession
{
    private void OnTabOutlineToggleRequested(object? sender, OutlineToggleEventArgs e)
    {
        if (_documentOpen)
        {
            Send(BridgeMessages.ViewToggleOutline, new ViewToggleOutlinePayload { DocId = DocId, Open = e.Open });
        }
    }

    /// <summary><c>view.revealPreview</c>: checked here (this document, an HTML tab, a sane index), then passed to the tab.</summary>
    private void OnRevealPreview(ViewRevealPreviewPayload payload)
    {
        if (_disposed || payload.DocId != DocId)
        {
            return;
        }

        if (payload.HeadingIndex is < 0 or > UserContentScripts.MaxHeadingIndex || payload.Line is < 1 or > int.MaxValue)
        {
            _log.LogDebug("view.revealPreview from the editor of {Title} ignored: heading {Index}, line {Line}", _tab.Title, payload.HeadingIndex, payload.Line);
            return;
        }

        _tab.RequestPreviewHeadingReveal((int)payload.HeadingIndex, (int)payload.Line); // ignored by the tab unless HTML
    }
}

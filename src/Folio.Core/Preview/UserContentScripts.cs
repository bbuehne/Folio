using System.Globalization;

namespace Folio.Core.Preview;

/// <summary>
/// The only scripts the host runs in the isolated HTML view (folio-y2u.7, ADR 0533), built here so the rule is unit tested:
/// <b>no string from the document, the page or the editor page is ever put into a script</b>. A script is a constant template
/// with one integer, formatted with the invariant culture, so the text the view runs is fully decided by Folio.
/// </summary>
/// <remarks>
/// The script runs in the page's own world (<c>ExecuteScriptAsync</c>; it also runs when the page's scripts are off, per the
/// WebView2 docs). A hostile page can replace <c>querySelectorAll</c> or <c>scrollIntoView</c>, but that only changes its own
/// scroll position: the view has no bridge, no host objects and no web messages (ADR 0400). Its answer is read as exactly the
/// JSON <c>true</c> or not (<see cref="IsRevealed"/>); nothing else from the page is used.
/// </remarks>
public static class UserContentScripts
{
    /// <summary>The selector the page's outline counts (ADR 0530): every HTML heading element, in document order.</summary>
    public const string HeadingSelector = "h1,h2,h3,h4,h5,h6";

    /// <summary>The largest heading position a script is built for.</summary>
    public const int MaxHeadingIndex = 10_000_000;

    /// <summary>
    /// Scrolls the <paramref name="headingIndex"/>-th (0-based) <c>h1</c>-<c>h6</c> element of the document to the top of the view,
    /// at once (no smooth scrolling from the page's CSS). Evaluates to <c>true</c>, or <c>false</c> when there is no such heading
    /// (the document changed, or a script of the page added or removed headings).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or above <see cref="MaxHeadingIndex"/>.</exception>
    public static string RevealHeading(int headingIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(headingIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headingIndex, MaxHeadingIndex);
        string n = headingIndex.ToString(CultureInfo.InvariantCulture);
        return "(() => { const h = document.querySelectorAll('" + HeadingSelector + "')[" + n + "]; "
            + "if (!h) return false; h.scrollIntoView({ block: 'start', inline: 'nearest', behavior: 'instant' }); return true; })()";
    }

    /// <summary>True when <paramref name="scriptResult"/> (the JSON <c>ExecuteScriptAsync</c> returned) is exactly <c>true</c>.</summary>
    public static bool IsRevealed(string? scriptResult) => string.Equals(scriptResult, "true", StringComparison.Ordinal);
}

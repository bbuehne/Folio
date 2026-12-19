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

    /// <summary>The most characters <see cref="ReadSelection"/> returns; a larger selection answers <c>tooLarge</c>.</summary>
    public const int MaxSelectionChars = 8 * 1024 * 1024;

    /// <summary>
    /// Copy as Rich Text of an HTML document (folio-u6y.8, ADR 0623): reads what is selected in the view and returns it as an
    /// object, never changing the page. A constant: nothing from the document, the page or the editor page is in it.
    /// <list type="bullet">
    /// <item><c>{ kind: "field", text }</c>: the keyboard is in a text field (<c>textarea</c>, or an <c>input</c> that is not a
    /// password) with a selection: the selected part of its value, as a browser copies it (plain text).</item>
    /// <item><c>{ kind: "selection", html }</c>: the document's selection, each range cloned and wrapped in shallow copies of its
    /// ancestors up to <c>body</c> (a selection inside a list item stays a list item, inside a cell stays a table), serialized
    /// with <c>innerHTML</c>. Untrusted: the host cleans it (<see cref="Export.HtmlSelectionCleaner"/>).</item>
    /// <item><c>{ kind: "none" }</c> (nothing selected, a password field) or <c>{ kind: "tooLarge" }</c> (over
    /// <see cref="MaxSelectionChars"/>).</item>
    /// </list>
    /// The view runs it in an isolated world when it can (Chromium DevTools <c>Page.createIsolatedWorld</c>), where the page's
    /// scripts cannot replace <c>getSelection</c>, <c>cloneContents</c> or <c>innerHTML</c>; else in the page's world, where they
    /// can, which only changes what is copied of the user's own document and is cleaned the same way. Cloning can run a page's
    /// custom element constructors (in the page's world); that is the page's own code, which already runs.
    /// </summary>
    public const string ReadSelection =
        "(() => {"
        + " const max = 8388608;"
        + " const active = document.activeElement;"
        + " if (active && (active.localName === 'textarea' || active.localName === 'input')) {"
        + "  if (active.localName === 'input' && String(active.type).toLowerCase() === 'password') return { kind: 'none' };"
        + "  let start = null, end = null;"
        + "  try { start = active.selectionStart; end = active.selectionEnd; } catch (e) { return { kind: 'none' }; }"
        + "  if (typeof start !== 'number' || typeof end !== 'number' || end <= start) return { kind: 'none' };"
        + "  const text = String(active.value).slice(start, end);"
        + "  return text.length > max ? { kind: 'tooLarge' } : { kind: 'field', text: text };"
        + " }"
        + " const selection = document.getSelection();"
        + " if (!selection || selection.rangeCount === 0 || selection.isCollapsed) return { kind: 'none' };"
        + " const parts = [];"
        + " let size = 0;"
        + " for (let i = 0; i < selection.rangeCount; i++) {"
        + "  const range = selection.getRangeAt(i);"
        + "  let node = range.cloneContents();"
        + "  let at = range.commonAncestorContainer;"
        + "  if (at && at.nodeType !== 1) at = at.parentNode;"
        + "  while (at && at.nodeType === 1 && at !== document.body && at !== document.documentElement) {"
        + "   const shell = at.cloneNode(false);"
        + "   shell.appendChild(node);"
        + "   node = shell;"
        + "   at = at.parentNode;"
        + "  }"
        + "  const box = document.createElement('div');"
        + "  box.appendChild(node);"
        + "  const html = box.innerHTML;"
        + "  size += html.length;"
        + "  if (size > max) return { kind: 'tooLarge' };"
        + "  parts.push(html);"
        + " }"
        + " return { kind: 'selection', html: parts.join('') };"
        + "})()";
}

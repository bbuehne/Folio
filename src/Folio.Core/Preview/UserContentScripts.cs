using System.Globalization;

namespace Folio.Core.Preview;

/// <summary>
/// The only scripts the host runs in the isolated HTML view (folio-y2u.7, ADR 0533), built here so the rule is unit tested:
/// <b>no string from the document, the page or the editor page is ever put into a script</b>. A script is a constant, or a constant
/// template with only numbers put in (a heading index; a scroll position), formatted with the invariant culture, so the text the
/// view runs is fully decided by Folio.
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

    // ---- Keeping the reader's place across a reload (ADR 0402, folio-e6o) ----------------------------------------------------

    /// <summary>The largest scroll coordinate a script is built for or a read is believed (CSS pixels).</summary>
    public const double MaxScroll = 10_000_000;

    /// <summary>How long <see cref="RestoreScroll"/> keeps trying to reach the place while the page is still growing.</summary>
    public const int RestoreScrollMilliseconds = 5000;

    /// <summary>
    /// The window property a restore that has not reached its place yet keeps its target in (non-enumerable). A page can read or
    /// forge it, which only changes where its own view is scrolled to on the next reload (the values are clamped).
    /// </summary>
    public const string RestoreKey = "__folioScrollRestore";

    /// <summary>
    /// Reads the place to keep before the view reloads: <c>[x, y, 0]</c>, the page's scroll position, or <c>[x, y, 1]</c>, the
    /// target of a restore still waiting for the page to grow tall enough (the page is not scrolled where the reader was yet, so
    /// its position is not the reader's place). A restore that something else moved away from no longer counts. A constant.
    /// </summary>
    public const string ReadScroll =
        "(() => {"
        + " const r = window." + RestoreKey + ";"
        + " if (r && typeof r.x === 'number' && typeof r.y === 'number' && Array.isArray(r.left)"
        + "  && Math.abs(window.scrollX - r.left[0]) <= 1 && Math.abs(window.scrollY - r.left[1]) <= 1) return [r.x, r.y, 1];"
        + " return [window.scrollX, window.scrollY, 0];"
        + "})()";

    /// <summary>
    /// Scrolls the new page to (<paramref name="x"/>, <paramref name="y"/>) at once (no smooth scrolling from the page's CSS).
    /// When the page is not tall (or wide) enough yet, so the position is clamped short of the place (images, fonts or the page's
    /// own scripts still adding height), it tries again each time the document's size changes and on <c>load</c>, for at most
    /// <see cref="RestoreScrollMilliseconds"/>, and stops for good as soon as the reader uses the wheel, a key, a pointer or a
    /// touch, or something else (the page, the outline) scrolls the view. Evaluates to <c>true</c> when the place was reached at
    /// once. Only the two numbers vary, formatted with the invariant culture; non-finite values become 0.
    /// </summary>
    public static string RestoreScroll(double x, double y)
    {
        string sx = FormatScroll(x), sy = FormatScroll(y);
        return "(() => {"
            + " const x = " + sx + ", y = " + sy + ", key = '" + RestoreKey + "';"
            + " const near = (a, b) => Math.abs(a - b) <= 1;"
            + " const old = window[key]; if (old && typeof old.stop === 'function') { try { old.stop(); } catch (e) { } }"
            + " const go = () => window.scrollTo({ left: x, top: y, behavior: 'instant' });"
            + " const there = () => near(window.scrollX, x) && near(window.scrollY, y);"
            + " go();"
            + " if (there()) return true;"
            + " const state = { x: x, y: y, left: [window.scrollX, window.scrollY] };"
            + " const inputs = ['wheel', 'keydown', 'pointerdown', 'touchstart'];"
            + " let observer = null, timer = 0;"
            + " const stop = () => {"
            + "  if (window[key] === state) delete window[key];"
            + "  for (const t of inputs) removeEventListener(t, stop, true);"
            + "  removeEventListener('load', again);"
            + "  if (observer) observer.disconnect();"
            + "  clearTimeout(timer);"
            + " };"
            + " const again = () => {"
            + "  if (window[key] !== state) return;"
            + "  if (!near(window.scrollX, state.left[0]) || !near(window.scrollY, state.left[1])) { stop(); return; }"
            + "  go();"
            + "  state.left = [window.scrollX, window.scrollY];"
            + "  if (there()) stop();"
            + " };"
            + " state.stop = stop;"
            + " Object.defineProperty(window, key, { value: state, configurable: true, writable: true, enumerable: false });"
            + " for (const t of inputs) addEventListener(t, stop, { capture: true, passive: true });"
            + " addEventListener('load', again);"
            + " if (typeof ResizeObserver === 'function') { observer = new ResizeObserver(again); observer.observe(document.documentElement); }"
            + " timer = setTimeout(stop, " + RestoreScrollMilliseconds.ToString(CultureInfo.InvariantCulture) + ");"
            + " return false;"
            + "})()";
    }

    /// <summary>
    /// The answer of <see cref="ReadScroll"/> (the JSON <c>ExecuteScriptAsync</c> returned), or null when it is not an array of
    /// two or three numbers. Coordinates are clamped to 0..<see cref="MaxScroll"/>; anything that is not a finite number is 0.
    /// </summary>
    public static ScrollRead? ParseScroll(string? scriptResult)
    {
        if (string.IsNullOrEmpty(scriptResult)) return null;
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(scriptResult);
            System.Text.Json.JsonElement root = json.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Array || root.GetArrayLength() is < 2 or > 3) return null;
            double x = Number(root[0]), y = Number(root[1]);
            bool pending = root.GetArrayLength() == 3 && Number(root[2]) == 1;
            return new ScrollRead(x, y, pending);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        static double Number(System.Text.Json.JsonElement e) =>
            e.ValueKind == System.Text.Json.JsonValueKind.Number && e.TryGetDouble(out double d) ? ClampScroll(d) : 0;
    }

    private static double ClampScroll(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, MaxScroll) : 0;

    private static string FormatScroll(double value) => ClampScroll(value).ToString("0.###", CultureInfo.InvariantCulture);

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

    /// <summary>
    /// Edit > Select All in the isolated HTML view (folio-tdo, ADR 0851): selects the text of the focused text field (<c>textarea</c> or
    /// an <c>input</c> that has text), else everything in <c>body</c>, as a browser's Select All does. Evaluates to true when it selected
    /// something. A constant run like <see cref="ReadSelection"/> (an isolated world when the browser allows it); it reads nothing and
    /// sends nothing back but the flag.
    /// </summary>
    public const string SelectAll =
        "(() => {"
        + " const active = document.activeElement;"
        + " if (active && (active.localName === 'textarea' || active.localName === 'input') && typeof active.select === 'function') {"
        + "  try { active.select(); return true; } catch (e) { }"
        + " }"
        + " const selection = document.getSelection();"
        + " if (!selection || !document.body) return false;"
        + " selection.selectAllChildren(document.body);"
        + " return true;"
        + "})()";

    // ---- Remote content a WebKit view did not load (ADR 0820) ----------------------------------------------------------------

    /// <summary>The isolated world Folio's scripts run in where the view is WebKit's; the page's scripts cannot see or change it.</summary>
    public const string WebKitWorldName = "folio";

    /// <summary>The message handler of <see cref="WebKitWorldName"/> that <see cref="NoteBlockedRemote"/> calls. The page has no handler.</summary>
    public const string BlockedRemoteHandler = "folioBlockedRemote";

    /// <summary>The most refusals one frame reports.</summary>
    public const int MaxBlockedReports = 1000;

    /// <summary>
    /// Run at the start of every frame: tells the host that the page's policy refused a remote address, with no word of which. WebKit runs
    /// no listener in a page whose scripts are off; there the host uses <see cref="CountRemote"/>. A constant.
    /// </summary>
    public const string NoteBlockedRemote =
        "(() => {"
        + " let left = 1000;"
        + " document.addEventListener('securitypolicyviolation', e => {"
        + "  if (left > 0 && /^(https?|wss?)/i.test(e.blockedURI)) { left--; webkit.messageHandlers." + BlockedRemoteHandler + ".postMessage(1); }"
        + " }, true);"
        + "})()";

    /// <summary>
    /// How many elements of the document name a remote address for something a page loads by itself (pictures, stylesheets, frames, media).
    /// For a page whose scripts are off. A constant; evaluates to a number.
    /// </summary>
    public const string CountRemote =
        "(() => {"
        + " let n = 0;"
        + " const remote = u => typeof u === 'string' && /^(https?:)?\\/\\//i.test(u.trim());"
        + " for (const e of document.querySelectorAll('img[src],iframe[src],video[src],audio[src],source[src]')) if (remote(e.getAttribute('src'))) n++;"
        + " for (const e of document.querySelectorAll('link[rel~=stylesheet i][href]')) if (remote(e.getAttribute('href'))) n++;"
        + " return n;"
        + "})()";

    /// <summary>
    /// The tab's zoom in a WebKit view of Mac Catalyst. WebKit sizes text there as on an iPhone, which undoes every zoom for text, the
    /// page's own CSS <c>zoom</c> too, and its page zoom also shrinks the page to fit (macOS 27.2). So the root element gets
    /// <c>text-size-adjust: none</c>, as a desktop browser behaves, and CSS <c>zoom</c> unless it is 100%. Only the number varies.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The zoom is not a finite number above 0.</exception>
    public static string SetZoom(double zoom)
    {
        if (!double.IsFinite(zoom) || zoom <= 0) throw new ArgumentOutOfRangeException(nameof(zoom));
        string z = zoom.ToString("0.###", CultureInfo.InvariantCulture);
        return "(() => {"
            + " const s = document.documentElement?.style; if (!s) return false;"
            + " s.setProperty('-webkit-text-size-adjust', 'none', 'important');"
            + (z == "1" ? " s.removeProperty('zoom');" : " s.setProperty('zoom', '" + z + "', 'important');")
            + " return true;"
            + "})()";
    }

    // ---- Printing a scripted page as shown (ADR 0849, folio-o6j) ------------------------------------------------------------

    /// <summary>The name of the isolated world the print probe runs in.</summary>
    public const string PrintWorldName = "folio-print";

    /// <summary>
    /// The print probe (ADR 0849): how far the page is from finished, as a few numbers. Evaluates to
    /// <c>{ ready, images, fonts, elements, width, height, text }</c>: <c>document.readyState</c>, the images not yet complete,
    /// <c>document.fonts.status</c>, the number of elements, the root's scroll width and height, and the length of the body's text.
    /// A constant, run in a fresh isolated world (<see cref="PrintWorldName"/>) so the page's scripts cannot replace what it calls.
    /// Its answer is still untrusted and is read only by <see cref="PrintReadiness.Parse"/>.
    /// </summary>
    public const string ReadPrintReadiness =
        "(() => {"
        + " const d = document, root = d.documentElement, body = d.body;"
        + " let images = 0;"
        + " for (const image of d.images) if (!image.complete) images++;"
        + " return {"
        + "  ready: String(d.readyState),"
        + "  images: images,"
        + "  fonts: d.fonts ? String(d.fonts.status) : 'loaded',"
        + "  elements: d.getElementsByTagName('*').length,"
        + "  width: root ? root.scrollWidth : 0,"
        + "  height: root ? root.scrollHeight : 0,"
        + "  text: body ? body.textContent.length : 0"
        + " };"
        + "})()";
}

/// <summary>A scroll position read from the isolated HTML view (CSS pixels, clamped).</summary>
/// <param name="X">Horizontal position.</param>
/// <param name="Y">Vertical position.</param>
/// <param name="RestorePending">The position is the target of a restore that has not reached it yet, not where the page is.</param>
public readonly record struct ScrollRead(double X, double Y, bool RestorePending);

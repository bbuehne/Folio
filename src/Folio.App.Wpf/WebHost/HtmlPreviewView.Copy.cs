using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using Folio.Core.Preview;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The DevTools protocol messages of the isolated view's copy (folio-u6y.8, ADR 0623), built and read here so they are unit
/// tested without a browser. The only script is <see cref="UserContentScripts.ReadSelection"/>, a constant; the frame id and the
/// context id are the browser's own answers, written as JSON values (never pasted into script text).
/// </summary>
internal static class UserContentCopy
{
    /// <summary>The name of the isolated world, as the browser reports it in its execution contexts.</summary>
    public const string WorldName = "folio-copy";

    /// <summary>The main frame's id in a <c>Page.getFrameTree</c> answer, or null.</summary>
    public static string? FrameId(string json) => Read(json, root =>
        root.TryGetProperty("frameTree", out JsonElement tree) && tree.TryGetProperty("frame", out JsonElement frame)
        && frame.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null);

    /// <summary><c>Page.createIsolatedWorld</c> parameters: the main frame, Folio's world name, no universal access.</summary>
    public static string IsolatedWorldCall(string frameId) => Write(writer =>
    {
        writer.WriteString("frameId", frameId);
        writer.WriteString("worldName", WorldName);
        writer.WriteBoolean("grantUniveralAccess", false); // the protocol's own spelling
    });

    /// <summary>The <c>executionContextId</c> of a <c>Page.createIsolatedWorld</c> answer, or null.</summary>
    public static int? ContextId(string json) => Read<int?>(json, root =>
        root.TryGetProperty("executionContextId", out JsonElement id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out int value) ? value : null);

    /// <summary><c>Runtime.evaluate</c> parameters: the selection script in the isolated world, its value returned as JSON.</summary>
    public static string EvaluateCall(int contextId) => EvaluateCall(contextId, UserContentScripts.ReadSelection);

    /// <summary>
    /// <c>Runtime.evaluate</c> parameters for one of Folio's constant scripts (<see cref="UserContentScripts.ReadSelection"/>,
    /// <see cref="UserContentScripts.SelectAll"/>) in the isolated world, its value returned as JSON.
    /// </summary>
    public static string EvaluateCall(int contextId, string expression) => Write(writer =>
    {
        writer.WriteString("expression", expression);
        writer.WriteNumber("contextId", contextId);
        writer.WriteBoolean("returnByValue", true);
        writer.WriteBoolean("silent", true);
        writer.WriteBoolean("awaitPromise", false);
        writer.WriteNumber("timeout", 5000);
    });

    /// <summary>
    /// The script's value as JSON text from a <c>Runtime.evaluate</c> answer, or null when it threw or the answer has no value.
    /// </summary>
    public static string? EvaluateValue(string json) => Read(json, root =>
        !root.TryGetProperty("exceptionDetails", out _) && root.TryGetProperty("result", out JsonElement result)
        && result.TryGetProperty("value", out JsonElement value) ? value.GetRawText() : null);

    /// <summary>
    /// Puts <paramref name="replacement"/> in place of the browser's Copy item (named <c>copy</c>) of a reduced context menu.
    /// True when there was one (the page has a selection); the menu is unchanged otherwise.
    /// </summary>
    public static bool ReplaceCopy<T>(IList<T> items, Func<T, string?> name, T replacement)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(name);
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(name(items[i]), "copy", StringComparison.Ordinal))
            {
                items[i] = replacement;
                return true;
            }
        }

        return false;
    }

    private static T? Read<T>(string json, Func<JsonElement, T?> read)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? read(document.RootElement) : default;
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string Write(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>Copy as Rich Text of the isolated view (folio-u6y.8, ADR 0623).</summary>
public sealed partial class HtmlPreviewView
{
    private CoreWebView2ContextMenuItem? _copyItem; // WebView2 thread only

    /// <summary>
    /// Reads the selection (<see cref="UserContentScripts.ReadSelection"/>): in an isolated world made for this call (DevTools
    /// <c>Page.createIsolatedWorld</c>), so the page's scripts cannot change the functions the script calls; when the browser
    /// refuses that, in the page's world (<c>ExecuteScriptAsync</c>, ADR 0533), whose answer the host cleans the same way. Null
    /// while there is no page or a load is on its way. Any thread.
    /// </summary>
    public Task<string?> ReadSelectionJsonAsync(CancellationToken cancellationToken)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return Task.FromResult<string?>(null);
        return _webThread.InvokeAsync(async () =>
        {
            if (_disposed || _navigating || _core is not { } core) return null;
            string? isolated = await ReadIsolatedAsync(core, UserContentScripts.ReadSelection).ConfigureAwait(true);
            if (isolated is not null)
            {
                Report(new HtmlViewActivity(HtmlViewActivityKind.SelectionRead, null, "isolated world"));
                return isolated;
            }

            try
            {
                string answer = await core.ExecuteScriptAsync(UserContentScripts.ReadSelection).ConfigureAwait(true);
                Report(new HtmlViewActivity(HtmlViewActivityKind.SelectionRead, null, "page world"));
                return answer;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                Report(new HtmlViewActivity(HtmlViewActivityKind.SelectionRead, null, "failed: " + ex.GetType().Name));
                return null;
            }
        }).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Edit > Select All (folio-tdo, ADR 0851): runs <see cref="UserContentScripts.SelectAll"/> like <see cref="ReadSelectionJsonAsync"/>,
    /// in an isolated world made for this call, else in the page's world. True when it selected something; false while there is no page
    /// or a load is on its way. Any thread.
    /// </summary>
    public Task<bool> SelectAllAsync(CancellationToken cancellationToken)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return Task.FromResult(false);
        return _webThread.InvokeAsync(async () =>
        {
            if (_disposed || _navigating || _core is not { } core) return false;
            string? answer = await ReadIsolatedAsync(core, UserContentScripts.SelectAll).ConfigureAwait(true);
            if (answer is null)
            {
                try
                {
                    answer = await core.ExecuteScriptAsync(UserContentScripts.SelectAll).ConfigureAwait(true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
                {
                    return false;
                }
            }

            return string.Equals(answer, "true", StringComparison.Ordinal);
        }).WaitAsync(cancellationToken);
    }

    /// <summary>WebView2 thread. The script's JSON from a fresh isolated world of the main frame, or null when any step fails.</summary>
    private async Task<string?> ReadIsolatedAsync(CoreWebView2 core, string expression)
    {
        try
        {
            string tree = await core.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}").ConfigureAwait(true);
            if (UserContentCopy.FrameId(tree) is not { } frameId) return null;
            string world = await core.CallDevToolsProtocolMethodAsync("Page.createIsolatedWorld", UserContentCopy.IsolatedWorldCall(frameId)).ConfigureAwait(true);
            if (UserContentCopy.ContextId(world) is not { } contextId) return null;
            string result = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", UserContentCopy.EvaluateCall(contextId, expression)).ConfigureAwait(true);
            return UserContentCopy.EvaluateValue(result);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Report(new HtmlViewActivity(HtmlViewActivityKind.SelectionRead, null, "isolated world refused: " + ex.GetType().Name));
            return null;
        }
    }

    /// <summary>Ctrl+C, Ctrl+Insert or the menu's Copy in the page (WebView2 thread): the tab copies, quietly when nothing is selected.</summary>
    private void RequestCopy(string gesture)
    {
        Report(new HtmlViewActivity(HtmlViewActivityKind.CopyRequested, null, gesture));
        _ui.Post(() =>
        {
            if (!_disposed) _ = _session.Tab.CopyRichTextAsync(quietWhenNothingSelected: true);
        });
    }

    /// <summary>WebView2 thread. The browser's Copy item becomes Folio's (one item per view, reused across menus).</summary>
    private void ReplaceCopyItem(IList<CoreWebView2ContextMenuItem> items)
    {
        if (_coreEnvironment is not { } environment) return;
        try
        {
            if (_copyItem is null)
            {
                _copyItem = environment.CreateContextMenuItem("Copy", null, CoreWebView2ContextMenuItemKind.Command);
                _copyItem.CustomItemSelected += OnCopyItemSelected;
            }

            UserContentCopy.ReplaceCopy(items, static item => item.Name, _copyItem);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // Without the custom item the browser's Copy is removed rather than kept: it would copy the page's raw markup.
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Name == "copy") items.RemoveAt(i);
            }

            Report(new HtmlViewActivity(HtmlViewActivityKind.CopyRequested, null, "menu item unavailable: " + ex.GetType().Name));
        }
    }

    private void OnCopyItemSelected(object? sender, object e) => _webThread.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => RequestCopy("menu"));

    private void UnhookCopy()
    {
        if (_copyItem is { } item)
        {
            Try(() => item.CustomItemSelected -= OnCopyItemSelected);
            _copyItem = null;
        }
    }
}

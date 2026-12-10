using System.Text.Json;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>Test-only script evaluation through the DevTools protocol, which can await promises.</summary>
internal static class Cdp
{
    /// <summary>Evaluates in <paramref name="view"/>'s page, on the WebView2 thread (ADR 0135). Any thread.</summary>
    public static Task<JsonElement> EvaluateAsync(EditorWebView view, string expression) =>
        view.InvokeAsync(core => EvaluateAsync(core, expression));

    /// <summary>Calls a DevTools method in <paramref name="view"/>'s page, on the WebView2 thread. Any thread.</summary>
    public static Task<string> CallAsync(EditorWebView view, string method, object parameters) =>
        view.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(parameters)));

    /// <summary>Call on <paramref name="core"/>'s own thread.</summary>
    public static async Task<JsonElement> EvaluateAsync(CoreWebView2 core, string expression)
    {
        string parameters = JsonSerializer.Serialize(new { expression, awaitPromise = true, returnByValue = true });
        string json = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", parameters);
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty("exceptionDetails", out JsonElement exception))
        {
            throw new InvalidOperationException($"Page script threw: {exception}");
        }

        JsonElement result = document.RootElement.GetProperty("result");
        return result.TryGetProperty("value", out JsonElement value) ? value.Clone() : default;
    }
}

using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>Test-only script evaluation through the DevTools protocol, which can await promises.</summary>
internal static class Cdp
{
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

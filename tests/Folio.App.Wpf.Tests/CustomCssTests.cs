using System.Text.Json;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The user's preview stylesheet in a real WebView2 page with the real request filter (folio-7aq.11, ADR 0271, 0272):
/// delivered in <c>bridge.hello</c>, replaced and removed by <c>theme.customCss</c>, and unable to fetch remote content
/// that the document may not load. Nothing here reaches the network: the "remote" host is under <c>.invalid</c>.
/// </summary>
public sealed class CustomCssTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private const string H1Color = "getComputedStyle(document.querySelector('#folio-preview .folio-markdown h1')).color";

    private async Task<EditorHarness> StartRenderedAsync(string? css)
    {
        var completed = new EventLog<RenderCompletedPayload>();
        EditorHarness h = await EditorHarness.StartAsync(
            _env.Environment,
            "# Heading\r\n\r\nbody\r\n",
            configure: o => o with { Hello = (_, _) => ValueTask.FromResult(EditorHarness.HelloResult with { CustomCss = css }) },
            beforeInitialize: harness => harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        return h;
    }

    private static async Task<string> ColorAsync(EditorHarness h) => (await h.EvaluateAsync(H1Color)).GetString()!;

    [Fact]
    public Task The_stylesheet_from_hello_styles_the_first_render_and_theme_customCss_replaces_and_removes_it() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await StartRenderedAsync(".folio-markdown h1 { color: rgb(1, 2, 3); }");
        Assert.Equal("rgb(1, 2, 3)", await ColorAsync(h));

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ThemeCustomCss, new ThemeCustomCssPayload { Css = ".folio-markdown h1 { color: rgb(4, 5, 6); }" });
        await Eventually(h, "rgb(4, 5, 6)");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ThemeCustomCss, new ThemeCustomCssPayload { Css = string.Empty });
        // Back to the built-in colour: the harness's hello is the high-contrast golden, whose --folio-md-fg is white.
        await Eventually(h, "rgb(255, 255, 255)");
    });

    [Fact]
    public Task Remote_urls_in_the_stylesheet_are_refused_by_the_real_page_and_filter() => ui.RunAsync(async () =>
    {
        const string Css = """
            @import url("https://remote-css-test.invalid/imported.css");
            @font-face { font-family: Remote; src: url("https://remote-css-test.invalid/font.woff2"); }
            .folio-markdown h1 { font-family: Remote, serif; background-image: url("https://remote-css-test.invalid/bg.png"); }
            .folio-markdown p { background-image: url("http://remote-css-test.invalid/plain.png"); }
            .folio-markdown h1 { color: rgb(7, 8, 9); }
            """;
        await using EditorHarness h = await StartRenderedAsync(Css);

        // The stylesheet itself applies (a later, valid rule), so the refusals below are not a failed parse.
        Assert.Equal("rgb(7, 8, 9)", await ColorAsync(h));

        // The page CSP stops the font before it reaches the filter; an @import in a constructed sheet is never fetched.
        // The background images are Image requests: the filter blocks it (the document has no
        // remote opt-in) and nothing is served.
        await h.WaitForActivityAsync(
            a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == "https://remote-css-test.invalid/bg.png", "the remote background image to be blocked");
        await Task.Delay(300); // a negative: nothing else may arrive
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind == WebHostActivityKind.RemoteImageAllowed);
        // Never seen by the filter at all: the CSP (the font) or the constructed sheet (@import) stopped them first. The http
        // image reaches the filter upgraded to https, as an Image request, and is blocked like the https one.
        string[] never = ["imported.css", "font.woff2"];
        Assert.Contains(h.Activities.Items, a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == "https://remote-css-test.invalid/plain.png");
        Assert.DoesNotContain(h.Activities.Items, a => a.Uri is not null && never.Any(n => a.Uri.EndsWith(n, StringComparison.Ordinal)));
    });

    private static async Task Eventually(EditorHarness h, string expected)
    {
        using var cts = new CancellationTokenSource(EditorHarness.Timeout);
        string last = string.Empty;
        while (!cts.IsCancellationRequested)
        {
            last = await ColorAsync(h);
            if (last == expected)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException($"The heading colour stayed {last}; expected {expected}.");
    }
}

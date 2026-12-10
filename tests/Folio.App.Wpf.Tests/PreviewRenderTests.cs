using System.Text.Json;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The live preview in a real WebView2 page (folio-7aq.14): in Rendered mode the page renders the Markdown
/// in its render worker, reaches render-complete and reports <c>render.completed</c>.
/// </summary>
public sealed class PreviewRenderTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task A_page_in_Rendered_mode_reaches_render_complete_with_the_rendered_document() => ui.RunAsync(async () =>
    {
        const string text = "# Preview heading\r\n\r\nSome *emphasis* and a [link](https://example.com/).\r\n\r\n- one\r\n- two\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, beforeInitialize: harness =>
            harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(1, done.Seq);
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(0, done.BlockErrors);

        JsonElement state = await h.EvaluateAsync(
            "JSON.stringify({ state: document.documentElement.dataset.folioRenderState, seq: document.documentElement.dataset.folioRenderSeq, " +
            "h1: document.querySelector('#folio-preview .folio-markdown h1')?.textContent ?? null, " +
            "items: document.querySelectorAll('#folio-preview .folio-markdown li').length, " +
            "href: document.querySelector('#folio-preview .folio-markdown a')?.getAttribute('href') ?? null, " +
            "preview: document.getElementById('folio-preview').hidden, editor: document.getElementById('folio-editor').hidden })");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal("1", root.GetProperty("seq").GetString());
        Assert.Equal("Preview heading", root.GetProperty("h1").GetString());
        Assert.Equal(2, root.GetProperty("items").GetInt32());
        Assert.Equal("https://example.com/", root.GetProperty("href").GetString());
        Assert.False(root.GetProperty("preview").GetBoolean());
        Assert.True(root.GetProperty("editor").GetBoolean());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed);
    });
}

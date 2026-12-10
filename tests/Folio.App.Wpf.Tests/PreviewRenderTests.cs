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

    /// <summary>
    /// Math (KaTeX) and a highlighted code block (Shiki) render in the real page (folio-7aq.6, folio-7aq.10, ADR 0260):
    /// render-complete is reached only after the async blocks settled (KaTeX fonts loaded, toolbar added). It also
    /// records what WebView2 says about the async clipboard (ADR 0266) without writing to the machine's clipboard.
    /// </summary>
    [Fact]
    public Task Math_and_a_highlighted_code_block_render_before_render_complete() => ui.RunAsync(async () =>
    {
        const string text = "# Blocks\r\n\r\nEuler: $e^{i\\pi} + 1 = 0$.\r\n\r\n$$\r\n\\sqrt{\\frac{a}{b}}\r\n$$\r\n\r\n```ts\r\nconst answer: number = 42;\r\n```\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, beforeInitialize: harness =>
            harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(0, done.BlockErrors);

        // Read at once after render.completed: everything below must already be true then.
        JsonElement state = await h.EvaluateAsync(
            "(async () => { const p = document.querySelector('#folio-preview .folio-markdown'); " +
            "let clip = 'unsupported'; try { clip = (await navigator.permissions.query({ name: 'clipboard-write' })).state; } catch (e) { clip = 'error: ' + e.message; } " +
            "return JSON.stringify({ state: document.documentElement.dataset.folioRenderState, " +
            "katex: p.querySelectorAll('.folio-math .katex').length, sqrtSvg: p.querySelectorAll('.folio-math-display svg path').length, " +
            "inlineLabel: p.querySelector('.folio-math-inline')?.getAttribute('aria-label') ?? null, " +
            "tokens: p.querySelectorAll('pre.folio-code span[style]').length, code: p.querySelector('pre.folio-code code')?.textContent ?? null, " +
            "toolbar: p.querySelectorAll('pre.folio-code > .folio-code-tools button').length, " +
            "pending: p.querySelectorAll('[data-folio-block-state=\"pending\"]').length, " +
            "fonts: document.fonts.status, katexFont: document.fonts.check('16px KaTeX_Main'), " +
            "clipboardApi: typeof navigator.clipboard?.writeText === 'function', secure: window.isSecureContext, clipboardWrite: clip }); })()");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal(2, root.GetProperty("katex").GetInt32());
        Assert.True(root.GetProperty("sqrtSvg").GetInt32() >= 1);
        Assert.Equal("e^{i\\pi} + 1 = 0", root.GetProperty("inlineLabel").GetString());
        Assert.True(root.GetProperty("tokens").GetInt32() >= 4, $"expected highlighted tokens: {root}");
        Assert.Equal("const answer: number = 42;", root.GetProperty("code").GetString());
        Assert.Equal(2, root.GetProperty("toolbar").GetInt32());
        Assert.Equal(0, root.GetProperty("pending").GetInt32());
        Assert.Equal("loaded", root.GetProperty("fonts").GetString());
        Assert.True(root.GetProperty("katexFont").GetBoolean());
        Assert.True(root.GetProperty("clipboardApi").GetBoolean());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed);
    });

    /// <summary>
    /// Charts (folio-7aq.8, ADR 0300 to 0304) in the real page under the real host: a Vega-Lite and a Vega spec render to
    /// SVG in the chart worker (loaded as a chunk under the virtual host), render-complete is reached only after they are
    /// drawn, a spec that asks for remote data becomes an inline error box (counted in blockErrors), and not one network
    /// request reached the host's request filter: no blocked request, no document file served, no remote image.
    /// </summary>
    [Fact]
    public Task Charts_render_in_the_real_page_and_make_no_network_request() => ui.RunAsync(async () =>
    {
        const string bar = "{\"data\":{\"values\":[{\"region\":\"North\",\"sales\":28},{\"region\":\"South\",\"sales\":55},{\"region\":\"West\",\"sales\":91}]}," +
            "\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"region\",\"type\":\"nominal\",\"title\":\"Region\"},\"y\":{\"field\":\"sales\",\"type\":\"quantitative\",\"title\":\"Sales\"}}}";
        const string vega = "{\"width\":100,\"height\":60,\"data\":[{\"name\":\"t\",\"values\":[{\"a\":1},{\"a\":2}]}]," +
            "\"scales\":[{\"name\":\"x\",\"type\":\"linear\",\"domain\":{\"data\":\"t\",\"field\":\"a\"},\"range\":\"width\"}]," +
            "\"axes\":[{\"orient\":\"bottom\",\"scale\":\"x\",\"title\":\"Axis A\"}]," +
            "\"marks\":[{\"type\":\"image\",\"encode\":{\"enter\":{\"url\":{\"value\":\"https://evil.example/pixel.png\"},\"width\":{\"value\":5},\"height\":{\"value\":5}}}}]}";
        const string remote = "{\"data\":{\"url\":\"https://evil.example/data.json\"},\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"nominal\"}}}";
        string text = "# Charts\r\n\r\n```vega-lite\r\n" + bar + "\r\n```\r\n\r\n```vega\r\n" + vega + "\r\n```\r\n\r\n```vega-lite\r\n" + remote + "\r\n```\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, beforeInitialize: harness =>
            harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(1, done.BlockErrors);

        // Read at once after render.completed: the charts must already be drawn then.
        JsonElement state = await h.EvaluateAsync(
            "JSON.stringify({ state: document.documentElement.dataset.folioRenderState, " +
            "svgs: document.querySelectorAll('#folio-preview .folio-vega > svg').length, " +
            "texts: [...document.querySelectorAll('#folio-preview .folio-vega svg text')].map(t => t.textContent), " +
            "pending: document.querySelectorAll('#folio-preview [data-folio-block-state=\"pending\"]').length, " +
            "errors: [...document.querySelectorAll('#folio-preview .folio-vega.folio-block-error')].map(e => e.textContent), " +
            "links: document.querySelectorAll('#folio-preview .folio-vega a, #folio-preview .folio-vega image').length })");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal(2, root.GetProperty("svgs").GetInt32());
        Assert.Equal(0, root.GetProperty("pending").GetInt32());
        string[] texts = [.. root.GetProperty("texts").EnumerateArray().Select(t => t.GetString()!)];
        Assert.Contains("Region", texts);
        Assert.Contains("North", texts);
        Assert.Contains("Axis A", texts);
        string[] errors = [.. root.GetProperty("errors").EnumerateArray().Select(t => t.GetString()!)];
        Assert.Single(errors);
        Assert.Contains("cannot load data", errors[0], StringComparison.Ordinal);
        Assert.Equal(0, root.GetProperty("links").GetInt32());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed or WebHostActivityKind.ProcessFailed);
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.RequestBlocked or WebHostActivityKind.DocumentFileServed or WebHostActivityKind.RemoteImageAllowed);
    });

    /// <summary>
    /// A Mermaid flowchart renders in the real WebView2 page (folio-7aq.7, ADR 0290): Mermaid's chunks load from the
    /// app host, the diagram is sanitized and adopted, and render-complete is reached only after it. No request leaves
    /// the app host (the WebView2 request filter would block it; none is attempted).
    /// </summary>
    [Fact]
    public Task A_Mermaid_flowchart_renders_before_render_complete() => ui.RunAsync(async () =>
    {
        const string text = "# Diagram\r\n\r\n```mermaid\r\nflowchart LR\r\n  A[Open file] --> B{Changed?}\r\n  B -- yes --> C[Show banner]\r\n```\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, beforeInitialize: harness =>
            harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(0, done.BlockErrors);

        JsonElement state = await h.EvaluateAsync(
            "(() => { const p = document.querySelector('#folio-preview .folio-markdown'); const svg = p.querySelector('.folio-mermaid > .folio-mermaid-diagram > svg'); " +
            "return JSON.stringify({ state: document.documentElement.dataset.folioRenderState, " +
            "blockState: p.querySelector('.folio-mermaid')?.getAttribute('data-folio-block-state') ?? null, " +
            "svgId: svg?.id ?? null, labels: [...(svg?.querySelectorAll('text') ?? [])].map(t => t.textContent.trim()).filter(t => t.length > 0), " +
            "width: svg?.getBoundingClientRect().width ?? 0, sourceShown: getComputedStyle(p.querySelector('.folio-mermaid-source')).display !== 'none', " +
            "foreign: p.querySelectorAll('foreignObject, script').length, errors: p.querySelectorAll('.folio-block-error').length }); })()");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal("done", root.GetProperty("blockState").GetString());
        Assert.StartsWith("user-content-mermaid-", root.GetProperty("svgId").GetString());
        string[] labels = [.. root.GetProperty("labels").EnumerateArray().Select(l => l.GetString() ?? "")];
        Assert.Contains("Open file", labels);
        Assert.Contains("Show banner", labels);
        Assert.True(root.GetProperty("width").GetDouble() > 50, $"diagram drawn: {root}");
        Assert.False(root.GetProperty("sourceShown").GetBoolean());
        Assert.Equal(0, root.GetProperty("foreign").GetInt32());
        Assert.Equal(0, root.GetProperty("errors").GetInt32());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed);
    });

    /// <summary>
    /// GeoJSON and TopoJSON maps (folio-7aq.9, ADR 0330 to 0333) in the real page under the real host: the map chunk loads
    /// from the app host, the shapes are drawn as SVG before render-complete, a malformed fence becomes an inline error
    /// box counted in blockErrors, and not one request reached the host's request filter (no blocked request, no
    /// document file served, no remote image): there are no tiles and nothing is fetched.
    /// </summary>
    [Fact]
    public Task GeoJSON_and_TopoJSON_maps_render_before_render_complete_with_no_network_request() => ui.RunAsync(async () =>
    {
        const string geo = "{\"type\":\"FeatureCollection\",\"features\":[" +
            "{\"type\":\"Feature\",\"properties\":{\"name\":\"Dallas\"},\"geometry\":{\"type\":\"Point\",\"coordinates\":[-96.797,32.7767]}}," +
            "{\"type\":\"Feature\",\"properties\":{\"name\":\"Box\"},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[[[-97.5,32.4],[-96,32.4],[-96,33.2],[-97.5,33.2],[-97.5,32.4]]]}}]}";
        const string topo = "{\"type\":\"Topology\",\"objects\":{\"sq\":{\"type\":\"Polygon\",\"arcs\":[[0]]}},\"arcs\":[[[0,0],[0,10],[10,10],[10,0],[0,0]]]}";
        string text = "# Maps\r\n\r\n```geojson\r\n" + geo + "\r\n```\r\n\r\n```topojson\r\n" + topo + "\r\n```\r\n\r\n```geojson\r\n{\"type\": \"Teleporter\"}\r\n```\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, beforeInitialize: harness =>
            harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add));
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(1, done.BlockErrors);

        // Read at once after render.completed: the maps must already be drawn then.
        JsonElement state = await h.EvaluateAsync(
            "JSON.stringify({ state: document.documentElement.dataset.folioRenderState, " +
            "svgs: document.querySelectorAll('#folio-preview .folio-map > svg.folio-map-svg').length, " +
            "areas: document.querySelectorAll('#folio-preview .folio-map svg path.folio-map-area').length, " +
            "points: document.querySelectorAll('#folio-preview .folio-map svg circle.folio-map-point').length, " +
            "label: document.querySelector('#folio-preview .folio-map svg')?.getAttribute('aria-label') ?? null, " +
            "width: document.querySelector('#folio-preview .folio-map svg')?.getBoundingClientRect().width ?? 0, " +
            "pending: document.querySelectorAll('#folio-preview [data-folio-block-state=\"pending\"]').length, " +
            "errors: [...document.querySelectorAll('#folio-preview .folio-map.folio-block-error')].map(e => e.textContent), " +
            "loads: document.querySelectorAll('#folio-preview .folio-map a, #folio-preview .folio-map image, #folio-preview .folio-map img').length })");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal(2, root.GetProperty("svgs").GetInt32());
        Assert.Equal(2, root.GetProperty("areas").GetInt32());
        Assert.Equal(1, root.GetProperty("points").GetInt32());
        Assert.Equal("Map of 2 features: 1 area, 1 point. Dallas; Box", root.GetProperty("label").GetString());
        Assert.True(root.GetProperty("width").GetDouble() > 100, $"map drawn: {root}");
        Assert.Equal(0, root.GetProperty("pending").GetInt32());
        string[] errors = [.. root.GetProperty("errors").EnumerateArray().Select(t => t.GetString()!)];
        Assert.Single(errors);
        Assert.Contains("is not a GeoJSON geometry type", errors[0], StringComparison.Ordinal);
        Assert.Equal(0, root.GetProperty("loads").GetInt32());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed or WebHostActivityKind.ProcessFailed);
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.RequestBlocked or WebHostActivityKind.DocumentFileServed or WebHostActivityKind.RemoteImageAllowed);
    });

    [Fact]
    public Task A_CSV_page_in_Rendered_mode_shows_the_table_and_reaches_render_complete() => ui.RunAsync(async () =>
    {
        // Quoted field with a comma, doubled quotes, and a cell holding HTML (shown as text, never parsed).
        const string text = "id,name,notes\r\n1,\"Smith, John\",\"Likes \"\"quotes\"\"\"\r\n2,<b>Ann</b>,plain\r\n";
        var completed = new EventLog<RenderCompletedPayload>();
        await using EditorHarness h = await EditorHarness.StartAsync(
            _env.Environment,
            text,
            beforeInitialize: harness => harness.Editor.Endpoint.OnEvent(BridgeMessages.RenderCompleted, completed.Add),
            languageId: "csv",
            displayName: "test.csv");
        await h.WaitForOpenAsync(1);
        await h.Rendered.WaitForAsync(r => r.Value.Seq == 1, EditorHarness.Timeout, "view.ready for the open");

        await h.Editor.Endpoint.SendEventAsync(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = h.DocId, Mode = ViewMode.Rendered });
        RenderCompletedPayload done = await completed.WaitForAsync(c => c.DocId == h.DocId, EditorHarness.Timeout, "render.completed");
        Assert.Equal(1, done.Seq);
        Assert.Equal(h.DocumentVersion, done.Version);
        Assert.Equal(0, done.BlockErrors);

        JsonElement state = await h.EvaluateAsync(
            "JSON.stringify({ state: document.documentElement.dataset.folioRenderState, " +
            "heads: [...document.querySelectorAll('#folio-preview .folio-csv thead th button')].map(b => b.textContent), " +
            "rows: [...document.querySelectorAll('#folio-preview .folio-csv tbody tr')].map(tr => [...tr.querySelectorAll('td')].map(td => td.textContent)), " +
            "html: document.querySelectorAll('#folio-preview .folio-csv b').length, " +
            "markdownHidden: document.querySelector('#folio-preview .folio-markdown').hidden })");
        using JsonDocument page = JsonDocument.Parse(state.GetString()!);
        JsonElement root = page.RootElement;
        TestContext.Current.TestOutputHelper?.WriteLine($"page: {root}; render.completed after {done.DurationMs:0.0} ms");
        Assert.Equal("complete", root.GetProperty("state").GetString());
        Assert.Equal(["id", "name", "notes"], root.GetProperty("heads").EnumerateArray().Select(e => e.GetString()).ToArray());
        JsonElement rows = root.GetProperty("rows");
        Assert.Equal(2, rows.GetArrayLength());
        Assert.Equal(["1", "Smith, John", "Likes \"quotes\""], rows[0].EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal("<b>Ann</b>", rows[1][1].GetString());
        Assert.Equal(0, root.GetProperty("html").GetInt32());
        Assert.True(root.GetProperty("markdownHidden").GetBoolean());
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed);
    });
}

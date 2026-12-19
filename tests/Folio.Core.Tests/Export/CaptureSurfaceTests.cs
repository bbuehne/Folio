using System.Text.Json;
using System.Threading.Channels;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The capture surface of Copy as Rich Text (folio-5ct, ADR 0621 second amendment), host side without a WebView: the messages
/// to and from capture.html (<see cref="CaptureSurfaceMessages"/>), the marker colours (<see cref="CaptureMarker"/>, the same
/// palette as the page's marker.ts), and <see cref="CaptureSurfaceDriver"/> against a fake page that answers like the real one.
/// </summary>
public sealed class CaptureSurfaceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Render_and_show_are_the_JSON_the_page_parses()
    {
        string render = CaptureSurfaceMessages.Render(3, 712.5, [new CaptureBlockInput("math", "x^2 \"<\"", false), new CaptureBlockInput("vega", "{}", true, "vega-lite")]);
        using JsonDocument doc = JsonDocument.Parse(render);
        JsonElement root = doc.RootElement;
        Assert.Equal("render", root.GetProperty("type").GetString());
        Assert.Equal(3, root.GetProperty("seq").GetInt64());
        Assert.Equal(712.5, root.GetProperty("contentWidth").GetDouble());
        JsonElement[] blocks = [.. root.GetProperty("blocks").EnumerateArray()];
        Assert.Equal("x^2 \"<\"", blocks[0].GetProperty("source").GetString());
        Assert.False(blocks[0].GetProperty("display").GetBoolean());
        Assert.False(blocks[0].TryGetProperty("language", out _));
        Assert.Equal("vega-lite", blocks[1].GetProperty("language").GetString());

        Assert.False(JsonDocument.Parse(CaptureSurfaceMessages.Render(1, null, [])).RootElement.TryGetProperty("contentWidth", out _));
        Assert.Equal("""{"type":"show","seq":4,"index":2,"step":17}""", CaptureSurfaceMessages.Show(4, 2, 17));
        Assert.Throws<ArgumentException>(() => CaptureSurfaceMessages.Render(1, null, [.. Enumerable.Repeat(new CaptureBlockInput("math", "x", true), 65)]));
    }

    [Fact]
    public void The_page_answers_are_parsed_and_anything_malformed_is_null()
    {
        Assert.IsType<CaptureReadyAnswer>(CaptureSurfaceMessages.Parse("""{"type":"ready"}"""));
        var rendered = Assert.IsType<CaptureRenderedAnswer>(CaptureSurfaceMessages.Parse("""{"type":"rendered","seq":2,"blocks":[true,false],"neededWidth":820,"neededHeight":300}"""));
        Assert.Equal((2L, 820.0, 300.0), (rendered.Seq, rendered.NeededWidth, rendered.NeededHeight));
        Assert.Equal([true, false], rendered.Blocks);
        var shown = (CaptureShownAnswer)CaptureSurfaceMessages.Parse("""{"type":"shown","seq":2,"index":1,"step":5,"box":{"x":16.5,"y":-0.5,"width":40,"height":20},"viewportWidth":900,"viewportHeight":400}""")!;
        Assert.Equal(new CaptureShownAnswer(2, 1, 5, new BlockPictureBox(16.5, -0.5, 40, 20), 900, 400), shown);
        Assert.Null(((CaptureShownAnswer)CaptureSurfaceMessages.Parse("""{"type":"shown","seq":2,"index":1,"step":5,"box":null,"viewportWidth":900,"viewportHeight":400}""")!).Box);

        foreach (string bad in new[]
        {
            "",
            "not json",
            "[]",
            """{"type":"navigate"}""",
            """{"type":"rendered","seq":-1,"blocks":[],"neededWidth":1,"neededHeight":1}""",
            """{"type":"rendered","seq":1,"blocks":[1],"neededWidth":1,"neededHeight":1}""",
            """{"type":"rendered","seq":1,"blocks":[],"neededWidth":"wide","neededHeight":1}""",
            """{"type":"shown","seq":1,"index":64,"step":1,"box":null,"viewportWidth":1,"viewportHeight":1}""",
            """{"type":"shown","seq":1,"index":0,"step":1,"box":{"x":0,"y":0,"width":-4,"height":1},"viewportWidth":1,"viewportHeight":1}""",
            """{"type":"shown","seq":1,"index":0,"step":1,"box":7,"viewportWidth":1,"viewportHeight":1}""",
            """{"type":"shown","seq":1,"index":0,"step":1,"viewportWidth":1,"viewportHeight":1}""",
        })
        {
            Assert.Null(CaptureSurfaceMessages.Parse(bad));
        }
    }

    [Fact]
    public void The_marker_matches_only_its_own_step_within_the_tolerance()
    {
        Assert.Equal(((byte)230, (byte)25, (byte)75), CaptureMarker.ColorOf(0));
        Assert.Equal(CaptureMarker.ColorOf(1), CaptureMarker.ColorOf(9));
        for (long step = 0; step < 16; step++)
        {
            (byte r, byte g, byte b) = CaptureMarker.ColorOf(step);
            Assert.True(CaptureMarker.Matches(r, g, b, step));
            Assert.True(CaptureMarker.Matches((byte)Math.Min(255, r + 30), (byte)Math.Max(0, g - 30), b, step));
            Assert.False(CaptureMarker.Matches(r, g, b, step + 1));
            Assert.False(CaptureMarker.Matches(255, 255, 255, step)); // a blank, undrawn surface
            Assert.False(CaptureMarker.Matches(0, 0, 0, step));
        }
    }

    [Fact]
    public async Task The_driver_renders_sizes_the_surface_and_captures_each_drawn_block_once_at_its_own_step()
    {
        var page = new FakePage { Drawn = [true, false, true] };
        var driver = new CaptureSurfaceDriver(page);
        CaptureBlockInput[] blocks = [new("math", "x", false), new("vega", "{", true, "vega"), new("mermaid", "graph TD", true)];

        CaptureSurfaceResult result = await driver.RenderAsync(blocks, 700, Ct);

        Assert.True(result.Completed);
        Assert.Equal(3, result.Pictures.Count);
        Assert.Null(result.Pictures[1]);
        Assert.Equal(new BlockPicture(page.PngOf(1), 30, 12), result.Pictures[0], new PictureComparer());
        Assert.Equal(new BlockPicture(page.PngOf(2), 30, 12), result.Pictures[2], new PictureComparer());
        // First sized for the text column, then for what the page needs.
        Assert.Equal([(732.0, CaptureSurfaceDriver.InitialHeight), (900.0, 300.0)], page.Sizes);
        Assert.Equal([1L, 2L], page.Shots.Select(s => s.Step));
        Assert.Equal(["render", "show", "show"], page.Posted.Select(Type));
        Assert.Equal(700, JsonDocument.Parse(page.Posted[0]).RootElement.GetProperty("contentWidth").GetDouble());

        // The steps go on across copies, so a stale frame of the last copy never passes for this one.
        page.Drawn = [true];
        result = await driver.RenderAsync([blocks[0]], null, Ct);
        Assert.Equal(3L, page.Shots[^1].Step);
        Assert.NotNull(result.Pictures[0]);
    }

    [Fact]
    public async Task Stale_and_foreign_answers_are_skipped()
    {
        var page = new FakePage { Drawn = [true], Noise = true };
        CaptureSurfaceResult result = await new CaptureSurfaceDriver(page).RenderAsync([new("math", "x", true)], null, Ct);
        Assert.NotNull(result.Pictures[0]);
    }

    [Fact]
    public async Task A_block_the_page_cannot_show_or_the_capture_refuses_has_no_picture()
    {
        var page = new FakePage { Drawn = [true, true], NoBoxAt = 0, RefuseStep = 2 };
        CaptureSurfaceResult result = await new CaptureSurfaceDriver(page).RenderAsync([new("math", "x", true), new("math", "y", true)], null, Ct);
        Assert.True(result.Completed);
        Assert.Equal([null, null], result.Pictures);
    }

    [Fact]
    public async Task When_the_time_runs_out_the_blocks_done_keep_their_pictures()
    {
        using var deadline = new CancellationTokenSource();
        var page = new FakePage { Drawn = [true, true, true], OnCapture = step => { if (step == 2) deadline.Cancel(); } };
        CaptureSurfaceResult result = await new CaptureSurfaceDriver(page).RenderAsync([new("math", "a", true), new("math", "b", true), new("math", "c", true)], null, deadline.Token);
        Assert.False(result.Completed);
        Assert.NotNull(result.Pictures[0]);
        Assert.Null(result.Pictures[2]);
    }

    [Fact]
    public async Task A_page_that_never_answers_ends_with_the_deadline()
    {
        var page = new FakePage { Silent = true };
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        CaptureSurfaceResult result = await new CaptureSurfaceDriver(page).RenderAsync([new("math", "a", true)], null, deadline.Token);
        Assert.False(result.Completed);
        Assert.Equal([null], result.Pictures);
    }

    [Fact]
    public async Task A_view_failure_is_thrown()
    {
        var page = new FakePage { Drawn = [true], CaptureFailure = new InvalidOperationException("The capture surface is not off screen.") };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CaptureSurfaceDriver(page).RenderAsync([new("math", "a", true)], null, Ct));
    }

    private static string Type(string json) => JsonDocument.Parse(json).RootElement.GetProperty("type").GetString()!;

    private sealed class PictureComparer : IEqualityComparer<BlockPicture?>
    {
        public bool Equals(BlockPicture? x, BlockPicture? y) =>
            x is not null && y is not null && x.Png.SequenceEqual(y.Png) && x.PasteWidth == y.PasteWidth && x.PasteHeight == y.PasteHeight;

        public int GetHashCode(BlockPicture? obj) => 0;
    }

    /// <summary>
    /// A capture page that answers like capture.html: <c>rendered</c> with <see cref="Drawn"/>, <c>shown</c> with a 30 x 12 box
    /// (or none at <see cref="NoBoxAt"/>), and a capture whose PNG names its step. <see cref="Noise"/> sends a ready, a malformed
    /// message and answers of another seq, index and step first.
    /// </summary>
    private sealed class FakePage : ICaptureSurfaceView
    {
        private readonly Channel<string> _out = Channel.CreateUnbounded<string>();

        public bool[] Drawn { get; set; } = [];

        public bool Noise { get; init; }

        public bool Silent { get; init; }

        public int NoBoxAt { get; init; } = -1;

        public long RefuseStep { get; init; } = -1;

        public Exception? CaptureFailure { get; init; }

        public Action<long>? OnCapture { get; init; }

        public List<string> Posted { get; } = [];

        public List<(double Width, double Height)> Sizes { get; } = [];

        public List<CaptureShot> Shots { get; } = [];

        public byte[] PngOf(long step) => [0x89, (byte)step];

        public Task PostAsync(string json, CancellationToken cancellationToken)
        {
            Posted.Add(json);
            if (Silent) return Task.CompletedTask;
            JsonElement root = JsonDocument.Parse(json).RootElement;
            long seq = root.GetProperty("seq").GetInt64();
            if (Noise)
            {
                _out.Writer.TryWrite("""{"type":"ready"}""");
                _out.Writer.TryWrite("{");
            }

            if (root.GetProperty("type").GetString() == "render")
            {
                if (Noise) _out.Writer.TryWrite($$"""{"type":"rendered","seq":{{seq + 100}},"blocks":[],"neededWidth":1,"neededHeight":1}""");
                string drawn = string.Join(",", Drawn.Select(d => d ? "true" : "false"));
                _out.Writer.TryWrite($$"""{"type":"rendered","seq":{{seq}},"blocks":[{{drawn}}],"neededWidth":900,"neededHeight":300}""");
            }
            else
            {
                int index = root.GetProperty("index").GetInt32();
                long step = root.GetProperty("step").GetInt64();
                if (Noise) _out.Writer.TryWrite($$"""{"type":"shown","seq":{{seq}},"index":{{index}},"step":{{step + 1}},"box":{"x":1,"y":1,"width":1,"height":1},"viewportWidth":900,"viewportHeight":300}""");
                string box = index == NoBoxAt ? "null" : """{"x":16,"y":16,"width":30.4,"height":11.6}""";
                _out.Writer.TryWrite($$"""{"type":"shown","seq":{{seq}},"index":{{index}},"step":{{step}},"box":{{box}},"viewportWidth":900,"viewportHeight":300}""");
            }

            return Task.CompletedTask;
        }

        public async Task<string> ReceiveAsync(CancellationToken cancellationToken) => await _out.Reader.ReadAsync(cancellationToken);

        public Task ResizeAsync(double cssWidth, double cssHeight, CancellationToken cancellationToken)
        {
            Sizes.Add((cssWidth, cssHeight));
            return Task.CompletedTask;
        }

        public Task<byte[]?> CaptureAsync(CaptureShot shot, CancellationToken cancellationToken)
        {
            Shots.Add(shot);
            OnCapture?.Invoke(shot.Step);
            if (CaptureFailure is { } failure) return Task.FromException<byte[]?>(failure);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(shot.Step == RefuseStep ? null : (byte[]?)PngOf(shot.Step));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Folio.Core.Export;

/// <summary>One block for the capture surface to draw (folio-5ct): what the editor page's preview drew it from.</summary>
/// <param name="Kind"><c>math</c>, <c>mermaid</c>, <c>vega</c> or <c>map</c>.</param>
/// <param name="Source">The TeX of a formula (no dollars), or the fence text of a diagram, chart or map.</param>
/// <param name="Display">Display math; false for inline math.</param>
/// <param name="Language">The fence language of a chart or map, or null.</param>
public sealed record CaptureBlockInput(string Kind, string Source, bool Display, string? Language = null);

/// <summary>What the host asks a capture of: block <c>Box</c> (viewport CSS pixels) of a page <c>ViewportWidth</c> x
/// <c>ViewportHeight</c> CSS pixels that shows the marker of <c>Step</c>.</summary>
/// <param name="Box">The block's rectangle.</param>
/// <param name="ViewportWidth">The page's <c>innerWidth</c> when it measured the box.</param>
/// <param name="ViewportHeight">The page's <c>innerHeight</c>.</param>
/// <param name="Step">The step whose marker colour the capture must show.</param>
public sealed record CaptureShot(BlockPictureBox Box, double ViewportWidth, double ViewportHeight, long Step);

/// <summary>
/// The capture surface as the driver sees it (folio-5ct, ADR 0621 second amendment): a page that is never on screen, which
/// draws blocks in the light theme (capture.html), takes JSON messages and answers with JSON messages, can be sized, and can be
/// captured. The shell implements it with a WebView2 in a window off every monitor; tests with fakes.
/// </summary>
public interface ICaptureSurfaceView : IAsyncDisposable
{
    /// <summary>Posts one message (JSON) to the page.</summary>
    Task PostAsync(string json, CancellationToken cancellationToken);

    /// <summary>The next message the page sent (JSON), in order; only messages from the capture page itself.</summary>
    Task<string> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>Sizes the page's viewport to about <paramref name="cssWidth"/> x <paramref name="cssHeight"/> CSS pixels, within
    /// the surface's caps (a block that still does not fit is cut off and gives no picture).</summary>
    Task ResizeAsync(double cssWidth, double cssHeight, CancellationToken cancellationToken);

    /// <summary>
    /// Captures the page and cuts <paramref name="shot"/>'s box as a PNG within <see cref="BlockPictureLimits"/>; null when the
    /// capture does not show <paramref name="shot"/>'s marker (an earlier frame, a surface that does not draw), the box is not
    /// wholly in it, or it is over the caps. Throws when there is nothing to capture.
    /// </summary>
    Task<byte[]?> CaptureAsync(CaptureShot shot, CancellationToken cancellationToken);
}

/// <summary>
/// The marker square of the capture page (folio-5ct): its colour per step, and the test of a captured pixel against it. The
/// palette is the page's (<c>src/capture/marker.ts</c>): change both together.
/// </summary>
public static class CaptureMarker
{
    /// <summary>The marker's size, CSS pixels, at the page's top left.</summary>
    public const double Size = 8;

    /// <summary>How far each channel of a captured pixel may be from the step's colour (colour management, scaling).</summary>
    public const int Tolerance = 40;

    private static readonly (byte R, byte G, byte B)[] Palette =
    [
        (230, 25, 75),
        (60, 180, 75),
        (0, 130, 200),
        (245, 130, 48),
        (145, 30, 180),
        (70, 240, 240),
        (240, 50, 230),
        (128, 128, 0),
    ];

    /// <summary>The colour of <paramref name="step"/>.</summary>
    public static (byte R, byte G, byte B) ColorOf(long step)
    {
        int n = Palette.Length;
        return Palette[(int)(((step % n) + n) % n)];
    }

    /// <summary>True when a pixel <paramref name="r"/>, <paramref name="g"/>, <paramref name="b"/> shows the colour of
    /// <paramref name="step"/>: each channel within <see cref="Tolerance"/> (palette entries are more than twice that apart).</summary>
    public static bool Matches(byte r, byte g, byte b, long step)
    {
        (byte R, byte G, byte B) want = ColorOf(step);
        return Distance(r, g, b, want) <= Tolerance;
    }

    private static int Distance(byte r, byte g, byte b, (byte R, byte G, byte B) c) =>
        Math.Max(Math.Abs(r - c.R), Math.Max(Math.Abs(g - c.G), Math.Abs(b - c.B)));
}

/// <summary>What the capture page answered (one of the records below).</summary>
public abstract record CaptureSurfaceAnswer;

/// <summary>The page has loaded and listens.</summary>
public sealed record CaptureReadyAnswer : CaptureSurfaceAnswer;

/// <summary>Render <paramref name="Seq"/> is drawn.</summary>
/// <param name="Seq">The render's number.</param>
/// <param name="Blocks">Per block: drawn (true) or not (the block keeps its source).</param>
/// <param name="NeededWidth">The viewport that holds every block shown alone, CSS pixels.</param>
/// <param name="NeededHeight">Its height.</param>
public sealed record CaptureRenderedAnswer(long Seq, IReadOnlyList<bool> Blocks, double NeededWidth, double NeededHeight) : CaptureSurfaceAnswer;

/// <summary>Block <paramref name="Index"/> of render <paramref name="Seq"/> is shown alone with the marker of <paramref name="Step"/>.</summary>
/// <param name="Seq">The render's number.</param>
/// <param name="Index">The block.</param>
/// <param name="Step">The marker step.</param>
/// <param name="Box">The block's rectangle, viewport CSS pixels; null when it draws nothing.</param>
/// <param name="ViewportWidth">The page's <c>innerWidth</c>.</param>
/// <param name="ViewportHeight">The page's <c>innerHeight</c>.</param>
public sealed record CaptureShownAnswer(long Seq, int Index, long Step, BlockPictureBox? Box, double ViewportWidth, double ViewportHeight) : CaptureSurfaceAnswer;

/// <summary>
/// The JSON messages between the host and the capture page (folio-5ct; the page's side is <c>src/capture/protocol.ts</c>).
/// The page's answers are checked here: anything malformed is null and ignored.
/// </summary>
public static class CaptureSurfaceMessages
{
    /// <summary>The most blocks of one render.</summary>
    public const int MaxBlocks = BlockPictureLimits.MaxBlocks;

    /// <summary><c>render</c>: draw <paramref name="blocks"/> (at most <see cref="MaxBlocks"/>) in a text column
    /// <paramref name="contentWidth"/> CSS pixels wide (null: the page's default).</summary>
    public static string Render(long seq, double? contentWidth, IReadOnlyList<CaptureBlockInput> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        if (blocks.Count > MaxBlocks) throw new ArgumentException($"At most {MaxBlocks} blocks.", nameof(blocks));
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("type", "render");
            json.WriteNumber("seq", seq);
            if (contentWidth is { } width && double.IsFinite(width) && width >= 1)
            {
                json.WriteNumber("contentWidth", Math.Min(width, 16384));
            }

            json.WriteStartArray("blocks");
            foreach (CaptureBlockInput block in blocks)
            {
                json.WriteStartObject();
                json.WriteString("kind", block.Kind);
                json.WriteString("source", block.Source);
                json.WriteBoolean("display", block.Display);
                if (block.Language is { } language) json.WriteString("language", language);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary><c>show</c>: show block <paramref name="index"/> of render <paramref name="seq"/> alone, marker of <paramref name="step"/>.</summary>
    public static string Show(long seq, int index, long step) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"type":"show","seq":{{seq}},"index":{{index}},"step":{{step}}}""");

    /// <summary>The page's message, or null when it is malformed or of an unknown type.</summary>
    public static CaptureSurfaceAnswer? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 1_000_000) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out JsonElement type) || type.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return type.GetString() switch
            {
                "ready" => new CaptureReadyAnswer(),
                "rendered" => ParseRendered(root),
                "shown" => ParseShown(root),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CaptureRenderedAnswer? ParseRendered(JsonElement root)
    {
        if (Integer(root, "seq") is not { } seq || Number(root, "neededWidth") is not { } width || Number(root, "neededHeight") is not { } height
            || !root.TryGetProperty("blocks", out JsonElement blocks) || blocks.ValueKind != JsonValueKind.Array || blocks.GetArrayLength() > MaxBlocks)
        {
            return null;
        }

        var drawn = new List<bool>();
        foreach (JsonElement b in blocks.EnumerateArray())
        {
            if (b.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            drawn.Add(b.GetBoolean());
        }

        return new CaptureRenderedAnswer(seq, drawn, width, height);
    }

    private static CaptureShownAnswer? ParseShown(JsonElement root)
    {
        if (Integer(root, "seq") is not { } seq || Integer(root, "index") is not { } index || index >= MaxBlocks || Integer(root, "step") is not { } step
            || Number(root, "viewportWidth") is not { } vw || Number(root, "viewportHeight") is not { } vh || !root.TryGetProperty("box", out JsonElement box))
        {
            return null;
        }

        BlockPictureBox? rect = null;
        if (box.ValueKind == JsonValueKind.Object)
        {
            if (Number(box, "x", allowNegative: true) is not { } x || Number(box, "y", allowNegative: true) is not { } y || Number(box, "width") is not { } w || Number(box, "height") is not { } h)
            {
                return null;
            }

            rect = new BlockPictureBox(x, y, w, h);
        }
        else if (box.ValueKind != JsonValueKind.Null)
        {
            return null;
        }

        return new CaptureShownAnswer(seq, (int)index, step, rect, vw, vh);
    }

    private static long? Integer(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out long v) && v >= 0 ? v : null;

    private static double? Number(JsonElement root, string name, bool allowNegative = false) =>
        root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double v) && double.IsFinite(v)
            && (allowNegative || v >= 0) && Math.Abs(v) <= 1_000_000
            ? v
            : null;
}

/// <summary>How a <see cref="CaptureSurfaceDriver.RenderAsync"/> ended.</summary>
/// <param name="Pictures">One entry per block asked for: its picture, or null (the block keeps its source).</param>
/// <param name="Completed">False when the time ran out (or the copy was cancelled) before every block was tried.</param>
public sealed record CaptureSurfaceResult(IReadOnlyList<BlockPicture?> Pictures, bool Completed);

/// <summary>
/// Drives one capture surface page (folio-5ct, ADR 0621 second amendment): sends the blocks, sizes the surface to what the page
/// needs, then shows and captures one block at a time. Each capture must show the marker of its own step, so an earlier frame
/// or an undrawn surface never becomes a picture. Window-free; one driver per page (the steps continue across copies), one
/// copy at a time.
/// </summary>
public sealed class CaptureSurfaceDriver
{
    /// <summary>The text column when the editor page gave none (the preview's <c>max-width</c>).</summary>
    public const double DefaultContentWidth = 980;

    /// <summary>Room around the text column and below a block, CSS pixels (the page's <c>STAGE_MARGIN</c> twice).</summary>
    public const double Margin = 32;

    /// <summary>The viewport height before the page said what it needs, CSS pixels.</summary>
    public const double InitialHeight = 600;

    private readonly ICaptureSurfaceView _view;
    private long _seq;
    private long _step;

    public CaptureSurfaceDriver(ICaptureSurfaceView view)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
    }

    /// <summary>
    /// The pictures of <paramref name="blocks"/> (at most <see cref="CaptureSurfaceMessages.MaxBlocks"/>; later ones get none).
    /// When <paramref name="cancellationToken"/> is cancelled the blocks done so far keep their pictures and
    /// <see cref="CaptureSurfaceResult.Completed"/> is false. Other failures of the view (it is gone, the capture failed) throw.
    /// </summary>
    public async Task<CaptureSurfaceResult> RenderAsync(IReadOnlyList<CaptureBlockInput> blocks, double? contentWidth, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var pictures = new BlockPicture?[blocks.Count];
        if (blocks.Count == 0) return new CaptureSurfaceResult(pictures, true);
        int count = Math.Min(blocks.Count, CaptureSurfaceMessages.MaxBlocks);
        double column = contentWidth is { } c && double.IsFinite(c) && c >= 1 ? Math.Min(c, 16384) : DefaultContentWidth;
        try
        {
            long seq = ++_seq;
            await _view.ResizeAsync(column + Margin, InitialHeight, cancellationToken).ConfigureAwait(false);
            await _view.PostAsync(CaptureSurfaceMessages.Render(seq, contentWidth, [.. blocks.Take(count)]), cancellationToken).ConfigureAwait(false);
            CaptureRenderedAnswer rendered = await ReceiveAsync<CaptureRenderedAnswer>(a => a.Seq == seq, cancellationToken).ConfigureAwait(false);
            await _view.ResizeAsync(Math.Max(rendered.NeededWidth, column + Margin), Math.Max(rendered.NeededHeight, Margin), cancellationToken).ConfigureAwait(false);
            for (int i = 0; i < count && i < rendered.Blocks.Count; i++)
            {
                if (!rendered.Blocks[i]) continue;
                long step = ++_step;
                await _view.PostAsync(CaptureSurfaceMessages.Show(seq, i, step), cancellationToken).ConfigureAwait(false);
                int index = i;
                CaptureShownAnswer shown = await ReceiveAsync<CaptureShownAnswer>(a => a.Seq == seq && a.Index == index && a.Step == step, cancellationToken).ConfigureAwait(false);
                if (shown.Box is not { } box) continue;
                byte[]? png = await _view.CaptureAsync(new CaptureShot(box, shown.ViewportWidth, shown.ViewportHeight, step), cancellationToken).ConfigureAwait(false);
                if (png is not null)
                {
                    // The surface draws at 100 % zoom: the box in CSS pixels is the paste size.
                    pictures[i] = new BlockPicture(png, Math.Max(1, (long)Math.Round(box.Width)), Math.Max(1, (long)Math.Round(box.Height)));
                }
            }

            return new CaptureSurfaceResult(pictures, true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new CaptureSurfaceResult(pictures, false);
        }
    }

    private async Task<T> ReceiveAsync<T>(Func<T, bool> wanted, CancellationToken cancellationToken)
        where T : CaptureSurfaceAnswer
    {
        while (true)
        {
            string json = await _view.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (CaptureSurfaceMessages.Parse(json) is T answer && wanted(answer)) return answer;
            // Anything else (ready, an answer to an earlier request the time ran out on, a malformed message) is skipped.
        }
    }
}

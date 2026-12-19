using System.Text.Json;

namespace Folio.Core.Preview;

/// <summary>
/// One answer of the print probe (<see cref="UserContentScripts.ReadPrintReadiness"/>, ADR 0849): what the page says about itself.
/// Untrusted: a page can forge it, which only ends the settle early or keeps it to the cap.
/// </summary>
/// <param name="Complete"><c>document.readyState</c> is <c>complete</c>.</param>
/// <param name="PendingImages">Images not yet complete.</param>
/// <param name="FontsLoaded"><c>document.fonts.status</c> is <c>loaded</c>.</param>
/// <param name="Elements">The number of elements.</param>
/// <param name="Width">The root's scroll width (CSS pixels).</param>
/// <param name="Height">The root's scroll height (CSS pixels).</param>
/// <param name="TextLength">The length of the body's text.</param>
public sealed record PrintReadiness(bool Complete, long PendingImages, bool FontsLoaded, long Elements, long Width, long Height, long TextLength)
{
    /// <summary>The largest number believed in an answer; anything above (or negative, or not a whole number) makes it invalid.</summary>
    public const long MaxValue = 1L << 40;

    /// <summary>The page's shape: what must stay the same for the page to count as quiet.</summary>
    public (long Elements, long Width, long Height, long TextLength) Shape => (Elements, Width, Height, TextLength);

    /// <summary>
    /// Reads the probe's JSON (the value of <c>Runtime.evaluate</c> with <c>returnByValue</c>). Null when it is missing, not an
    /// object of exactly the expected fields and types, or a number is negative, fractional or above <see cref="MaxValue"/>.
    /// </summary>
    public static PrintReadiness? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 4096)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !TryString(root, "ready", out string? ready) || !TryString(root, "fonts", out string? fonts)
                || !TryCount(root, "images", out long images) || !TryCount(root, "elements", out long elements)
                || !TryCount(root, "width", out long width) || !TryCount(root, "height", out long height)
                || !TryCount(root, "text", out long text))
            {
                return null;
            }

            return new PrintReadiness(
                string.Equals(ready, "complete", StringComparison.Ordinal), images, string.Equals(fonts, "loaded", StringComparison.Ordinal),
                elements, width, height, text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryString(JsonElement root, string name, out string? value)
    {
        value = root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        return value is not null;
    }

    private static bool TryCount(JsonElement root, string name, out long value)
    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out value) && value >= 0 && value <= MaxValue;
    }
}

/// <summary>Where a settle stands (ADR 0849).</summary>
public enum PrintSettleState
{
    /// <summary>Not finished yet; ask again after <see cref="PrintSettle.SampleInterval"/>.</summary>
    Waiting = 0,

    /// <summary>The current text loaded, nothing is pending and the page's shape was quiet for <see cref="PrintSettle.QuietTime"/>.</summary>
    Settled,

    /// <summary>The cap was reached with the current text loaded but the page still changing or loading: print what is there, and say so.</summary>
    StillChanging,

    /// <summary>The cap was reached while the view was not showing the current text (still loading it): do not print the view.</summary>
    NotLoaded,
}

/// <summary>
/// When a scripted page counts as finished for printing (ADR 0849): pure, fed one sample at a time with the time it was taken.
/// Settled when the view shows the current text, the page says <c>complete</c> with no image or font pending, the host has no
/// request of the view in flight, and the page's shape (elements, scroll size, text length) has stayed the same for
/// <see cref="QuietTime"/>. At <see cref="Limit"/> after the start it ends as <see cref="PrintSettleState.StillChanging"/> or
/// <see cref="PrintSettleState.NotLoaded"/>. Not thread-safe; one per print.
/// </summary>
public sealed class PrintSettle
{
    /// <summary>How often the page is asked.</summary>
    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>How long the page's shape must stay the same.</summary>
    public static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest a print waits for the page.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly DateTimeOffset _start;
    private (long, long, long, long)? _shape;
    private DateTimeOffset _shapeSince;

    /// <summary>Starts a settle at <paramref name="start"/>.</summary>
    public PrintSettle(DateTimeOffset start) => _start = start;

    /// <summary>The state the last <see cref="Observe"/> returned.</summary>
    public PrintSettleState State { get; private set; } = PrintSettleState.Waiting;

    /// <summary>
    /// Takes one sample. <paramref name="currentLoaded"/>: the view has finished loading the current text.
    /// <paramref name="readiness"/>: the probe's answer, or null when there was none or it was not understood (never settled).
    /// <paramref name="requestsInFlight"/>: the view's requests the host is still answering.
    /// </summary>
    public PrintSettleState Observe(DateTimeOffset now, bool currentLoaded, PrintReadiness? readiness, int requestsInFlight)
    {
        if (State != PrintSettleState.Waiting)
        {
            return State;
        }

        bool ready = currentLoaded && readiness is { Complete: true, PendingImages: 0, FontsLoaded: true } && requestsInFlight <= 0;
        if (!currentLoaded || readiness is null)
        {
            _shape = null; // a load in progress or an unreadable answer starts the quiet time again
        }
        else if (_shape != readiness.Shape)
        {
            _shape = readiness.Shape;
            _shapeSince = now;
        }

        if (ready && _shape is not null && now - _shapeSince >= QuietTime)
        {
            return State = PrintSettleState.Settled;
        }

        if (now - _start >= Limit)
        {
            return State = currentLoaded ? PrintSettleState.StillChanging : PrintSettleState.NotLoaded;
        }

        return PrintSettleState.Waiting;
    }
}

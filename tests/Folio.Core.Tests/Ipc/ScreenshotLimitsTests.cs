using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>The screenshot size cap (ADR 0715 amendment): scaled down to fit, never up, aspect kept, PNG bytes inside one pipe frame.</summary>
public sealed class ScreenshotLimitsTests
{
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1, 1)]
    [InlineData(1000, 1150)]
    public void Fit_KeepsSmallCapturesAsTheyAre(int width, int height) =>
        Assert.Equal((width, height), ScreenshotLimits.Fit(width, height));

    [Theory]
    [InlineData(3136, 200)] // long side over the edge cap
    [InlineData(200, 3136)]
    [InlineData(1500, 1500)] // within the edge cap, over the pixel cap
    [InlineData(3840, 2160)]
    public void Fit_ScalesLargeCapturesDownToBothCaps_KeepingTheAspect(int width, int height)
    {
        (int w, int h) = ScreenshotLimits.Fit(width, height);

        Assert.True(Math.Max(w, h) <= ScreenshotLimits.MaxEdge);
        Assert.True((long)w * h <= ScreenshotLimits.MaxPixels);
        Assert.True(w >= 1 && h >= 1);
        Assert.True(w <= width && h <= height);
        double aspect = (double)width / height;
        Assert.InRange((double)w / h, aspect * 0.98, aspect * 1.02);
    }

    [Fact]
    public void Fit_KeepsAtLeastOnePixel_ForAVeryThinCapture() =>
        Assert.Equal((ScreenshotLimits.MaxEdge, 1), ScreenshotLimits.Fit(10_000, 10));

    [Fact]
    public void Fit_UsesTheWholeEdgeCap_ForAWideCapture()
    {
        (int w, _) = ScreenshotLimits.Fit(3136, 400);
        Assert.InRange(w, ScreenshotLimits.MaxEdge - 1, ScreenshotLimits.MaxEdge);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, -1)]
    public void Fit_RefusesEmptySizes(int width, int height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ScreenshotLimits.Fit(width, height));

    [Fact]
    public void Shrink_IsNull_WhenThePngFits() =>
        Assert.Null(ScreenshotLimits.Shrink(1568, 700, ScreenshotLimits.MaxPngBytes));

    [Fact]
    public void Shrink_ScalesByTheByteRatio_WithAMargin()
    {
        (int w, int h) = ScreenshotLimits.Shrink(1568, 700, ScreenshotLimits.MaxPngBytes * 4L)!.Value;

        // sqrt(1/4) * 0.9 = 0.45
        Assert.Equal(705, w);
        Assert.InRange(h, 314, 315);
    }

    [Fact]
    public void Shrink_GivesUp_BelowTheSmallestUsefulSize() =>
        Assert.Null(ScreenshotLimits.Shrink(400, 300, ScreenshotLimits.MaxPngBytes * 100L));

    [Fact]
    public void TheBase64PngFitsOnePipeFrame() =>
        // base64 is 4/3 of the bytes; the tab description and JSON keys take far less than the remaining room.
        Assert.True(((ScreenshotLimits.MaxPngBytes + 2) / 3 * 4) + 16_384 < IpcProtocol.MaxMessageBytes);
}

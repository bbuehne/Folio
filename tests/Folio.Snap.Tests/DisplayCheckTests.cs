using System.Diagnostics;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The display check's decision (folio-8gx.14, ADR 0826) with fake signal and probe readings, the signal's value mapping,
/// and the probe's colour test. The render probe itself is not run here (it shows a window); it runs in Folio.Snap and the UI
/// test fixture.</summary>
public sealed class DisplayCheckTests
{
    private static DisplaySignalReading Signal(DisplaySignal signal) => new(signal, "fake signal");

    private static DisplaySignalReading Signal(string signal) => Signal(Enum.Parse<DisplaySignal>(signal));

    private static ProbeReading Probe(ProbeResult result) => new(result, "fake probe");

    private static ProbeReading Probe(string result) => Probe(Enum.Parse<ProbeResult>(result));

    [Theory]
    [InlineData("On")]
    [InlineData("Dimmed")]
    [InlineData("Unknown")]
    public void ADrawnProbe_LetsTheRunGo_Quietly(string signal)
    {
        DisplayVerdict verdict = DisplayCheck.Decide(Signal(signal), Probe(ProbeResult.Rendered));

        Assert.True(verdict.CanRun);
        Assert.Null(verdict.Message);
    }

    [Fact]
    public void ADrawnProbe_WinsOverADisplayReportedOff_WithANote()
    {
        // A remote session or a runner without a monitor can report the console display off while windows draw fine (CI).
        DisplayVerdict verdict = DisplayCheck.Decide(Signal(DisplaySignal.Off), Probe(ProbeResult.Rendered));

        Assert.True(verdict.CanRun);
        Assert.Contains("goes ahead", verdict.Message, StringComparison.Ordinal);
        Assert.Contains("off (fake signal)", verdict.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Off", "NotRendered")]
    [InlineData("Off", "Failed")]
    [InlineData("Unknown", "NotRendered")]
    [InlineData("Unknown", "Failed")]
    public void AProbeThatDidNotDraw_StopsTheRun_WhenTheDisplayIsOffOrUnknown(string signal, string probe)
    {
        DisplayVerdict verdict = DisplayCheck.Decide(Signal(signal), Probe(probe));

        Assert.False(verdict.CanRun);
        Assert.StartsWith(DisplayCheck.DisplayOffHeadline, verdict.Message, StringComparison.Ordinal);
        Assert.Contains("fake signal", verdict.Message, StringComparison.Ordinal);
        Assert.Contains("fake probe", verdict.Message, StringComparison.Ordinal);
        Assert.Contains("never wakes the display", verdict.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("On", "NotRendered")]
    [InlineData("On", "Failed")]
    [InlineData("Dimmed", "NotRendered")]
    public void AProbeThatDidNotDraw_OnlyWarns_WhenTheDisplayIsOn(string signal, string probe)
    {
        // The probe alone is not trusted to block every UI test (a probe bug would); the tests report what they see.
        DisplayVerdict verdict = DisplayCheck.Decide(Signal(signal), Probe(probe));

        Assert.True(verdict.CanRun);
        Assert.StartsWith("Warning:", verdict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHeadline_IsTheOneTheDocsAndTheFixtureQuote_AndTheExitCodeIsThree()
    {
        Assert.Equal("The display is off/asleep: window tests cannot run; wake the screen and rerun.", DisplayCheck.DisplayOffHeadline);
        Assert.Equal(3, DisplayCheck.DisplayOffExitCode);
    }

    [Theory]
    [InlineData(0u, "Off")]
    [InlineData(1u, "On")]
    [InlineData(2u, "Dimmed")]
    [InlineData(3u, "Unknown")]
    [InlineData(0xFFFFFFFFu, "Unknown")]
    public void TheDocumentedDisplayStateValues_MapToSignals(uint value, string expected)
    {
        Assert.Equal(Enum.Parse<DisplaySignal>(expected), DisplayPowerSignal.FromValue(value).Signal);
    }

    [Fact]
    public void TheRealSignal_AnswersWithinItsTimeout_WithoutThrowing()
    {
        // Registration is read-only. Any answer is accepted (the machine's displays may be on or asleep, CI has none); the test is
        // that the native call works and is bounded.
        var stopwatch = Stopwatch.StartNew();
        DisplaySignalReading reading = DisplayPowerSignal.Read(TimeSpan.FromSeconds(2));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"took {stopwatch.Elapsed}");
        Assert.True(Enum.IsDefined(reading.Signal));
        Assert.False(string.IsNullOrWhiteSpace(reading.Detail));
    }

    [Fact]
    public void ColourShare_CountsExactMatchesOnly_AndIgnoresTheFourthByte()
    {
        const int width = 10;
        const int height = 10;
        byte[] pixels = new byte[width * height * 4];
        for (int p = 0; p < 60; p++)
        {
            (pixels[p * 4], pixels[(p * 4) + 1], pixels[(p * 4) + 2], pixels[(p * 4) + 3]) = (0x7C, 0xB5, 0x23, (byte)p);
        }

        // Off by one in one channel: not the probe colour.
        (pixels[60 * 4], pixels[(60 * 4) + 1], pixels[(60 * 4) + 2]) = (0x7C, 0xB5, 0x24);

        Assert.Equal(0.6, DisplayCheck.ColourShare(pixels, width, height, 0x7C, 0xB5, 0x23), 6);
        Assert.Equal(0.0, DisplayCheck.ColourShare(new byte[width * height * 4], width, height, 0x7C, 0xB5, 0x23));
        Assert.Throws<ArgumentException>(() => DisplayCheck.ColourShare(new byte[8], width, height, 0, 0, 0));
    }
}

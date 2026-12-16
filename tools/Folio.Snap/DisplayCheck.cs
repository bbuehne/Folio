namespace Folio.Snap;

/// <summary>What Windows says about the console display (<c>GUID_CONSOLE_DISPLAY_STATE</c>, <see cref="DisplayPowerSignal"/>).</summary>
internal enum DisplaySignal
{
    /// <summary>No answer (registration failed, or no notification in time).</summary>
    Unknown,

    /// <summary>PowerMonitorOff (0): the display is off (idle power-off, the owner's overnight case).</summary>
    Off,

    /// <summary>PowerMonitorOn (1).</summary>
    On,

    /// <summary>PowerMonitorDim (2): dimmed, still drawing.</summary>
    Dimmed,
}

/// <summary>What the render probe saw (<see cref="RenderProbe"/>).</summary>
internal enum ProbeResult
{
    /// <summary>A fresh WPF window drew its known colour and PrintWindow returned it.</summary>
    Rendered,

    /// <summary>The probe window was shown but its capture never showed the colour within the time allowed.</summary>
    NotRendered,

    /// <summary>The probe could not run at all (an exception creating or capturing the window).</summary>
    Failed,
}

/// <summary>One reading of the signal or the probe, with a line of detail for the log.</summary>
internal sealed record DisplaySignalReading(DisplaySignal Signal, string Detail);

/// <inheritdoc cref="DisplaySignalReading"/>
internal sealed record ProbeReading(ProbeResult Result, string Detail);

/// <summary>The decision: may window tests and captures run, and what to say.</summary>
/// <param name="CanRun">False: stop with <see cref="Message"/> (exit code <see cref="DisplayCheck.DisplayOffExitCode"/>).</param>
/// <param name="Message">One paragraph for the person: the reason and what to do; for a run that goes ahead, a note or null.</param>
internal sealed record DisplayVerdict(bool CanRun, string? Message);

/// <summary>
/// Decides whether window tests and screenshots can run, from the console display state and a render probe (folio-8gx.14,
/// ADR 0826). While the displays sleep, fresh WPF windows are not drawn: menu popups never appear (FlaUI InvokeMenu timeouts) and
/// PrintWindow returns blank images with only the system title bar.
/// <para>Rule: the probe decides, the signal explains. A probe that rendered always lets the run go (a remote session or a
/// virtual machine can report the console display off while windows draw fine; a GitHub-hosted runner has no monitor at all). A
/// probe that did not render (or could not run) stops the run when the signal says the display is off or gives no answer; when
/// the signal says on or dimmed, the probe alone is not trusted to block the run (it would stop every UI test on a probe bug), so
/// the run goes ahead with a warning and the tests report what they see.</para>
/// <para>Nothing here wakes the display, moves the mouse, sends input or takes focus.</para>
/// </summary>
internal static class DisplayCheck
{
    /// <summary>Folio.Snap's exit code for "the display is off or windows are not drawn" (<c>--check-display</c> and a run).</summary>
    public const int DisplayOffExitCode = 3;

    /// <summary>The first sentence of every stop message; the UI test fixture and the docs quote it.</summary>
    public const string DisplayOffHeadline = "The display is off/asleep: window tests cannot run; wake the screen and rerun.";

    /// <summary>Reads the signal and runs the probe (both bounded, about 7 s at most) and decides.</summary>
    public static DisplayVerdict CheckNow() =>
        Decide(DisplayPowerSignal.Read(TimeSpan.FromSeconds(2)), RenderProbe.Run(TimeSpan.FromSeconds(5)));

    public static DisplayVerdict Decide(DisplaySignalReading signal, ProbeReading probe)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(probe);
        string facts = $"Display state: {Describe(signal)}. Render probe: {Describe(probe)}.";

        if (probe.Result == ProbeResult.Rendered)
        {
            return signal.Signal == DisplaySignal.Off
                ? new DisplayVerdict(true, $"Windows report the console display off, but a test window was drawn, so the run goes ahead (a remote or virtual session?). {facts}")
                : new DisplayVerdict(true, null);
        }

        if (signal.Signal is DisplaySignal.Off or DisplaySignal.Unknown)
        {
            return new DisplayVerdict(
                false,
                $"{DisplayOffHeadline} A fresh test window was not drawn, so menus would never open and screenshots would be blank. {facts} " +
                "Nothing was run. This check never wakes the display itself.");
        }

        return new DisplayVerdict(
            true,
            $"Warning: the display is on but the render probe did not see its test window drawn; going ahead, failures below may come from that. {facts}");
    }

    private static string Describe(DisplaySignalReading signal) =>
        $"{signal.Signal.ToString().ToLowerInvariant()} ({signal.Detail})";

    private static string Describe(ProbeReading probe) => probe.Result switch
    {
        ProbeResult.Rendered => $"drawn ({probe.Detail})",
        ProbeResult.NotRendered => $"not drawn ({probe.Detail})",
        _ => $"could not run ({probe.Detail})",
    };

    /// <summary>
    /// The share of pixels in a 32-bit BGRx capture that are exactly <paramref name="blue"/>, <paramref name="green"/>,
    /// <paramref name="red"/> (the fourth byte is ignored). The probe window is one flat colour, so a drawn capture is almost all of
    /// it; a capture of an undrawn window is black, white or the title bar.
    /// </summary>
    public static double ColourShare(ReadOnlySpan<byte> pixels, int width, int height, byte blue, byte green, byte red)
    {
        if (width <= 0 || height <= 0 || pixels.Length < (long)width * height * 4)
        {
            throw new ArgumentException("The pixel buffer does not match the image size.", nameof(pixels));
        }

        long matches = 0;
        long count = (long)width * height;
        for (long i = 0; i < count; i++)
        {
            int o = (int)(i * 4);
            if (pixels[o] == blue && pixels[o + 1] == green && pixels[o + 2] == red)
            {
                matches++;
            }
        }

        return (double)matches / count;
    }

    /// <summary>Share of the probe colour at or above which the probe counts as drawn.</summary>
    public const double DrawnShare = 0.5;
}

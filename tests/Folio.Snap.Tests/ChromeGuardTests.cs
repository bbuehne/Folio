using Folio.Core.Ipc;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The reject, retry once, then fail rule for captures without WPF chrome (folio-b21), with fake captures.</summary>
public sealed class ChromeGuardTests
{
    private static readonly ChromeVerdict Blank = new(true, 1, "flat band");
    private static readonly ChromeVerdict Fine = new(false, 700, "has chrome");

    private readonly List<string> _log = [];
    private readonly List<(string Path, int Attempt)> _rejected = [];
    private int _captures;
    private int _retryWaits;

    private Task<AutomationCaptured> Capture() => Task.FromResult(new AutomationCaptured($@"C:\cap\{++_captures}.png", 100, 100, true));

    private Task<AutomationCaptured> Take(params ChromeVerdict[] verdicts) =>
        ChromeGuard.TakeAsync(
            "shot 's' (light)",
            Capture,
            captured => verdicts[int.Parse(Path.GetFileNameWithoutExtension(captured.Path), System.Globalization.CultureInfo.InvariantCulture) - 1],
            (captured, attempt) =>
            {
                _rejected.Add((captured.Path, attempt));
                return $@"C:\rejected\{attempt}.png";
            },
            () =>
            {
                _retryWaits++;
                return Task.CompletedTask;
            },
            _log.Add);

    [Fact]
    public async Task AGoodFirstCapture_IsReturned_WithoutARetry()
    {
        AutomationCaptured result = await Take(Fine);

        Assert.Equal(@"C:\cap\1.png", result.Path);
        Assert.Equal(1, _captures);
        Assert.Equal(0, _retryWaits);
        Assert.Empty(_rejected);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task ABlankFirstCapture_IsRejected_AndTheRetryIsUsed()
    {
        AutomationCaptured result = await Take(Blank, Fine);

        Assert.Equal(@"C:\cap\2.png", result.Path);
        Assert.Equal(2, _captures);
        Assert.Equal(1, _retryWaits);
        Assert.Equal([(@"C:\cap\1.png", 1)], _rejected);
        Assert.Contains(_log, l => l.Contains("capture 1 has no WPF chrome (flat band)", StringComparison.Ordinal));
        Assert.Contains(_log, l => l.Contains(@"the blank first capture is kept at C:\rejected\1.png", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoBlankCaptures_FailWithAClearMessage_NamingBothRejectedImages_AndAreNeverReturned()
    {
        SnapException ex = await Assert.ThrowsAsync<SnapException>(() => Take(Blank, Blank));

        Assert.Equal(2, _captures);
        Assert.Equal(1, _retryWaits);
        Assert.Equal([(@"C:\cap\1.png", 1), (@"C:\cap\2.png", 2)], _rejected);
        Assert.Contains("shot 's' (light): both captures show no WPF chrome", ex.Message, StringComparison.Ordinal);
        Assert.Contains("flat band", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was saved", ex.Message, StringComparison.Ordinal);
        Assert.Contains(@"C:\rejected\1.png and C:\rejected\2.png", ex.Message, StringComparison.Ordinal);
        Assert.Contains("FOLIO_TEST_MONITOR", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACaptureFailure_PropagatesWithoutRetry()
    {
        var failing = Assert.ThrowsAsync<SnapException>(() => ChromeGuard.TakeAsync(
            "shot 's'", () => throw new SnapException("capture: Folio refused"), _ => Fine, (_, _) => "x", () => Task.CompletedTask, _log.Add));

        Assert.Equal("capture: Folio refused", (await failing).Message);
        Assert.Empty(_log);
    }
}

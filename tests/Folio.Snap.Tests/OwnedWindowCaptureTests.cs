using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.Core.Ipc;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>
/// The capture rule for owned windows and dialogs (captureWindow shots, the restore notice) with real PNG files and no Folio
/// process (folio-fwz): a capture blank below its title bar is renamed out of the way, retried once and then fails the shot, so
/// nothing is left for the caller to save.
/// </summary>
public sealed class OwnedWindowCaptureTests : IDisposable
{
    private const int Width = 400;
    private const int Height = 300;
    private const double Scale = 1.5;

    private readonly string _captures = Path.Combine(Path.GetTempPath(), "folio-snap-owned-tests", Guid.NewGuid().ToString("N"));
    private readonly string _output;
    private readonly List<string> _log = [];
    private int _captureCount;

    public OwnedWindowCaptureTests()
    {
        _output = Path.Combine(_captures, "out");
        Directory.CreateDirectory(_output);
    }

    public void Dispose() => Directory.Delete(_captures, recursive: true);

    [Fact]
    public async Task TwoCapturesWithOnlyATitleBar_FailTheShot_AndNothingIsWritten()
    {
        SnapException failure = await Assert.ThrowsAsync<SnapException>(() => TakeAndSave(TitleBarOnly, TitleBarOnly));

        Assert.Contains("both captures show no content", failure.Message, StringComparison.Ordinal);
        Assert.Contains("below its title bar", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was saved", failure.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(_output));
        Assert.True(File.Exists(Path.Combine(_captures, "rejected-settings-integration-1.png")));
        Assert.True(File.Exists(Path.Combine(_captures, "rejected-settings-integration-2.png")));
        Assert.False(File.Exists(Path.Combine(_captures, "capture-1.png")));
        Assert.False(File.Exists(Path.Combine(_captures, "capture-2.png")));
    }

    [Fact]
    public async Task ABlankFirstCapture_IsReplacedByARealRetry_WhichIsSaved()
    {
        string saved = await TakeAndSave(TitleBarOnly, WithContent);

        Assert.Equal(Path.Combine(_output, "settings-integration-light.png"), saved);
        Assert.True(File.Exists(saved));
        Assert.True(File.Exists(Path.Combine(_captures, "rejected-settings-integration-1.png")));
        Assert.Contains(_log, l => l.Contains("capture 1 has no content", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnAllBlackCapture_LikeQuickOpenWhileTheDisplaysSlept_IsRejected_EvenWithTheScaleUnknown()
    {
        await Assert.ThrowsAsync<SnapException>(() => TakeAndSave(Black, Black, scale: null));

        Assert.Empty(Directory.EnumerateFiles(_output));
    }

    /// <summary>Runs the rule, then saves the accepted capture the way SnapRunner does (a move into the output folder).</summary>
    private async Task<string> TakeAndSave(Func<byte[]> first, Func<byte[]> second, double? scale = Scale)
    {
        Func<byte[]>[] images = [first, second];
        AutomationCaptured captured = await SnapRunner.TakeOwnedWindowCheckedAsync(
            "shot 'settings-integration' (light)",
            "settings-integration",
            () =>
            {
                string path = Path.Combine(_captures, $"capture-{++_captureCount}.png");
                WritePng(path, images[_captureCount - 1]());
                return Task.FromResult(new AutomationCaptured(path, Width, Height, true));
            },
            () => scale,
            () => Task.CompletedTask,
            _log.Add);

        string target = Path.Combine(_output, "settings-integration-light.png");
        File.Move(captured.Path, target);
        return target;
    }

    private static byte[] Solid(byte value)
    {
        byte[] pixels = new byte[Width * Height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (value, value, value, 255);
        }

        return pixels;
    }

    private static byte[] Black() => Solid(0);

    /// <summary>White with a colourful title bar in the top 30 DIPs (more distinct colours than the threshold by itself).</summary>
    private static byte[] TitleBarOnly()
    {
        byte[] pixels = Solid(255);
        for (int y = 4; y < (int)(30 * Scale); y++)
        {
            for (int x = 8; x < Width - 8; x++)
            {
                byte v = (byte)((x * 3 + y * 17) % 200);
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (v, v, (byte)(v + 20));
            }
        }

        return pixels;
    }

    private static byte[] WithContent()
    {
        byte[] pixels = TitleBarOnly();
        for (int y = Height / 2; y < Height - 10; y++)
        {
            for (int x = 20; x < Width - 20; x++)
            {
                byte v = (byte)((x * 7 + y * 13) % 256);
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (v, (byte)(255 - v), (byte)(v / 2));
            }
        }

        return pixels;
    }

    private static void WritePng(string path, byte[] bgra)
    {
        BitmapSource source = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, bgra, Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}

using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The blank-chrome check (folio-b21) on synthetic bitmaps, and a guard that it accepts every committed screenshot.</summary>
public sealed class ChromeCheckTests
{
    private const int Width = 600;
    private const int Height = 400;
    private const double Scale = 1.5;

    /// <summary>A Bgra buffer filled with one colour.</summary>
    private static byte[] Solid(byte b, byte g, byte r)
    {
        byte[] pixels = new byte[Width * Height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255);
        }

        return pixels;
    }

    private static void Fill(byte[] pixels, int x0, int y0, int x1, int y1, byte b, byte g, byte r)
    {
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (b, g, r);
            }
        }
    }

    /// <summary>Menu-like content in the band: pixels in many different grays and colours.</summary>
    private static void AddChrome(byte[] pixels)
    {
        int top = (int)(ChromeCheck.BandTopDip * Scale);
        int bottom = (int)(ChromeCheck.BandBottomDip * Scale);
        for (int y = top + 4; y < bottom - 4; y++)
        {
            for (int x = 10; x < Width - 10; x++)
            {
                byte v = (byte)((x * 7 + y * 13) % 256);
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (v, (byte)(255 - v), (byte)(v / 2));
            }
        }
    }

    [Fact]
    public void AllWhiteCapture_IsBlank()
    {
        ChromeVerdict verdict = ChromeCheck.Inspect(Solid(255, 255, 255), Width, Height, Scale);

        Assert.True(verdict.IsBlank);
        Assert.Equal(1, verdict.DistinctColours);
        Assert.Contains("only 1 distinct colours", verdict.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void WhiteChromeWithBlackBlocks_LikeTheIncident_IsBlank()
    {
        byte[] pixels = Solid(255, 255, 255);
        int top = (int)(ChromeCheck.BandTopDip * Scale);
        Fill(pixels, Width - 120, top, Width, top + 40, 0, 0, 0); // black block top right
        Fill(pixels, 0, Height - 30, Width, Height, 0, 0, 0);     // black block at the bottom

        ChromeVerdict verdict = ChromeCheck.Inspect(pixels, Width, Height, Scale);

        Assert.True(verdict.IsBlank);
        Assert.Equal(2, verdict.DistinctColours);
    }

    [Fact]
    public void AnAllBlackCapture_IsBlank()
    {
        Assert.True(ChromeCheck.Inspect(Solid(0, 0, 0), Width, Height, Scale).IsBlank);
    }

    [Fact]
    public void ChromeWithManyColoursInTheBand_IsNotBlank()
    {
        byte[] pixels = Solid(250, 250, 250);
        AddChrome(pixels);

        ChromeVerdict verdict = ChromeCheck.Inspect(pixels, Width, Height, Scale);

        Assert.False(verdict.IsBlank);
        Assert.True(verdict.DistinctColours >= ChromeCheck.MinDistinctColours);
    }

    [Fact]
    public void AFlatBandBelowAnIntactTitleBar_IsStillBlank()
    {
        // The title bar is drawn by the system and survives a failed WPF render: colour above the band must not hide a flat band.
        byte[] pixels = Solid(255, 255, 255);
        for (int y = 0; y < (int)(ChromeCheck.BandTopDip * Scale) - 1; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                byte v = (byte)((x * 5 + y * 11) % 256);
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (v, v, v);
            }
        }

        Assert.True(ChromeCheck.Inspect(pixels, Width, Height, Scale).IsBlank);
    }

    [Fact]
    public void JustBelowAndAtTheThreshold_AreDecidedByTheDistinctColourCount()
    {
        foreach ((int colours, bool blank) in new[] { (ChromeCheck.MinDistinctColours - 1, true), (ChromeCheck.MinDistinctColours, false) })
        {
            byte[] pixels = Solid(255, 255, 255);
            int top = (int)Math.Round(ChromeCheck.BandTopDip * Scale);
            // colours - 1 extra colours besides white, one pixel each.
            for (int k = 0; k < colours - 1; k++)
            {
                int i = ((top + 2) * Width + 5 + k) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)k, 10, 20);
            }

            ChromeVerdict verdict = ChromeCheck.Inspect(pixels, Width, Height, Scale);

            Assert.Equal(blank, verdict.IsBlank);
        }
    }

    [Fact]
    public void ADifferentFourthByte_DoesNotCountAsAnotherColour()
    {
        byte[] pixels = Solid(255, 255, 255);
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(i % 251);
        }

        Assert.Equal(1, ChromeCheck.Inspect(pixels, Width, Height, Scale).DistinctColours);
    }

    [Fact]
    public void AnImageTooSmallForTheBand_IsNotJudged()
    {
        byte[] pixels = new byte[40 * 30 * 4];

        ChromeVerdict verdict = ChromeCheck.Inspect(pixels, 40, 30, 1.0);

        Assert.False(verdict.IsBlank);
        Assert.Contains("not checked", verdict.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void ABufferThatDoesNotMatchTheSize_AndANonPositiveScale_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => ChromeCheck.Inspect(new byte[10], Width, Height, Scale));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChromeCheck.Inspect(Solid(0, 0, 0), Width, Height, 0));
    }

    [Fact]
    public void APngOnDisk_IsDecodedAndJudgedTheSameWay()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-snap-chrome-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string blank = Path.Combine(dir, "blank.png");
            string chrome = Path.Combine(dir, "chrome.png");
            WritePng(blank, Solid(255, 255, 255));
            byte[] withChrome = Solid(250, 250, 250);
            AddChrome(withChrome);
            WritePng(chrome, withChrome);

            Assert.True(ChromeCheck.InspectFile(blank, Scale).IsBlank);
            Assert.False(ChromeCheck.InspectFile(chrome, Scale).IsBlank);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void EveryCommittedMainWindowScreenshot_HasChrome()
    {
        string shots = Path.Combine(RepoRoot(), "docs", "screenshots");
        // Dialogs and owned windows (restore notice, settings, Quick Open) have a different layout: not main-window captures.
        string[] files = [.. Directory.EnumerateFiles(shots, "*.png", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith("restore-notice", StringComparison.Ordinal)
                && !Path.GetFileName(f).StartsWith("settings", StringComparison.Ordinal)
                && !Path.GetFileName(f).StartsWith("quick-open", StringComparison.Ordinal))];
        Assert.NotEmpty(files);

        foreach (string file in files)
        {
            // 1.48 is the committed gate screenshots' device pixels per DIP (1898 px for 1280 DIP).
            ChromeVerdict verdict = ChromeCheck.InspectFile(file, 1.48);
            Assert.False(verdict.IsBlank, $"{file}: {verdict.Description}");
        }
    }

    [Fact]
    public void WholeImage_AllWhiteAndAllBlack_AreBlank_AndTheThresholdDecides()
    {
        Assert.True(ChromeCheck.InspectWhole(Solid(255, 255, 255), Width, Height).IsBlank);
        Assert.True(ChromeCheck.InspectWhole(Solid(0, 0, 0), Width, Height).IsBlank);

        foreach ((int colours, bool blank) in new[] { (ChromeCheck.MinDistinctColours - 1, true), (ChromeCheck.MinDistinctColours, false) })
        {
            byte[] pixels = Solid(255, 255, 255);
            // Content anywhere (here the bottom row, where the main-window band would not look) counts.
            for (int k = 0; k < colours - 1; k++)
            {
                int i = ((Height - 1) * Width + 5 + k) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)k, 10, 20);
            }

            Assert.Equal(blank, ChromeCheck.InspectWhole(pixels, Width, Height).IsBlank);
        }
    }

    [Fact]
    public void WholeImage_WithContent_IsNotBlank_AndABadBufferIsRejected()
    {
        byte[] pixels = Solid(250, 250, 250);
        AddChrome(pixels);

        Assert.False(ChromeCheck.InspectWhole(pixels, Width, Height).IsBlank);
        Assert.Throws<ArgumentException>(() => ChromeCheck.InspectWhole(new byte[10], Width, Height));
    }

    [Fact]
    public void WholeImage_PngOnDisk_IsDecodedAndJudged()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-snap-chrome-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string blank = Path.Combine(dir, "blank.png");
            WritePng(blank, Solid(255, 255, 255));

            Assert.True(ChromeCheck.InspectWholeFile(blank).IsBlank);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void EveryCommittedOwnedWindowScreenshot_IsNotBlank()
    {
        string shots = Path.Combine(RepoRoot(), "docs", "screenshots");
        string[] files = [.. Directory.EnumerateFiles(shots, "*.png", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f).StartsWith("restore-notice", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("settings", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("quick-open", StringComparison.Ordinal))];
        Assert.NotEmpty(files);

        foreach (string file in files)
        {
            ChromeVerdict verdict = ChromeCheck.InspectWholeFile(file);
            Assert.False(verdict.IsBlank, $"{file}: {verdict.Description}");
        }
    }

    private static void WritePng(string path, byte[] bgra)
    {
        BitmapSource source = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, bgra, Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root not found.");
    }
}

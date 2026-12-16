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
    public void OwnedWindow_AllWhiteAndAllBlack_AreBlank_AndTheThresholdDecides()
    {
        Assert.True(ChromeCheck.InspectBelowTitleBar(Solid(255, 255, 255), Width, Height, Scale).IsBlank);
        Assert.True(ChromeCheck.InspectBelowTitleBar(Solid(0, 0, 0), Width, Height, Scale).IsBlank);
        Assert.True(ChromeCheck.InspectBelowTitleBar(Solid(0, 0, 0), Width, Height, null).IsBlank);

        foreach ((int colours, bool blank) in new[] { (ChromeCheck.MinDistinctColours - 1, true), (ChromeCheck.MinDistinctColours, false) })
        {
            byte[] pixels = Solid(255, 255, 255);
            // Content anywhere below the title bar (here the bottom row, where the main-window band would not look) counts.
            for (int k = 0; k < colours - 1; k++)
            {
                int i = ((Height - 1) * Width + 5 + k) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)k, 10, 20);
            }

            Assert.Equal(blank, ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, Scale).IsBlank);
            Assert.Equal(blank, ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, null).IsBlank);
        }
    }

    [Fact]
    public void OwnedWindow_WithContent_IsNotBlank_AndABadBufferOrScaleIsRejected()
    {
        byte[] pixels = Solid(250, 250, 250);
        AddContentBelowTitleBar(pixels);

        Assert.False(ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, Scale).IsBlank);
        Assert.False(ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, null).IsBlank);
        Assert.Throws<ArgumentException>(() => ChromeCheck.InspectBelowTitleBar(new byte[10], Width, Height, Scale));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, 0));
    }

    [Fact]
    public void OwnedWindow_WhiteWithOnlyATitleBar_LikeTheSleepingDisplayIncident_IsBlank()
    {
        // folio-fwz: Settings captured while the displays slept came back white with only the system title bar. The title bar's
        // caption text and buttons have more than the threshold's colours, so a whole-image count accepted it.
        byte[] pixels = TitleBarOnly(Scale);
        Assert.True(WholeImageColours(pixels) >= ChromeCheck.MinDistinctColours, "the synthetic title bar must be colourful enough to fool a whole-image count");

        ChromeVerdict verdict = ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, Scale);

        Assert.True(verdict.IsBlank, verdict.Description);
        Assert.Contains("below its title bar", verdict.Description, StringComparison.Ordinal);
        // Scale unknown: the top third is left out, which still covers the title bar.
        Assert.True(ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, null).IsBlank);
        // At 200 % the title bar is taller; judged at its own scale it is still left out.
        Assert.True(ChromeCheck.InspectBelowTitleBar(TitleBarOnly(2.0), Width, Height, 2.0).IsBlank);
    }

    [Fact]
    public void OwnedWindow_ATitleBarOverRealContent_IsNotBlank()
    {
        byte[] pixels = TitleBarOnly(Scale);
        AddContentBelowTitleBar(pixels);

        Assert.False(ChromeCheck.InspectBelowTitleBar(pixels, Width, Height, Scale).IsBlank);
    }

    [Fact]
    public void OwnedWindow_PngOnDisk_IsDecodedAndJudged()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-snap-chrome-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string blank = Path.Combine(dir, "blank.png");
            WritePng(blank, Solid(255, 255, 255));

            Assert.True(ChromeCheck.InspectBelowTitleBarFile(blank, Scale).IsBlank);
            string titleBarOnly = Path.Combine(dir, "title-bar-only.png");
            WritePng(titleBarOnly, TitleBarOnly(Scale));
            Assert.True(ChromeCheck.InspectBelowTitleBarFile(titleBarOnly, Scale).IsBlank);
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
        // Every captureWindow and dialog shot: Settings, Quick Open, the restore notice, Welcome, the Tab Color dialog.
        string[] files = [.. Directory.EnumerateFiles(shots, "*.png", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f).StartsWith("restore-notice", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("settings", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("quick-open", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("welcome", StringComparison.Ordinal)
                || Path.GetFileName(f).StartsWith("tab-color-dialog", StringComparison.Ordinal))];
        Assert.NotEmpty(files);

        foreach (string file in files)
        {
            // 1.48: the committed screenshots' scale (see above); null: the scale-unknown fallback (top third left out).
            ChromeVerdict verdict = ChromeCheck.InspectBelowTitleBarFile(file, 1.48);
            Assert.False(verdict.IsBlank, $"{file}: {verdict.Description}");
            ChromeVerdict fallback = ChromeCheck.InspectBelowTitleBarFile(file, null);
            Assert.False(fallback.IsBlank, $"{file} (scale unknown): {fallback.Description}");
        }
    }

    /// <summary>A white window with a colourful system title bar (caption text, icon, buttons) in its top 30 DIPs and nothing else.</summary>
    private static byte[] TitleBarOnly(double scale)
    {
        byte[] pixels = Solid(255, 255, 255);
        int bottom = (int)(30 * scale);
        for (int y = 4; y < bottom; y++)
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

    /// <summary>Text-like content in many colours across the lower half of the window.</summary>
    private static void AddContentBelowTitleBar(byte[] pixels)
    {
        for (int y = Height / 2; y < Height - 10; y++)
        {
            for (int x = 20; x < Width - 20; x++)
            {
                byte v = (byte)((x * 7 + y * 13) % 256);
                int i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (v, (byte)(255 - v), (byte)(v / 2));
            }
        }
    }

    private static int WholeImageColours(byte[] pixels)
    {
        var seen = new HashSet<uint>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            seen.Add((uint)(pixels[i] | (pixels[i + 1] << 8) | (pixels[i + 2] << 16)));
        }

        return seen.Count;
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

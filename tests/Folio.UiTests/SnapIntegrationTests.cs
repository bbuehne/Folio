using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Runs the real Folio.Snap.exe against the real Folio.exe (ADR 0113): automation launch, open, theme, render wait,
/// capture, close, quit. Needs a desktop session, like every test in this project.
/// </summary>
public sealed class SnapIntegrationTests : IDisposable
{
    private static readonly TimeSpan SnapTimeout = TimeSpan.FromMinutes(3);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-snap-it", Guid.NewGuid().ToString("N"));

    public SnapIntegrationTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    [Fact]
    public void Snap_WritesNonTrivialLightAndDarkScreenshots()
    {
        string fixture = Path.Combine(FolioApp.RepoRoot, "fixtures", "markdown", "alerts.md");
        byte[] fixtureBefore = File.ReadAllBytes(fixture);
        string manifest = Path.Combine(_root, "tiny.snap.json");
        File.WriteAllText(
            manifest,
            $$"""
            {
              "version": 1,
              "shots": [
                { "name": "doc", "files": [ { "path": {{System.Text.Json.JsonSerializer.Serialize(fixture)}} } ], "viewMode": "raw", "width": 900, "height": 600 },
                { "name": "empty", "width": 640, "height": 400, "themes": ["dark"] }
              ]
            }
            """);
        string output = Path.Combine(_root, "out");

        (int exitCode, string stdout, string stderr) = RunSnap("--exe", FolioApp.LocateExe(), "--out", output, "--manifest", manifest);

        Assert.True(exitCode == 0, $"Folio.Snap exited {exitCode}.{Environment.NewLine}{stdout}{Environment.NewLine}{stderr}");
        Assert.Equal(
            ["doc-dark.png", "doc-light.png", "empty-dark.png"],
            Directory.GetFiles(output).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        ImageStats light = Measure(Path.Combine(output, "doc-light.png"));
        ImageStats dark = Measure(Path.Combine(output, "doc-dark.png"));
        ImageStats empty = Measure(Path.Combine(output, "empty-dark.png"));

        foreach (ImageStats image in new[] { light, dark, empty })
        {
            Assert.True(image.DistinctColours > 8, $"{image.Name}: only {image.DistinctColours} colours; the capture looks blank.");
            Assert.False(image.LeftColumnBlack || image.RightColumnBlack || image.BottomRowBlack, $"{image.Name}: an edge is pure black (border not cropped).");
        }

        Assert.True(
            light.MeanBrightness - dark.MeanBrightness > 60,
            $"Light mean brightness {light.MeanBrightness:0.0} should be well above dark {dark.MeanBrightness:0.0}.");
        Assert.True(light.Width > empty.Width, "The 900 DIP window should be wider than the 640 DIP one.");
        Assert.Equal(fixtureBefore, File.ReadAllBytes(fixture));
    }

    [Fact]
    public void Snap_CommandStep_OpensQuickOpen_AndCaptureWindowShotsThatOwnedWindow()
    {
        string fixture = Path.Combine(FolioApp.RepoRoot, "fixtures", "markdown", "alerts.md");
        string manifest = Path.Combine(_root, "quick.snap.json");
        File.WriteAllText(
            manifest,
            $$"""
            {
              "version": 1,
              "shots": [
                { "name": "quick", "files": [ { "path": {{System.Text.Json.JsonSerializer.Serialize(fixture)}} } ], "viewMode": "raw", "width": 1400, "height": 600,
                  "themes": ["light"], "captureWindow": "QuickOpen",
                  "afterLoad": [ { "step": "command", "id": "app.quickOpen" }, { "step": "waitElement", "id": "QuickOpenQuery" } ] }
              ]
            }
            """);
        string output = Path.Combine(_root, "out-quick");

        (int exitCode, string stdout, string stderr) = RunSnap("--exe", FolioApp.LocateExe(), "--out", output, "--manifest", manifest);

        Assert.True(exitCode == 0, $"Folio.Snap exited {exitCode}.{Environment.NewLine}{stdout}{Environment.NewLine}{stderr}");
        string png = Path.Combine(output, "quick-light.png");
        ImageStats quick = Measure(png);
        // Quick Open is a small window of its own: narrower than the 1400 DIP main window (a device pixel is never smaller than a DIP).
        Assert.True(quick.Width < 1400, $"The capture is {quick.Width} px wide; expected Quick Open, not the main window.");
        Assert.True(quick.DistinctColours > 8, $"Only {quick.DistinctColours} colours; the capture looks blank.");
    }

    [Fact]
    public void Snap_CommandStep_FailsClearly_ForAnUnknownCommand()
    {
        string fixture = Path.Combine(FolioApp.RepoRoot, "fixtures", "markdown", "alerts.md");
        string manifest = Path.Combine(_root, "unknown.snap.json");
        File.WriteAllText(
            manifest,
            $$"""
            {
              "version": 1,
              "shots": [
                { "name": "unknown", "files": [ { "path": {{System.Text.Json.JsonSerializer.Serialize(fixture)}} } ], "themes": ["light"],
                  "afterLoad": [ { "step": "command", "id": "no.such.command" } ] }
              ]
            }
            """);

        (int exitCode, string stdout, string stderr) = RunSnap("--exe", FolioApp.LocateExe(), "--out", Path.Combine(_root, "out-unknown"), "--manifest", manifest);

        Assert.True(exitCode == 1, $"Expected exit 1, got {exitCode}.{Environment.NewLine}{stdout}{Environment.NewLine}{stderr}");
        Assert.Contains("afterLoad step 1 (command no.such.command)", stderr, StringComparison.Ordinal);
        Assert.Contains("There is no command 'no.such.command'", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void Snap_FailsClearly_WhenAFileCannotBeOpened()
    {
        string manifest = Path.Combine(_root, "binary.snap.json");
        // A binary file is refused by the shell (SPEC 4): the open step must fail with a message, and Folio must not be left running.
        File.WriteAllText(
            manifest,
            """
            { "version": 1, "shots": [ { "name": "bin", "files": [ { "name": "blob.md", "base64": "iVBORw0KGgoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" } ] } ] }
            """);

        (int exitCode, string stdout, string stderr) = RunSnap("--exe", FolioApp.LocateExe(), "--out", Path.Combine(_root, "out"), "--manifest", manifest);

        Assert.True(exitCode == 1, $"Expected exit 1, got {exitCode}.{Environment.NewLine}{stdout}{Environment.NewLine}{stderr}");
        Assert.Contains("shot 'bin': open window", stderr, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, "out")) && Directory.EnumerateFiles(Path.Combine(_root, "out")).Any());
    }

    [Fact]
    public void Snap_UsageErrors_ExitWithTwo()
    {
        (int exitCode, _, string stderr) = RunSnap("--exe", "Folio.exe");

        Assert.Equal(2, exitCode);
        Assert.Contains("required", stderr, StringComparison.Ordinal);
    }

    private static (int ExitCode, string StdOut, string StdErr) RunSnap(params string[] args)
    {
        var info = new ProcessStartInfo(LocateSnap())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException("Folio.Snap did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(SnapTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Folio.Snap did not finish within {SnapTimeout}.");
        }

        return (process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    private static string LocateSnap()
    {
        string configuration = typeof(SnapIntegrationTests).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "BuildConfiguration").Value!;
        string exe = Path.Combine(FolioApp.RepoRoot, "tools", "Folio.Snap", "bin", configuration, "net10.0-windows", "Folio.Snap.exe");
        return File.Exists(exe)
            ? exe
            : throw new FileNotFoundException($"Folio.Snap.exe was not found at '{exe}'. Build the solution first.");
    }

    private sealed record ImageStats(string Name, int Width, double MeanBrightness, int DistinctColours, bool LeftColumnBlack, bool RightColumnBlack, bool BottomRowBlack);

    private static ImageStats Measure(string path)
    {
        using var bitmap = new Bitmap(path);
        var colours = new HashSet<int>();
        double sum = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                sum += (0.299 * c.R) + (0.587 * c.G) + (0.114 * c.B);
                colours.Add(c.ToArgb());
            }
        }

        bool Black(Color c) => c.R == 0 && c.G == 0 && c.B == 0;
        bool leftBlack = Enumerable.Range(bitmap.Height / 4, bitmap.Height / 2).All(y => Black(bitmap.GetPixel(0, y)));
        bool rightBlack = Enumerable.Range(bitmap.Height / 4, bitmap.Height / 2).All(y => Black(bitmap.GetPixel(bitmap.Width - 1, y)));
        bool bottomBlack = Enumerable.Range(bitmap.Width / 4, bitmap.Width / 2).All(x => Black(bitmap.GetPixel(x, bitmap.Height - 1)));
        return new ImageStats(Path.GetFileName(path), bitmap.Width, sum / (bitmap.Width * bitmap.Height), colours.Count, leftBlack, rightBlack, bottomBlack);
    }
}

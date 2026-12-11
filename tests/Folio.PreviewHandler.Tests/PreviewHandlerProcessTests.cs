using System.Windows.Media;
using Folio.PreviewHandler.Interop;
using Folio.PreviewHandler.Tests.Infrastructure;

// One preview at a time: each test starts a handler process with WebView2 and a test window.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Folio.PreviewHandler.Tests;

/// <summary>
/// The real Folio.PreviewHandler.exe as a COM local server, driven from this process through COM's proxies in the order
/// Explorer uses (Initialize, SetWindow, DoPreview, SetRect, Unload), with an off-screen test window as the pane.
/// </summary>
public sealed class PreviewHandlerProcessTests
{
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(60);
    private static readonly Rect PaneRect = new(0, 0, 900, 700);

    private static readonly Color LightPage = Color.FromRgb(255, 255, 255);
    private static readonly Color DarkPage = Color.FromRgb(30, 30, 30);

    [Fact]
    public void Renders_a_Markdown_stream_in_light_and_dark()
    {
        // The theme follows Windows' app mode (ADR 0736 amendment 2), given here through the handler's test hook.
        foreach ((string theme, bool windowsLight, Color background) in new[] { ("light", true, LightPage), ("dark", false, DarkPage) })
        {
            using HandlerServer server = HandlerServer.Start(windowsLightMode: windowsLight);
            using PaneWindow pane = PaneWindow.Open();
            using HandlerClient client = server.Create();
            string file = TestPaths.CopyFixture(@"markdown\kitchen-sink.md");

            Assert.Equal(HResult.S_OK, client.InitializeWithStream(file));
            Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
            Assert.Equal(HResult.S_OK, client.DoPreview());

            nint window = pane.HandlerWindow();
            Assert.NotEqual(0, window);
            Assert.True(window == client.Window(out int windowHr), $"IOleWindow::GetWindow: 0x{windowHr:X8}");
            Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
            Assert.Equal(0, PaneWindow.Property(window, "Folio.PreviewHandler.Fallback"));
            Assert.Equal((900, 700), PaneWindow.ClientSize(window));

            var image = WaitForDrawn(pane, background);
            Assert.True(PaneWindow.DistinctColours(image) > 20, "The pane should show a rendered document, not a blank page.");
            if (Environment.GetEnvironmentVariable("FOLIO_PREVIEW_SHOTS") is { Length: > 0 } shots)
            {
                PaneWindow.SavePng(image, Path.Combine(shots, $"explorer-preview-{theme}.png"));
            }

            Assert.Equal(HResult.S_OK, client.Unload());
            Assert.True(PaneWindow.WaitUntil(() => pane.HandlerWindow() == 0, TimeSpan.FromSeconds(5)), "Unload must destroy the preview window.");
            Assert.False(server.Process.HasExited);
        }
    }

    [Fact]
    public void Folios_theme_setting_does_not_change_the_preview_which_follows_Windows()
    {
        // Owner decision q17: a dark preview inside a light Explorer looked wrong. Folio's own windows keep the setting.
        foreach ((string settings, bool windowsLight, string theme, Color background) in new[]
        {
            ("""{ "theme": "dark" }""", true, "light", LightPage),
            ("""{ "theme": "light" }""", false, "dark", DarkPage),
        })
        {
            using HandlerServer server = HandlerServer.Start(settings, windowsLightMode: windowsLight);
            using PaneWindow pane = PaneWindow.Open();
            using HandlerClient client = server.Create();
            Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\kitchen-sink.md")));
            Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
            Assert.Equal(HResult.S_OK, client.DoPreview());
            nint window = pane.HandlerWindow();
            Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
            Assert.True(server.WaitForLog($"theme {theme})", TimeSpan.FromSeconds(10)), server.ReadLog());
            var image = WaitForDrawn(pane, background);
            Assert.True(PaneWindow.DistinctColours(image) > 20, "The pane should show a rendered document, not a blank page.");
            Assert.Equal(HResult.S_OK, client.Unload());
        }
    }

    [Fact]
    public void Follows_SetRect_and_previews_again_after_Unload()
    {
        using HandlerServer server = HandlerServer.Start();
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\headings-outline.md")));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, new Rect(0, 0, 400, 300)));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
        nint first = PaneWindow.Property(window, "Folio.PreviewHandler.Rendered");

        // The pane grows: the window and the page follow (no magenta pane background left in the bottom-right corner).
        Assert.Equal(HResult.S_OK, client.SetRect(PaneRect));
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.ClientSize(window) == (900, 700), TimeSpan.FromSeconds(5)));
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.PixelAt(pane.Capture(), 880, 690) != Colors.Magenta, TimeSpan.FromSeconds(10)), "The page must fill the resized pane.");
        Assert.Equal(HResult.S_OK, client.SetRect(new Rect(10, 20, 310, 220)));
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.ClientSize(window) == (300, 200), TimeSpan.FromSeconds(5)));

        // Explorer reuses a handler object for the next file: Unload, Initialize, SetWindow, DoPreview.
        Assert.Equal(HResult.S_OK, client.Unload());
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\alerts.md")));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint second = pane.HandlerWindow();
        Assert.NotEqual(0, second);
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(second, "Folio.PreviewHandler.Rendered") > first, RenderTimeout), server.ReadLog());
    }

    [Fact]
    public void Serves_the_document_folder_images_when_initialized_with_a_file()
    {
        using HandlerServer server = HandlerServer.Start();
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        string folder = Path.GetDirectoryName(TestPaths.TempFile("placeholder.txt", []))!;
        File.WriteAllBytes(Path.Combine(folder, "red.png"), client.Thread.Invoke(() => SolidPng(Colors.Red, 300, 200))); // WPF imaging needs an STA
        string file = Path.Combine(folder, "picture.md");
        File.WriteAllText(file, "![red](red.png)\n\n![remote](https://example.com/remote.png)\n");

        Assert.Equal(HResult.S_OK, client.InitializeWithFile(file));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
        Assert.True(PaneWindow.WaitUntil(() => HasColour(pane.Capture(), Colors.Red), TimeSpan.FromSeconds(10)), "The local image should be drawn.");
        Assert.Equal(HResult.S_OK, client.Unload());
    }

    [Fact]
    public void Shows_notices_for_a_large_a_binary_and_a_missing_file()
    {
        // 64 KiB is the smallest preview limit the setting accepts.
        using HandlerServer server = HandlerServer.Start("""{ "largeFile": { "previewThresholdBytes": 65536 } }""");
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        string large = TestPaths.TempFile("large.md", System.Text.Encoding.UTF8.GetBytes(new string('a', 200 * 1024)));
        string binary = TestPaths.CopyFixture(@"binary\sample.bin");
        string missing = Path.Combine(Path.GetTempPath(), "folio-preview-tests", "missing-" + Guid.NewGuid().ToString("N") + ".md");

        int shown = 0;
        foreach ((string path, bool stream) in new[] { (large, true), (large, false), (binary, true), (missing, false) })
        {
            Assert.Equal(HResult.S_OK, stream ? client.InitializeWithStream(path) : client.InitializeWithFile(path));
            Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
            Assert.Equal(HResult.S_OK, client.DoPreview());
            shown++;
            int expected = shown;
            Assert.True(PaneWindow.WaitUntil(() => CountOf(server.ReadLog(), "shown (notice") >= expected, TimeSpan.FromSeconds(30)), server.ReadLog());
            nint window = pane.HandlerWindow();
            Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
            Assert.Equal(HResult.S_OK, client.Unload());
        }

        Assert.False(server.Process.HasExited);
        Assert.True(File.Exists(large) && new FileInfo(large).Length == 200 * 1024, "The previewed file is never changed.");
    }

    [Fact]
    public void Answers_calls_out_of_order_with_errors_not_crashes()
    {
        using HandlerServer server = HandlerServer.Start();
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        string file = TestPaths.CopyFixture(@"markdown\math.md");

        Assert.Equal(HResult.E_UNEXPECTED, client.DoPreview()); // not initialized
        Assert.Equal(0, client.Window());
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(file));
        Assert.Equal(HResult.AlreadyInitialized, client.InitializeWithStream(file));
        Assert.Equal(HResult.AlreadyInitialized, client.InitializeWithFile(file));
        Assert.Equal(HResult.E_FAIL, client.DoPreview()); // no window yet
        Assert.Equal(HResult.S_OK, client.SetRect(PaneRect));
        Assert.Equal(HResult.S_OK, client.SetBackgroundColor(0x00FFFFFF));
        Assert.Equal(HResult.S_OK, client.Unload());
        Assert.Equal(HResult.S_OK, client.Unload()); // twice is harmless
        Assert.Equal(HResult.S_OK, client.SetFocus()); // nothing to focus
        Assert.False(server.Process.HasExited);
    }

    [Fact]
    public void Shows_a_plain_message_when_the_page_cannot_load()
    {
        string emptyWeb = Path.GetDirectoryName(TestPaths.TempFile("nothing.txt", []))!;
        using HandlerServer server = HandlerServer.Start(webRoot: emptyWeb);
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\alerts.md")));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Fallback") == 1, RenderTimeout), server.ReadLog());
        Assert.Contains("did not load", server.ReadLog(), StringComparison.Ordinal);
        Assert.Equal(HResult.S_OK, client.Unload());
    }

    [Fact]
    public void The_pane_survives_the_handler_process_dying_mid_preview()
    {
        using HandlerServer server = HandlerServer.Start();
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\kitchen-sink.md")));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());

        // What the updater does to processes under current\ (ADR 0706), or a crash: the caller's next call fails cleanly.
        server.Process.Kill();
        Assert.True(server.Process.WaitForExit(10_000));
        int hr = client.SetRect(new Rect(0, 0, 500, 500));
        Assert.True(hr < 0, $"A call to a dead server must fail with an RPC error, got 0x{hr:X8}");
        Assert.True(PaneWindow.WaitUntil(() => pane.HandlerWindow() == 0, TimeSpan.FromSeconds(10)), "The dead process's window goes with it.");
        _ = pane.Capture(); // the pane's own thread still answers

        // A new server (Explorer would start one through LocalServer32) previews again.
        using HandlerServer next = HandlerServer.Start();
        using HandlerClient again = next.Create();
        Assert.Equal(HResult.S_OK, again.InitializeWithStream(TestPaths.CopyFixture(@"markdown\alerts.md")));
        Assert.Equal(HResult.S_OK, again.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, again.DoPreview());
        nint window2 = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window2, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), next.ReadLog());
        Assert.Equal(HResult.S_OK, again.Unload());
    }

    [Fact]
    public void Exits_when_idle_with_no_handler_left()
    {
        // The idle clock starts when the server starts. COM starts a real server for a pending activation, so the object
        // is created at once; here the test starts it, so create the object before the (slower) pane window, and allow
        // enough idle time that a loaded machine cannot let the server exit before the object exists.
        using HandlerServer server = HandlerServer.Start(idleSeconds: 5);
        using (HandlerClient client = server.Create())
        using (PaneWindow pane = PaneWindow.Open())
        {
            Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\alerts.md")));
            Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
            Assert.Equal(HResult.S_OK, client.DoPreview());
            nint window = pane.HandlerWindow();
            Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
            Assert.Equal(HResult.S_OK, client.Unload());
        }

        Assert.True(server.Process.WaitForExit(30_000), "The server should exit once idle with every object released. " + server.ReadLog());
        Assert.Equal(0, server.Process.ExitCode);
    }

    [Fact]
    public void Never_takes_the_foreground()
    {
        nint before = GetForegroundWindow();
        using HandlerServer server = HandlerServer.Start();
        using PaneWindow pane = PaneWindow.Open();
        using HandlerClient client = server.Create();
        Assert.Equal(HResult.S_OK, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\code-blocks.md")));
        Assert.Equal(HResult.S_OK, client.SetWindow(pane.Hwnd, PaneRect));
        Assert.Equal(HResult.S_OK, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
        nint foreground = GetForegroundWindow();
        _ = GetWindowThreadProcessId(foreground, out uint pid);
        Assert.NotEqual((uint)server.Process.Id, pid);
        Assert.NotEqual((uint)Environment.ProcessId, pid);
        Assert.True(before == 0 || foreground == before || pid != (uint)server.Process.Id);
        Assert.Equal(HResult.S_OK, client.Unload());
    }

    [Fact]
    public void At_Low_integrity_renders_reads_the_settings_and_writes_only_to_the_Low_folder()
    {
        // What Explorer does (folio-4x5.18): the server runs with a Low token. Only <data dir>\locallow is labelled Low.
        // The settings file (Medium, read-only to it) sets the smallest preview limit, 64 KiB (default 5 MB): a 200 KB
        // document then gets the too-large notice only if the file was read. Windows dark mode comes through the test hook
        // in CreateProcessAsUser's environment block (the theme no longer comes from settings, ADR 0736 amendment 2).
        using HandlerServer server = HandlerServer.Start("""{ "largeFile": { "previewThresholdBytes": 65536 } }""", lowIntegrity: true, windowsLightMode: false);
        Assert.Equal(0x1000u, LowIntegrity.RidOf(server.Process));
        using PaneWindow pane = PaneWindow.OpenLowIntegrity(); // a Low window, like prevhost's: a Low process cannot parent a window to a Medium one
        using HandlerClient client = server.Create();
        AssertOk(server, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\kitchen-sink.md")));
        AssertOk(server, client.SetWindow(pane.Hwnd, PaneRect));
        AssertOk(server, client.DoPreview());

        nint window = pane.HandlerWindow();
        Assert.NotEqual(0, window);
        _ = GetWindowThreadProcessId(window, out uint owner);
        Assert.Equal((uint)server.Process.Id, owner); // the Low process serves the object, not some other instance
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
        Assert.Equal(0, PaneWindow.Property(window, "Folio.PreviewHandler.Fallback"));
        var image = WaitForDrawn(pane, DarkPage); // dark: the Windows mode hook reached the Low process
        Assert.True(PaneWindow.DistinctColours(image) > 20, "The pane should show a rendered document, not a blank page.");
        Assert.True(server.WaitForLog("shown (markdown, theme dark)", TimeSpan.FromSeconds(10)), server.ReadLog());
        AssertOk(server, client.Unload());

        // The settings file was read at Low: 200 KB is under the 5 MB default but over the 64 KiB from settings.
        string large = TestPaths.TempFile("large.md", System.Text.Encoding.UTF8.GetBytes(new string('a', 200 * 1024)));
        AssertOk(server, client.InitializeWithStream(large));
        AssertOk(server, client.SetWindow(pane.Hwnd, PaneRect));
        AssertOk(server, client.DoPreview());
        window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Rendered") != 0, RenderTimeout), server.ReadLog());
        Assert.True(server.WaitForLog("shown (notice, theme dark)", TimeSpan.FromSeconds(10)), server.ReadLog());
        Assert.DoesNotContain("Settings could not be read", server.ReadLog(), StringComparison.Ordinal);
        Assert.DoesNotContain("The preview stream could not be", server.ReadLog(), StringComparison.Ordinal); // the notice is not a read failure

        Assert.True(server.WaitForLog("integrity Low", TimeSpan.FromSeconds(10)), server.ReadLog());
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(server.HandlerDataDir, "Logs"), "preview-handler-*.log"));
        Assert.True(Directory.Exists(Path.Combine(server.HandlerDataDir, "WebView2", "EBWebView")), "WebView2's user data belongs in the Low folder.");
        Assert.False(Directory.Exists(Path.Combine(server.DataDir, "local")), "Nothing is written to the (Medium) local data folder.");
        Assert.Equal(["settings.json"], Directory.GetFileSystemEntries(Path.Combine(server.DataDir, "roaming")).Select(Path.GetFileName));
        AssertOk(server, client.Unload());
        Assert.False(server.Process.HasExited);
    }

    [Fact]
    public void At_Low_integrity_a_WebView2_start_failure_says_what_failed_and_where_the_log_is()
    {
        // The 0.0.8 failure, reproduced: WebView2's user data folder is one a Low process may not write (Medium label). The
        // pane must not claim the runtime is missing, and must name the log folder.
        using HandlerServer server = HandlerServer.Start(lowIntegrity: true, prepare: dataDir =>
        {
            string userData = Path.Combine(dataDir, "locallow", "PreviewHandler", "WebView2");
            Directory.CreateDirectory(userData);
            LowIntegrity.Label(userData, "medium");
        });
        using PaneWindow pane = PaneWindow.OpenLowIntegrity(); // a Low window, like prevhost's: a Low process cannot parent a window to a Medium one
        using HandlerClient client = server.Create();
        AssertOk(server, client.InitializeWithStream(TestPaths.CopyFixture(@"markdown\alerts.md")));
        AssertOk(server, client.SetWindow(pane.Hwnd, PaneRect));
        AssertOk(server, client.DoPreview());
        nint window = pane.HandlerWindow();
        Assert.True(PaneWindow.WaitUntil(() => PaneWindow.Property(window, "Folio.PreviewHandler.Fallback") == 1, RenderTimeout), server.ReadLog());
        Assert.True(server.WaitForLog("Fallback message shown", TimeSpan.FromSeconds(10)), server.ReadLog());
        string log = server.ReadLog();
        Assert.Contains("Fallback message shown: Folio's preview could not start WebView2", log, StringComparison.Ordinal);
        Assert.Contains($"Details are in the log in {Path.Combine(server.HandlerDataDir, "Logs")}", log, StringComparison.Ordinal);
        Assert.DoesNotContain("not installed", log, StringComparison.Ordinal);
        AssertOk(server, client.Unload());
        Assert.False(server.Process.HasExited);
    }

    private static void AssertOk(HandlerServer server, int hr) =>
        Assert.True(hr == HResult.S_OK, $"0x{hr:X8}; log: {server.ReadLog()}");

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static bool HasColour(System.Windows.Media.Imaging.BitmapSource image, Color colour)
    {
        var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        byte[] pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] == colour.B && pixels[i + 1] == colour.G && pixels[i + 2] == colour.R)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] SolidPng(Color colour, int width, int height)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(colour), null, new System.Windows.Rect(0, 0, width, height));
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    /// <summary>Captures until the top-left corner shows the theme's page colour (the first frames may still be blank).</summary>
    private static System.Windows.Media.Imaging.BitmapSource WaitForDrawn(PaneWindow pane, Color background)
    {
        System.Windows.Media.Imaging.BitmapSource image = pane.Capture();
        PaneWindow.WaitUntil(() =>
        {
            image = pane.Capture();
            return PaneWindow.PixelAt(image, 4, 4) == background && PaneWindow.DistinctColours(image) > 20;
        }, TimeSpan.FromSeconds(20));
        Assert.Equal(background, PaneWindow.PixelAt(image, 4, 4));
        return image;
    }
}

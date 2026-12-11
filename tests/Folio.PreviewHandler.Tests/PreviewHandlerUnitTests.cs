using System.Text;
using System.Text.Json;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.PreviewHandler.Tests.Infrastructure;

namespace Folio.PreviewHandler.Tests;

/// <summary>The handler's pure parts: what it shows for which bytes, the theme, its messages and its command line.</summary>
public sealed class PreviewHandlerUnitTests
{
    private const long Limit = 64 * 1024;

    [Fact]
    public void Text_is_decoded_like_Folio_opens_it()
    {
        Assert.Equal("# Hi\r\n", PreviewContent.FromBytes("# Hi\r\n"u8, Limit, null, null).Text);
        byte[] utf8Bom = [0xEF, 0xBB, 0xBF, .. "caf\u00e9"u8];
        Assert.Equal("caf\u00e9", PreviewContent.FromBytes(utf8Bom, Limit, null, null).Text);
        byte[] utf16 = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("\u65e5\u672c")];
        Assert.Equal("\u65e5\u672c", PreviewContent.FromBytes(utf16, Limit, null, null).Text);
        Assert.Equal(string.Empty, PreviewContent.FromBytes([], Limit, null, null).Text);
    }

    [Fact]
    public void Too_large_and_binary_files_get_a_notice_instead()
    {
        PreviewContent large = PreviewContent.FromBytes(new byte[Limit + 1], Limit, null, null);
        Assert.Null(large.Text);
        Assert.Equal("This file is 64 KB, larger than the preview limit of 64 KB. Open it in Folio to see it.", large.Notice);

        PreviewContent known = PreviewContent.FromBytes([], Limit, 12L * 1024 * 1024 + 300_000, null);
        Assert.Equal("This file is 12.3 MB, larger than the preview limit of 64 KB. Open it in Folio to see it.", known.Notice);

        PreviewContent binary = PreviewContent.FromBytes([0x00, 0x01, 0x02, 0x00, 0xFF, 0x00, 0x00, 0x00], Limit, null, null);
        Assert.Null(binary.Text);
        Assert.Contains("does not look like text", binary.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_is_read_shared_and_never_changed()
    {
        string path = TestPaths.TempFile("doc.md", "# Doc\n"u8.ToArray());
        DateTime written = File.GetLastWriteTimeUtc(path);
        // An agent holding the file open for writing does not stop the preview.
        using (var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            PreviewContent content = PreviewContent.FromFile(path, Limit, CancellationToken.None);
            Assert.Equal("# Doc\n", content.Text);
            Assert.Equal(Path.GetDirectoryName(path), content.Folder);
        }

        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.Equal("# Doc\n"u8.ToArray(), File.ReadAllBytes(path));
    }

    [Fact]
    public void A_missing_or_locked_file_gets_a_notice()
    {
        PreviewContent missing = PreviewContent.FromFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".md"), Limit, CancellationToken.None);
        Assert.StartsWith("Folio could not read this file", missing.Notice, StringComparison.Ordinal);

        string path = TestPaths.TempFile("locked.md", "x"u8.ToArray());
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.StartsWith("Folio could not read this file", PreviewContent.FromFile(path, Limit, CancellationToken.None).Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_large_file_is_refused_by_size_before_reading()
    {
        string path = TestPaths.TempFile("big.md", new byte[Limit * 3]);
        Assert.Equal(PreviewContent.TooLarge(Limit * 3, Limit), PreviewContent.FromFile(path, Limit, CancellationToken.None).Notice);
    }

    [Theory]
    [InlineData(ThemeMode.System, true, false, "light")]
    [InlineData(ThemeMode.System, false, false, "dark")]
    [InlineData(ThemeMode.System, null, false, "light")]
    [InlineData(ThemeMode.Light, false, false, "light")]
    [InlineData(ThemeMode.Dark, true, false, "dark")]
    [InlineData(ThemeMode.Dark, true, true, "highContrast")]
    [InlineData(ThemeMode.Light, true, true, "highContrast")]
    public void The_theme_follows_high_contrast_then_the_setting_then_Windows(ThemeMode setting, bool? appsLight, bool highContrast, string expected)
    {
        Assert.Equal(expected, PreviewTheme.Resolve(setting, appsLight, highContrast));
    }

    [Fact]
    public void The_show_message_matches_the_page_protocol()
    {
        string text = PreviewWebView.ShowMessage(3, "dark", new PreviewContent("# \"Hi\" </script>", null, @"C:\docs"), "https://doc-0123456789abcdef.folio.invalid/");
        using JsonDocument json = JsonDocument.Parse(text);
        JsonElement root = json.RootElement;
        Assert.Equal("show", root.GetProperty("type").GetString());
        Assert.Equal(3, root.GetProperty("seq").GetInt32());
        Assert.Equal("dark", root.GetProperty("theme").GetString());
        Assert.Equal("# \"Hi\" </script>", root.GetProperty("text").GetString());
        Assert.Equal("https://doc-0123456789abcdef.folio.invalid/", root.GetProperty("resourceBase").GetString());
        Assert.False(root.TryGetProperty("notice", out _));

        using JsonDocument notice = JsonDocument.Parse(PreviewWebView.ShowMessage(4, "light", PreviewContent.ForNotice("Too big"), null));
        Assert.Equal("Too big", notice.RootElement.GetProperty("notice").GetString());
        Assert.False(notice.RootElement.TryGetProperty("text", out _));
        Assert.False(notice.RootElement.TryGetProperty("resourceBase", out _));
    }

    [Theory]
    [InlineData("https://app.folio.invalid/explorer-preview.html", true)]
    [InlineData("https://app.folio.invalid/assets/x.js", true)]
    [InlineData("https://APP.folio.invalid/a", true)]
    [InlineData("http://app.folio.invalid/a", false)]
    [InlineData("https://app.folio.invalid:444/a", false)]
    [InlineData("https://user@app.folio.invalid/a", false)]
    [InlineData("https://app.folio.invalid.example.com/a", false)]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/a.png", false)]
    [InlineData("https://example.com/", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    public void Only_the_app_host_is_left_to_the_folder_mapping(string uri, bool allowed)
    {
        Assert.Equal(allowed, PreviewWebView.IsAppRequest(uri));
    }

    [Fact]
    public void The_command_line_defaults_to_Folios_class_and_web_folder()
    {
        Program.Options options = Program.Options.Parse(["-Embedding"]);
        Assert.Equal(ExplorerPreviewRegistration.Clsid, options.Clsid);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "web"), options.WebRoot);
        Assert.Null(options.DataDir);
        Assert.Equal(TimeSpan.FromSeconds(60), options.Idle);

        Guid test = Guid.NewGuid();
        Program.Options custom = Program.Options.Parse(["/Embedding", "--clsid", test.ToString("B"), "--data-dir", @"C:\tmp\d", "--web-root", @"C:\web", "--idle-seconds", "5"]);
        Assert.Equal(test, custom.Clsid);
        Assert.Equal(@"C:\tmp\d", custom.DataDir);
        Assert.Equal(@"C:\web", custom.WebRoot);
        Assert.Equal(TimeSpan.FromSeconds(5), custom.Idle);

        Assert.Throws<ArgumentException>(() => Program.Options.Parse(["--nope"]));
        Assert.Throws<ArgumentException>(() => Program.Options.Parse(["--data-dir"]));
    }

    [Fact]
    public void A_WebView2_failure_message_says_what_failed_and_names_the_log_folder()
    {
        // folio-4x5.18: an installed runtime that fails (for example on a folder a Low process may not write) used to be
        // reported as a missing runtime.
        const string logs = @"C:\Users\u\AppData\LocalLow\Folio\PreviewHandler\Logs";
        string denied = PreviewSession.WebViewFailureMessage(new UnauthorizedAccessException(), logs);
        Assert.Equal($"Folio's preview could not start WebView2: access to its data folder was denied. Details are in the log in {logs}.", denied);

        string com = PreviewSession.WebViewFailureMessage(new System.Runtime.InteropServices.COMException("x", unchecked((int)0x80070005)), logs);
        Assert.Equal($"Folio's preview could not start WebView2 (error 0x80070005). Details are in the log in {logs}.", com);

        string missing = PreviewSession.WebViewFailureMessage(new Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException(), logs);
        Assert.StartsWith("Folio's preview needs the Microsoft Edge WebView2 Runtime, which is not installed.", missing, StringComparison.Ordinal);

        Assert.StartsWith("The preview took too long to start.", PreviewSession.WebViewFailureMessage(new TimeoutException(), logs), StringComparison.Ordinal);
        Assert.DoesNotContain("log", PreviewSession.WebViewFailureMessage(new IOException(), string.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void The_process_integrity_level_is_read_and_named()
    {
        // The test process is not Low (it runs at Medium, or High when elevated); the handler logs this at start.
        uint? rid = Folio.PreviewHandler.Interop.ProcessIntegrity.CurrentRid();
        Assert.NotNull(rid);
        Assert.True(rid >= 0x2000, $"0x{rid:X4}");
        Assert.Equal("Low", Folio.PreviewHandler.Interop.ProcessIntegrity.Describe(0x1000));
        Assert.Equal("Medium", Folio.PreviewHandler.Interop.ProcessIntegrity.Describe(0x2000));
        Assert.Equal("unknown", Folio.PreviewHandler.Interop.ProcessIntegrity.Describe(null));
        Assert.Equal("0x1100", Folio.PreviewHandler.Interop.ProcessIntegrity.Describe(0x1100));
    }
}

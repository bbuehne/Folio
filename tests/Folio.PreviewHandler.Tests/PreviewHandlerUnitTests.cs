using System.Text;
using System.Text.Json;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.PreviewHandler.Interop;
using Folio.PreviewHandler.Tests.Infrastructure;
using Microsoft.Extensions.Logging;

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

    /// <summary>
    /// folio-927.10: Explorer ends without unloading its preview. Without a data folder the preview stays on its plain message,
    /// so no WebView2 starts. The only test that may create a <see cref="StaLoop"/> in this process (one per process).
    /// </summary>
    [Fact]
    public void A_preview_whose_pane_is_gone_ends_and_no_longer_keeps_the_process()
    {
        string dataDir = Path.GetDirectoryName(TestPaths.TempFile("doc.md", "# Doc\n"u8.ToArray()))!;
        File.WriteAllText(Path.Combine(dataDir, "locallow"), "a file where the handler's folder should be");
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Microsoft.Extensions.Logging.ILoggerFactory loggers = Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
                var loop = new StaLoop(loggers.CreateLogger("test"));
                var services = new PreviewServices(loop, loggers, Folio.Core.Paths.AppPaths.FromEnvironment(dataDir), dataDir);
                nint pane = StaLoop.CreateWindow(StaLoop.HostClassName, 0, 0, 0, new NoMessages());
                var session = new PreviewSession(services);
                Assert.Equal(HResult.S_OK, session.InitializeWithFile(Path.Combine(dataDir, "doc.md")));
                session.SetWindow(pane, new Rect(0, 0, 100, 100));
                Assert.Equal(HResult.S_OK, session.DoPreview());

                services.EndAbandoned();
                Assert.Equal(1, services.LiveSessions); // the pane is there: left alone

                NativeMethods.DestroyWindow(pane);
                Assert.Equal(1, services.LiveSessions); // nobody called Unload: this kept the process for good
                services.EndAbandoned();
                Assert.Equal(0, services.LiveSessions);
                Assert.Equal(0, session.Window);
                session.Unload(); // a late call from COM changes nothing
                Assert.Equal(0, services.LiveSessions);
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Null(failure);
    }

    private sealed class NoMessages : IWindowMessages
    {
        public nint? OnMessage(nint hwnd, uint message, nint wParam, nint lParam) => null;
    }

    [Fact]
    public void A_large_file_is_refused_by_size_before_reading()
    {
        string path = TestPaths.TempFile("big.md", new byte[Limit * 3]);
        Assert.Equal(PreviewContent.TooLarge(Limit * 3, Limit), PreviewContent.FromFile(path, Limit, CancellationToken.None).Notice);
    }

    [Theory]
    [InlineData(true, false, false, "light")]
    [InlineData(false, false, true, "dark")] // Windows' window colour is white in its dark app mode too: not an input there
    [InlineData(null, false, true, "light")] // unreadable app mode
    [InlineData(true, true, false, "highContrast")]
    [InlineData(false, true, false, "highContrast")]
    [InlineData(null, true, false, "highContrast")]
    [InlineData(false, true, true, "highContrastLight")]
    [InlineData(null, true, true, "highContrastLight")]
    public void The_theme_follows_high_contrast_then_Windows_app_mode(bool? appsLight, bool highContrast, bool contrastIsLight, string expected)
    {
        // Owner decision q17 (ADR 0736 amendment 2): the preview matches the Explorer window around it.
        Assert.Equal(expected, PreviewTheme.Resolve(appsLight, highContrast, contrastIsLight));
    }

    [Theory]
    [InlineData("""{ "theme": "dark" }""", ThemeMode.Dark)]
    [InlineData("""{ "theme": "light" }""", ThemeMode.Light)]
    [InlineData("""{ "theme": "system" }""", ThemeMode.System)]
    public void Folios_theme_setting_is_not_an_input_to_the_preview_theme(string settingsJson, ThemeMode parsed)
    {
        // The setting is really there (so ignoring it is a choice, not a parse failure)...
        string dataDir = Path.Combine(Path.GetTempPath(), "folio-preview-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dataDir, "roaming"));
        try
        {
            File.WriteAllText(Path.Combine(dataDir, "roaming", "settings.json"), settingsJson);
            using (var store = new SettingsStore(Folio.Core.Paths.AppPaths.FromEnvironment(dataDir)))
            {
                Assert.Equal(parsed, store.Current.Theme);
            }

            // ...but nothing that chooses the preview theme can take it: no method of PreviewTheme has a ThemeMode or
            // FolioSettings parameter. The process tests prove the behaviour (dark setting + Windows light renders light).
            foreach (System.Reflection.MethodInfo method in typeof(PreviewTheme).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                Assert.DoesNotContain(method.GetParameters(), p => p.ParameterType == typeof(ThemeMode) || p.ParameterType == typeof(FolioSettings));
            }

            Assert.Equal("light", PreviewTheme.Resolve(appsUseLightTheme: true, highContrast: false, contrastIsLight: false));
            Assert.Equal("dark", PreviewTheme.Resolve(appsUseLightTheme: false, highContrast: false, contrastIsLight: false));
        }
        finally
        {
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("1", true, true)]
    [InlineData("0", true, false)]
    [InlineData("1", false, null)] // never without --data-dir/FOLIO_DATA_DIR: an installed handler always reads Windows
    [InlineData("0", false, null)]
    [InlineData(null, true, null)]
    [InlineData("", true, null)]
    [InlineData("dark", true, null)]
    [InlineData("true", true, null)]
    public void The_Windows_mode_test_hook_is_honoured_only_with_an_overridden_data_dir(string? value, bool overridden, bool? expected)
    {
        Assert.Equal("FOLIO_TEST_APPS_USE_LIGHT_THEME", PreviewTheme.TestAppsUseLightThemeVariable);
        Assert.Equal(expected, PreviewTheme.TestOverride(value, overridden));
    }

    [Fact]
    public void The_Low_integrity_launch_passes_the_environment_block()
    {
        // HandlerServer reaches a Low handler through CreateProcessAsUser's environment block, not this process's own.
        string block = new(LowIntegrity.EnvironmentBlock(new Dictionary<string, string> { ["FOLIO_TEST_APPS_USE_LIGHT_THEME"] = "0", ["Path"] = @"C:\only" }));
        Assert.EndsWith("\0\0", block, StringComparison.Ordinal);
        string[] entries = block.TrimEnd('\0').Split('\0');
        Assert.Contains("FOLIO_TEST_APPS_USE_LIGHT_THEME=0", entries);
        // The extra value wins over the inherited one (names are case-insensitive: the inherited spelling may be PATH),
        // without a duplicate.
        Assert.Equal(@"=C:\only", Assert.Single(entries, e => e.StartsWith("Path=", StringComparison.OrdinalIgnoreCase))[4..]);
        string[] names = [.. entries.Select(e => e[..e.IndexOf('=', StringComparison.Ordinal)])];
        Assert.Equal(names.Order(StringComparer.OrdinalIgnoreCase), names);
        Assert.Contains(entries, e => e.StartsWith("SystemRoot=", StringComparison.OrdinalIgnoreCase)); // inherited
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

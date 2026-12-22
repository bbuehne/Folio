using System.Diagnostics;
using Folio.Core.Preview;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>The isolated HTML view's host, file scope and policy (SPEC 5.6; folio-7kw.6, ADR 0400-0404), on a real temp tree.</summary>
public sealed class UserContentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-user-content-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;

    public UserContentTests()
    {
        _folder = Path.Combine(_root, "docs");
        Directory.CreateDirectory(Path.Combine(_folder, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "outside"));
        File.WriteAllText(Path.Combine(_folder, "page.html"), "<p>page</p>");
        File.WriteAllText(Path.Combine(_folder, "style.css"), "p{}");
        File.WriteAllText(Path.Combine(_folder, "app.js"), "1");
        File.WriteAllText(Path.Combine(_folder, "assets", "data.bin"), "x");
        File.WriteAllText(Path.Combine(_folder, "my page.html"), "<p>space</p>");
        File.WriteAllText(Path.Combine(_folder, ".secret"), "dot");
        Directory.CreateDirectory(Path.Combine(_folder, ".git"));
        File.WriteAllText(Path.Combine(_folder, ".git", "config"), "dot folder");
        File.WriteAllText(Path.Combine(_root, "outside.txt"), "OUTSIDE");
        File.WriteAllText(Path.Combine(_root, "outside", "secret.txt"), "OUTSIDE");
        _host = UserContentHost.HostFor(_folder)!;
    }

    public void Dispose()
    {
        try
        {
            // A junction is removed as a link first: a recursive delete does not follow or remove it.
            string link = Path.Combine(_folder, "link-out");
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover under %TEMP% is harmless.
        }
    }

    private DocumentFileResult Get(string path) => UserContentFiles.Resolve(_folder, _host, $"https://{_host}{path}");

    // ---- Host -----------------------------------------------------------------------------------------

    [Fact]
    public void Host_is_per_folder_case_insensitive_and_recognised()
    {
        Assert.EndsWith(UserContentHost.Suffix, _host, StringComparison.Ordinal);
        Assert.True(UserContentHost.IsUserContentHost(_host));
        Assert.Equal(_host, UserContentHost.HostFor(_folder.ToUpperInvariant()));
        Assert.Equal(_host, UserContentHost.HostFor(_folder + Path.DirectorySeparatorChar));
        Assert.NotEqual(_host, UserContentHost.HostFor(_root));
        Assert.NotEqual(_host, DocumentFolderHost.HostFor(_folder)); // never the Markdown preview's image host
        Assert.False(UserContentHost.IsUserContentHost("app.folio.invalid"));
        Assert.False(UserContentHost.IsUserContentHost("0123456789ABCDEF" + UserContentHost.Suffix));
        Assert.Null(UserContentHost.HostFor(null));
        Assert.Null(UserContentHost.HostFor("relative\\folder"));
    }

    [Fact]
    public void Document_uri_escapes_the_file_name()
    {
        Uri uri = UserContentHost.DocumentUri(Path.Combine(_folder, "my page#1.html"))!;
        Assert.Equal("https", uri.Scheme);
        Assert.Equal(_host, uri.Host);
        Assert.Equal("/my%20page%231.html", uri.AbsolutePath);
        Assert.Empty(uri.Fragment);
        Assert.Null(UserContentHost.DocumentUri("page.html"));
        Assert.Null(UserContentHost.DocumentUri(null));
    }

    // ---- Files -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("/page.html", "text/html; charset=utf-8")]
    [InlineData("/style.css", "text/css; charset=utf-8")]
    [InlineData("/app.js", "text/javascript; charset=utf-8")]
    [InlineData("/assets/data.bin", UserContentFiles.UnknownContentType)]
    [InlineData("/my%20page.html", "text/html; charset=utf-8")]
    [InlineData("/page.html?x=1", "text/html; charset=utf-8")]
    public void Serves_same_folder_and_subfolder_files(string path, string type)
    {
        DocumentFileResult result = Get(path);
        Assert.True(result.IsServed, result.Reason);
        Assert.Equal(type, result.ContentType);
        Assert.StartsWith(_folder, result.Path!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/../outside.txt")]
    [InlineData("/%2e%2e/outside.txt")]
    [InlineData("/%2E%2E/outside.txt")]
    [InlineData("/..%2foutside.txt")]
    [InlineData("/..%5coutside.txt")]
    [InlineData("/assets/..%2f..%2foutside.txt")]
    [InlineData("/assets/%2e%2e%2f%2e%2e%2foutside.txt")]
    [InlineData("/%2e%2e%5coutside%5csecret.txt")]
    [InlineData("/C:%5cWindows%5cwin.ini")]
    [InlineData("/%5c%5cserver%5cshare%5cx.txt")]
    [InlineData("/.secret")]
    [InlineData("/.git/config")]
    [InlineData("/%2esecret")]
    [InlineData("/assets/%2Egit")]
    [InlineData("/page.html::$DATA")]
    [InlineData("/missing.html")]
    [InlineData("/outside.txt")]
    public void Refuses_traversal_dotfiles_and_files_outside_the_folder(string path)
    {
        DocumentFileResult result = Get(path);
        Assert.False(result.IsServed, $"{path} was served as {result.Path}");
    }

    [Theory]
    [InlineData("http://{0}/page.html")]
    [InlineData("https://{0}:444/page.html")]
    [InlineData("https://user@{0}/page.html")]
    [InlineData("https://other.folio-user.invalid/page.html")]
    [InlineData("https://app.folio.invalid/page.html")]
    [InlineData("file:///C:/Windows/win.ini")]
    public void Refuses_requests_that_are_not_to_the_folder_host(string format)
    {
        Assert.False(UserContentFiles.Resolve(_folder, _host, string.Format(System.Globalization.CultureInfo.InvariantCulture, format, _host)).IsServed);
    }

    [Fact]
    public void Refuses_files_behind_a_junction()
    {
        string link = Path.Combine(_folder, "link-out");
        if (!TryCreateJunction(link, Path.Combine(_root, "outside")))
        {
            Assert.Skip("mklink /J is not available here");
        }

        Assert.True(Directory.Exists(Path.Combine(link)));
        Assert.True(File.Exists(Path.Combine(link, "secret.txt"))); // the junction works...
        Assert.False(Get("/link-out/secret.txt").IsServed);       // ...but it does not widen the scope
    }

    [Fact]
    public void Refuses_a_file_symbolic_link()
    {
        string link = Path.Combine(_folder, "linked.txt");
        try
        {
            File.CreateSymbolicLink(link, Path.Combine(_root, "outside.txt"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Cannot create a symbolic link here (needs developer mode or elevation): " + e.Message);
        }

        Assert.False(Get("/linked.txt").IsServed);
    }

    [Fact]
    public void Read_returns_the_bytes_and_closes_the_file()
    {
        string path = Path.Combine(_folder, "page.html");
        Assert.Equal("<p>page</p>"u8.ToArray(), UserContentFiles.Read(path));
        File.Delete(path); // closed at once: nothing holds it (ADR 0375)
        Assert.False(File.Exists(path));
    }

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(10_000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    // ---- Navigation and requests -------------------------------------------------------------------

    private Uri Document => UserContentHost.DocumentUri(Path.Combine(_folder, "page.html"))!;

    [Theory]
    [InlineData("https://{0}/page.html", UserNavigationAction.Allow)]
    [InlineData("https://{0}/page.html#section", UserNavigationAction.Allow)]
    [InlineData("https://{0}/page.html?x=1", UserNavigationAction.Block)]
    [InlineData("https://{0}/other.html", UserNavigationAction.OpenInFolio)]
    [InlineData("https://example.com/", UserNavigationAction.OpenExternal)]
    [InlineData("http://example.com/x", UserNavigationAction.OpenExternal)]
    [InlineData("mailto:someone@example.com", UserNavigationAction.OpenExternal)]
    [InlineData("https://user:pw@example.com/", UserNavigationAction.Block)]
    [InlineData("https://app.folio.invalid/editor.html", UserNavigationAction.Block)]
    [InlineData("https://0123456789abcdef.folio-user.invalid/x.html", UserNavigationAction.Block)]
    [InlineData("file:///C:/Windows/win.ini", UserNavigationAction.Block)]
    [InlineData("javascript:alert(1)", UserNavigationAction.Block)]
    [InlineData("ms-settings:privacy", UserNavigationAction.Block)]
    [InlineData("data:text/html,x", UserNavigationAction.Block)]
    [InlineData("about:blank", UserNavigationAction.Block)]
    [InlineData("not a url", UserNavigationAction.Block)]
    public void Classifies_navigations(string format, UserNavigationAction expected)
    {
        string uri = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, _host);
        Assert.Equal(expected, UserContentPolicy.ClassifyNavigation(uri, Document));
    }

    [Theory]
    [InlineData("https://{0}/style.css", false, UserRequestAction.ServeLocal)]
    [InlineData("https://example.com/a.png", false, UserRequestAction.BlockedRemote)]
    [InlineData("https://example.com/a.png", true, UserRequestAction.Network)]
    [InlineData("http://example.com/a.png", true, UserRequestAction.Network)]
    [InlineData("https://8.8.8.8/a.png", true, UserRequestAction.Network)]
    [InlineData("http://127.0.0.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://10.0.0.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://192.168.1.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://169.254.169.254/latest", true, UserRequestAction.Block)]
    [InlineData("http://[::1]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://localhost/a.png", true, UserRequestAction.Block)]
    [InlineData("http://app.localhost/a.png", true, UserRequestAction.Block)]
    [InlineData("http://intranet/a.png", true, UserRequestAction.Block)]
    [InlineData("https://app.folio.invalid/editor.html", true, UserRequestAction.Block)]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/a.png", true, UserRequestAction.Block)]
    [InlineData("https://0123456789abcdef.folio-user.invalid/a.png", true, UserRequestAction.Block)]
    [InlineData("http://{0}/style.css", true, UserRequestAction.Block)]
    [InlineData("file:///C:/Windows/win.ini", true, UserRequestAction.Block)]
    [InlineData("ftp://example.com/a.png", true, UserRequestAction.Block)]
    [InlineData("wss://example.com/socket", true, UserRequestAction.Block)]
    [InlineData("https://user@example.com/a.png", true, UserRequestAction.Block)]
    // The shared address rule (ADR 0407): odd spellings of local addresses are refused before any request.
    [InlineData("http://0x7f.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://2130706433/a.png", true, UserRequestAction.Block)]
    [InlineData("http://127.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://0177.0.0.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://127.0.0.1./a.png", true, UserRequestAction.Block)]
    [InlineData("http://[::ffff:127.0.0.1]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://[::ffff:c0a8:101]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://[64:ff9b::7f00:1]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://[2002:c0a8:101::1]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://[fd00::1]/a.png", true, UserRequestAction.Block)]
    [InlineData("http://100.64.0.1/a.png", true, UserRequestAction.Block)]
    [InlineData("http://localhost./a.png", true, UserRequestAction.Block)]
    [InlineData("http://ｌｏｃａｌｈｏｓｔ/a.png", true, UserRequestAction.Block)]
    [InlineData("http://printer.local/a.png", true, UserRequestAction.Block)]
    [InlineData("http://nas.home.arpa/a.png", true, UserRequestAction.Block)]
    [InlineData("https://bücher.example/a.png", true, UserRequestAction.Network)]
    public void Classifies_requests(string format, bool remoteAllowed, UserRequestAction expected)
    {
        string uri = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, _host);
        Assert.Equal(expected, UserContentPolicy.ClassifyRequest(uri, _host, remoteAllowed));
    }

    [Theory]
    [InlineData("about:blank", false, true)]
    [InlineData("about:srcdoc", false, true)]
    [InlineData("https://{0}/frame.html", false, true)]
    [InlineData("https://example.com/embed", false, false)]
    [InlineData("https://example.com/embed", true, true)]
    [InlineData("http://127.0.0.1/embed", true, false)]
    [InlineData("https://app.folio.invalid/editor.html", true, false)]
    [InlineData("file:///C:/Windows/win.ini", true, false)]
    public void Classifies_frame_navigations(string format, bool remoteAllowed, bool expected)
    {
        string uri = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, _host);
        Assert.Equal(expected, UserContentPolicy.IsAllowedFrameNavigation(uri, _host, remoteAllowed));
    }

    [Fact]
    public void Content_security_policy_follows_the_scripts_choice_and_leaves_addresses_to_the_filter()
    {
        string locked = UserContentPolicy.ContentSecurityPolicy(scriptsEnabled: false);
        Assert.Contains("script-src 'none'", locked, StringComparison.Ordinal);
        Assert.DoesNotContain("allow-scripts", locked, StringComparison.Ordinal);
        Assert.Contains("img-src 'self' data: blob: https: http:", locked, StringComparison.Ordinal); // the filter decides (ADR 0404)
        Assert.Contains("form-action 'none'", locked, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", locked, StringComparison.Ordinal);
        Assert.DoesNotContain("allow-downloads", locked, StringComparison.Ordinal);
        Assert.DoesNotContain("allow-top-navigation", locked, StringComparison.Ordinal);
        Assert.DoesNotContain("allow-modals", locked, StringComparison.Ordinal);
        Assert.DoesNotContain("allow-popups-to-escape-sandbox", locked, StringComparison.Ordinal);

        string open = UserContentPolicy.ContentSecurityPolicy(scriptsEnabled: true);
        Assert.Contains("allow-scripts", open, StringComparison.Ordinal);
        Assert.Contains("script-src 'self' data: blob: https: http: 'unsafe-inline' 'unsafe-eval'", open, StringComparison.Ordinal);
        Assert.Contains("form-action 'none'", open, StringComparison.Ordinal);
        Assert.Contains("geolocation=()", UserContentPolicy.PermissionsPolicy, StringComparison.Ordinal);
        Assert.Contains("camera=()", UserContentPolicy.PermissionsPolicy, StringComparison.Ordinal);
    }

    // ---- External link gate ----------------------------------------------------------------------------

    [Fact]
    public void Link_gate_is_quiet_for_a_while_after_a_cancel_and_restarts_its_second_at_the_answer()
    {
        var time = new FakeTimeProvider();
        var gate = new ExternalLinkGate(time);
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryAsk());
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryPass(isUserInitiated: true));
        time.Advance(TimeSpan.FromSeconds(20)); // the prompt was open this long
        gate.NoteAnswer(cancelled: false);
        Assert.Equal(ExternalLinkVerdict.TooSoon, gate.TryPass(isUserInitiated: true));
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryAsk());

        gate.NoteAnswer(cancelled: true);
        time.Advance(ExternalLinkGate.QuietAfterCancel - TimeSpan.FromMilliseconds(1));
        Assert.Equal(ExternalLinkVerdict.Quiet, gate.TryAsk());
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryAsk());
    }

    [Fact]
    public void Link_gate_needs_a_user_gesture_and_spaces_links_a_second_apart()
    {
        var time = new FakeTimeProvider();
        var gate = new ExternalLinkGate(time);
        Assert.Equal(ExternalLinkVerdict.NotUserInitiated, gate.TryPass(isUserInitiated: false));
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryPass(isUserInitiated: true));
        Assert.Equal(ExternalLinkVerdict.TooSoon, gate.TryPass(isUserInitiated: true));
        time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(ExternalLinkVerdict.TooSoon, gate.TryPass(isUserInitiated: true));
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(ExternalLinkVerdict.Open, gate.TryPass(isUserInitiated: true));
        Assert.Equal(ExternalLinkVerdict.NotUserInitiated, gate.TryPass(isUserInitiated: false));
    }
}

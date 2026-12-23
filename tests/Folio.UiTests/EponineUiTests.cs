using System.Net;
using System.Net.Sockets;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Issue lists from an Eponine server in the real Folio.exe (folio-7f1.2, ADR 0882), against a small server in this test on this computer:
/// connecting in Settings with a code, the ids of a document explained from the project's list, and nothing left when switched off.
/// Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114); no browser is opened.
/// </summary>
public class EponineUiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_connected_server_explains_ids_and_switching_off_deletes_the_copy()
    {
        using var server = new Server();
        using var workspace = new TestWorkspace();
        string repository = Path.Combine(workspace.Root, "repository");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        Directory.CreateDirectory(Path.Combine(repository, ".beads"));
        await File.WriteAllTextAsync(Path.Combine(repository, ".beads", "metadata.json"), """{"project_id":"demo-project"}""", Ct);
        string file = Path.Combine(repository, "notes.md");
        await File.WriteAllTextAsync(file, "The work is in demo-a1.\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "The work is in demo-a1.");

        Window settings = SettingsWindowTests.OpenSettings(app, window);
        SettingsWindowTests.ShowPage(settings, "files", "Files");
        FolioApp.WaitForElement(settings, "Setting_IssueIdSource_Eponine").Patterns.SelectionItem.Pattern.Select();
        Assert.Contains("It never sends your documents", FolioApp.WaitForElement(settings, "Setting_EponinePrivacy").Name, StringComparison.Ordinal);
        FolioApp.WaitForElement(settings, "Settings_EponineAddress").Patterns.Value.Pattern.SetValue(server.Address);
        FolioApp.WaitForElement(settings, "Settings_EponineConnect", e => e.IsEnabled).Patterns.Invoke.Pattern.Invoke();
        Assert.Equal("ABCD-EFGH", FolioApp.WaitForElement(settings, "Settings_EponineCode").Patterns.Value.Pattern.Value.Value);
        Assert.DoesNotContain(server.Requests, r => r.Contains("issue-lists", StringComparison.Ordinal));

        server.IsApproved = true;
        FolioApp.WaitForElement(settings, "Settings_EponineStatus", e => e.Name.StartsWith("Connected to localhost", StringComparison.Ordinal));
        FolioApp.WaitForPageControl(host, "folio-preview", ControlType.List, "Issues in this document");
        Assert.Contains("GET /v1/issue-lists/demo-project", server.Requests);
        Assert.DoesNotContain(server.Requests, r => r.Contains("notes", StringComparison.Ordinal) || r.Contains("demo-a1", StringComparison.Ordinal));

        string copies = Assert.Single(Directory.GetDirectories(workspace.Root, "IssueLists", SearchOption.AllDirectories));
        Assert.Single(Directory.GetFiles(copies));
        foreach (string written in Directory.EnumerateFiles(workspace.Root, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".json", StringComparison.Ordinal) || f.EndsWith(".log", StringComparison.Ordinal) || f.EndsWith(".bin", StringComparison.Ordinal)))
        {
            await using var stream = new FileStream(written, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            Assert.DoesNotContain(Server.Key, await reader.ReadToEndAsync(Ct), StringComparison.Ordinal);
        }

        FolioApp.Find(settings, "Setting_IssueIdSource_Off").Patterns.SelectionItem.Pattern.Select();
        Assert.True(
            Retry.WhileTrue(() => FolioApp.HasPageControl(host, "folio-preview", ControlType.List, "Issues in this document") || Directory.Exists(copies), FolioApp.Timeout, TimeSpan.FromMilliseconds(250)).Success,
            "the marks and the copy must go when the source is switched off");
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    /// <summary>As much of Eponine's API as Folio uses.</summary>
    private sealed class Server : IDisposable
    {
        public const string Key = "key-of-the-window-test";

        private readonly HttpListener _listener = new();
        private readonly List<string> _requests = [];
        private volatile bool _isApproved;

        public Server()
        {
            using (var free = new TcpListener(IPAddress.Loopback, 0))
            {
                free.Start();
                Address = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}";
            }

            _listener.Prefixes.Add(Address + "/");
            _listener.Start();
            _ = ServeAsync();
        }

        public string Address { get; }

        public bool IsApproved
        {
            set => _isApproved = value;
        }

        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_requests)
                {
                    return [.. _requests];
                }
            }
        }

        public void Dispose() => _listener.Close();

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                string request = $"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath}";
                lock (_requests)
                {
                    _requests.Add(request);
                }

                string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
                string? body = request switch
                {
                    "POST /v1/device" => $$"""{"deviceCode":"d","userCode":"ABCD-EFGH","verificationUri":"{{Address}}/docket/connect","expiresIn":600,"interval":1}""",
                    "POST /v1/device/token" => _isApproved ? $$"""{"status":"approved","key":"{{Key}}"}""" : """{"status":"pending","key":null}""",
                    _ when context.Request.Headers["Authorization"] != "Bearer " + Key => null,
                    "GET /v1/issue-lists" => $$"""{"lists":[{"project":"demo-project","name":"Demo","asOf":"{{now}}"}]}""",
                    "GET /v1/issue-lists/demo-project" =>
                        $$"""{"project":"demo-project","format":1,"name":"Demo","asOf":"{{now}}","partial":false,"issues":[{"id":"demo-a1","title":"Build it","state":"open"}]}""",
                    _ => null,
                };
                context.Response.StatusCode = body is null ? 401 : 200;
                context.Response.ContentType = "application/json";
                byte[] bytes = Encoding.UTF8.GetBytes(body ?? "{}");
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }
    }
}

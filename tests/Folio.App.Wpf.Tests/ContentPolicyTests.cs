using System.IO;
using System.Text.Json;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Real WebView2: the document folder served by the request filter and the remote-image switch (folio-7aq.5, ADR 0233,
/// 0234), and the download block. Nothing here reaches the network: the "remote" host is under <c>.invalid</c>.
/// </summary>
public sealed class ContentPolicyTests(WpfUiThread ui) : IDisposable
{
    private const string RemoteImage = "https://remote-image-test.invalid/folio.png";
    private readonly TestEnvironment _env = new();
    private readonly string _root = CreateFolders();

    /// <summary>The document's folder: <c>images\sample.png</c> inside, <c>..\secret.png</c> outside.</summary>
    private string DocumentFolder => Path.Combine(_root, "doc");

    public void Dispose()
    {
        _env.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A temp tree with copies of the fixture image (originals are never touched).</summary>
    private static string CreateFolders()
    {
        string root = Path.Combine(Path.GetTempPath(), "folio-content-policy-tests", Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "doc");
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        string sample = Path.Combine(RepoRoot(), "fixtures", "markdown", "images", "sample.png");
        File.Copy(sample, Path.Combine(folder, "images", "sample.png"));
        File.Copy(sample, Path.Combine(root, "secret.png"));
        return root;
    }

    private static string LoadImage(string url) =>
        $$"""new Promise(r => { const i = new Image(); i.onload = () => r('loaded'); i.onerror = () => r('error'); i.src = {{JsonSerializer.Serialize(url)}}; })""";

    private PreviewContentPolicy FolderPolicy(bool remote = false)
    {
        string folder = DocumentFolderHost.Normalize(DocumentFolder)!;
        return new PreviewContentPolicy(folder, DocumentFolderHost.HostFor(folder), remote);
    }

    [Fact]
    public Task Relative_images_load_once_the_policy_names_the_folder_even_in_a_loaded_page() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);
        PreviewContentPolicy policy = FolderPolicy();
        string baseUrl = $"https://{policy.HostName}/";

        // Before the policy: nothing is served at the host.
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(baseUrl + "images/sample.png"))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == baseUrl + "images/sample.png", "the unknown host to be blocked");

        // A spare adopted by a document and Save As both give an already loaded page its folder.
        await h.Editor.ApplyContentPolicyAsync(policy);
        Assert.Equal(policy, await h.Editor.ContentPolicyAsync());
        Assert.Equal("loaded", (await h.EvaluateAsync(LoadImage(baseUrl + "images/sample.png?1"))).GetString());
        Assert.Equal("loaded", (await h.EvaluateAsync(LoadImage(baseUrl + "sub/../images/sample.png?2"))).GetString());
        WebHostActivity served = await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.DocumentFileServed, "the image to be served");
        Assert.Equal(Path.Combine(DocumentFolder, "images", "sample.png"), served.Detail, ignoreCase: true);
    });

    [Fact]
    public Task A_served_image_is_not_held_open_so_an_agent_can_rename_over_it() => ui.RunAsync(async () =>
    {
        // folio-64r: the response is an in-memory copy, so the file is closed before WebView2 even reads the answer.
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);
        PreviewContentPolicy policy = FolderPolicy();
        await h.Editor.ApplyContentPolicyAsync(policy);
        string image = Path.Combine(DocumentFolder, "images", "sample.png");
        byte[] original = File.ReadAllBytes(image);

        for (int i = 0; i < 5; i++)
        {
            Assert.Equal("loaded", (await h.EvaluateAsync(LoadImage($"https://{policy.HostName}/images/sample.png?{i}"))).GetString());

            // An agent's atomic save right after the image loaded: write a temp file, rename it over the image (ADR 0375).
            string temp = image + ".tmp";
            File.WriteAllBytes(temp, original);
            File.Move(temp, image, overwrite: true);
        }

        File.Delete(image);
        Assert.False(File.Exists(image));
    });

    [Fact]
    public Task Traversal_and_absolute_path_tricks_never_leave_the_folder() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);
        PreviewContentPolicy policy = FolderPolicy();
        await h.Editor.ApplyContentPolicyAsync(policy);
        string host = $"https://{policy.HostName}";
        Assert.Equal("loaded", (await h.EvaluateAsync(LoadImage(host + "/images/sample.png"))).GetString());

        string secret = Path.Combine(_root, "secret.png");
        string[] attempts =
        [
            "/../secret.png",
            "/../../secret.png",
            "/%2e%2e/secret.png",
            "/%2E%2E/%2E%2E/secret.png",
            "/..%2fsecret.png",
            "/..%2Fsecret.png",
            "/..%5csecret.png",
            "/..%5c..%5csecret.png",
            "/sub/..%5c..%5csecret.png",
            "/sub/%2e%2e%5c%2e%2e%5csecret.png",
            "/images/..%2f..%2fsecret.png",
            "/" + Uri.EscapeDataString(secret),
            "/" + secret.Replace('\\', '/'),
            "/C:/Windows/win.ini",
            "/%43:%5cWindows%5cwin.ini",
            "/" + Uri.EscapeDataString(@"\\?\" + secret),
            "/secret.png%00.png",
            "/images/sample.png::$DATA",
            "/images%5csample.png%5c..%5c..%5c..%5csecret.png",
        ];
        foreach (string attempt in attempts)
        {
            string result = (await h.EvaluateAsync(LoadImage(host + attempt))).GetString()!;
            Assert.True(result == "error", $"{attempt} loaded a file from outside the document folder");
        }

        Assert.DoesNotContain(h.Activities.Items, a => a.Kind == WebHostActivityKind.DocumentFileServed
            && !a.Detail!.StartsWith(DocumentFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

        // Images only: the page cannot read the bytes with fetch (CSP connect-src, and the filter answers 403 to a
        // non-image request to the folder host).
        string fetched = (await h.EvaluateAsync($"fetch({JsonSerializer.Serialize(host + "/images/sample.png")}).then(() => 'read', () => 'error')")).GetString()!;
        Assert.Equal("error", fetched);
    });

    [Fact]
    public Task An_untitled_document_serves_nothing_and_a_new_folder_replaces_the_old() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);
        PreviewContentPolicy policy = FolderPolicy();
        string image = $"https://{policy.HostName}/images/sample.png";

        await h.Editor.ApplyContentPolicyAsync(PreviewContentPolicy.None);
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(image + "?0"))).GetString());

        await h.Editor.ApplyContentPolicyAsync(policy);
        Assert.Equal("loaded", (await h.EvaluateAsync(LoadImage(image + "?1"))).GetString());

        // Save As to another folder (or untitled again): the old folder is no longer served.
        await h.Editor.ApplyContentPolicyAsync(PreviewContentPolicy.None);
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(image + "?2"))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == image + "?2", "the old folder to be refused");
    });

    [Fact]
    public Task Remote_images_pass_the_filter_only_when_the_policy_allows_them() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);

        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(RemoteImage + "?blocked"))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == RemoteImage + "?blocked", "the remote image to be blocked");

        await h.Editor.ApplyContentPolicyAsync(new PreviewContentPolicy(null, null, RemoteAllowed: true));
        // The .invalid host never resolves, so the image still fails, but now after the filter let it through.
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(RemoteImage + "?allowed"))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RemoteImageAllowed && a.Uri == RemoteImage + "?allowed", "the remote image to pass the filter");
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == RemoteImage + "?allowed");

        // Only images: a fetch to the same host never passes (the page CSP stops it before the filter).
        string fetched = (await h.EvaluateAsync("fetch('https://remote-image-test.invalid/data.json', {mode: 'no-cors'}).then(() => 'answered', () => 'error')")).GetString()!;
        Assert.Equal("error", fetched);
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind == WebHostActivityKind.RemoteImageAllowed && a.Uri!.EndsWith("data.json", StringComparison.Ordinal));

        // Switched off again (setting turned off): blocked again.
        await h.Editor.ApplyContentPolicyAsync(PreviewContentPolicy.None);
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(RemoteImage + "?again"))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == RemoteImage + "?again", "the remote image to be blocked again");
    });

    [Fact]
    public Task Downloads_are_cancelled() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);
        await h.EvaluateAsync("""
            (() => {
              const a = document.createElement('a');
              a.href = URL.createObjectURL(new Blob(['folio download test'], { type: 'application/octet-stream' }));
              a.download = 'folio-download-test.bin';
              document.body.append(a);
              a.click();
              a.remove();
              return 0;
            })()
            """);
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.DownloadBlocked, "the download to be cancelled");
        Assert.Equal("x", (await h.GetPageTextAsync()).Content);
    });

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }
}

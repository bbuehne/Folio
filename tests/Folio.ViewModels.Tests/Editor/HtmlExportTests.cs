using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// File &gt; Export &gt; HTML (folio-u6y.2, ADR 0600 to 0603) from the tab down to the file: the save dialog (title, name,
/// folder, filter), the <c>export.html</c> request to a scripted page over a real <see cref="BridgeEndpoint"/>, image tokens
/// filled from the document folder under the page's policy, the atomic write, cancel, and every failure shown and nothing
/// written. The page side is covered by Vitest and Playwright; Core's embedding and write by Folio.Core.Tests.
/// </summary>
public sealed class HtmlExportTests : IAsyncDisposable
{
    private const string Nonce = "00112233445566778899aabbccddeeff";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _docPath = "";

    private BridgeSession Session => _session!;

    private DocumentTabViewModel Tab => _tab!;

    public async ValueTask DisposeAsync()
    {
        await _ui.RunAsync(() =>
        {
            _session?.Dispose();
            return Task.CompletedTask;
        });
        await _page.DisposeAsync();
        _ui.Dispose();
        _dir.Dispose();
    }

    private async Task StartAsync(string name = "notes.md", string text = "# Notes\n\n![chart](images/chart.png)\n", bool connect = true)
    {
        _docPath = Path.Combine(_dir.Path, name);
        Directory.CreateDirectory(Path.Combine(_dir.Path, "images"));
        await File.WriteAllBytesAsync(Path.Combine(_dir.Path, "images", "chart.png"), Png, Ct);
        await File.WriteAllBytesAsync(_docPath, Encoding.UTF8.GetBytes(text), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_docPath, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        if (!connect) return;
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private Task<T> OnUi<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _ui.RunAsync(async () =>
        {
            try
            {
                done.SetResult(await work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <summary>The page's answer: one image token for the URL the preview would load (built from the policy doc.open sent).</summary>
    private void PageExportsImage(string relativeUrl = "images/chart.png", long blockErrors = 0)
    {
        string resourceBase = _page.OpenPayloads.Last().ContentPolicy!.ResourceBase!;
        string token = $"folio-export-image-{Nonce}-0";
        _page.ExportResult = version => new ExportHtmlResult
        {
            Html = $"<!DOCTYPE html>\n<html><body><article class=\"folio-markdown\"><h1>Notes</h1><p><img alt=\"chart\" src=\"{token}\"></p></article></body></html>\n",
            Images = [new ExportImage { Token = token, Url = resourceBase + relativeUrl }],
            Version = version,
            BlockErrors = blockErrors,
        };
    }

    [Fact]
    public async Task The_session_sends_the_theme_it_is_asked_for_and_leaves_it_out_otherwise()
    {
        await StartAsync();
        PageExportsImage();

        HtmlExportAttempt light = await OnUi(() => Session.ExportHtmlAsync(ThemeMode.Light, Ct));
        HtmlExportAttempt dark = await OnUi(() => Session.ExportHtmlAsync(ThemeMode.Dark, Ct));
        HtmlExportAttempt own = await OnUi(() => Session.ExportHtmlAsync(Ct));

        Assert.All([light, dark, own], a => Assert.NotNull(a.Document));
        Assert.Equal<ThemeMode?>([ThemeMode.Light, ThemeMode.Dark, null], _page.ExportRequests.Select(r => r.Theme));
    }

    [Fact]
    public async Task Exporting_asks_for_a_path_requests_the_page_export_embeds_the_folder_image_and_writes_the_file()
    {
        await StartAsync();
        PageExportsImage();
        string target = Path.Combine(_dir.Path, "out", "notes.html");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        _dialogs.SaveAsAnswers.Enqueue(target);
        byte[] source = await File.ReadAllBytesAsync(_docPath, Ct);

        Assert.True(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        Shell.SaveFileRequest request = Assert.Single(_dialogs.SaveRequests);
        Assert.Equal("Export to HTML", request.Title);
        Assert.Equal("notes.html", request.SuggestedFileName);
        Assert.Equal(_dir.Path, request.InitialDirectory);
        Assert.Equal(["html", "htm"], Assert.Single(request.Filters).Extensions);
        ExportHtmlPayload sent = Assert.Single(_page.ExportRequests);
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Null(sent.Theme); // an HTML file keeps the app's theme (ADR 0602); only print asks for one (ADR 0614)

        string written = await File.ReadAllTextAsync(target, Ct);
        Assert.StartsWith("<!DOCTYPE html>", written, StringComparison.Ordinal);
        Assert.Contains($"src=\"data:image/png;base64,{Convert.ToBase64String(Png)}\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("folio-export-image-", written, StringComparison.Ordinal);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(source, await File.ReadAllBytesAsync(_docPath, Ct)); // the document is never written
        await _ui.RunAsync(() =>
        {
            Assert.False(Tab.IsDirty);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Cancelling_the_dialog_writes_nothing_and_asks_the_page_nothing()
    {
        await StartAsync();
        _dialogs.SaveAsAnswers.Enqueue(null);

        Assert.False(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        Assert.Empty(_page.ExportRequests);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(["notes.md"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_page_refusal_is_shown_and_nothing_is_written()
    {
        await StartAsync();
        _page.ExportError = new BridgeError { Code = ErrorCode.Internal, Message = "render failed: worker died" };
        string target = Path.Combine(_dir.Path, "notes.html");
        _dialogs.SaveAsAnswers.Enqueue(target);

        Assert.False(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not export \"notes.md\"", title);
        Assert.Contains("worker died", message, StringComparison.Ordinal);
        Assert.Contains("Nothing was written", message, StringComparison.Ordinal);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task A_failed_write_is_shown_and_an_existing_file_is_unchanged()
    {
        await StartAsync();
        PageExportsImage();
        string target = Path.Combine(_dir.Path, "locked.html");
        await File.WriteAllTextAsync(target, "old", Ct);
        _dialogs.SaveAsAnswers.Enqueue(target);

        bool exported;
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            exported = await OnUi(() => Tab.ExportHtmlAsync(Ct));
        }

        Assert.False(exported);
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not export \"notes.md\"", title);
        Assert.Contains(target, message, StringComparison.Ordinal);
        Assert.Equal("old", await File.ReadAllTextAsync(target, Ct));
    }

    [Fact]
    public async Task Choosing_the_document_itself_is_refused_before_anything_is_rendered()
    {
        await StartAsync();
        byte[] source = await File.ReadAllBytesAsync(_docPath, Ct);
        _dialogs.SaveAsAnswers.Enqueue(_docPath.ToUpperInvariant());

        Assert.False(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        Assert.Empty(_page.ExportRequests);
        Assert.Contains("replace the document itself", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Equal(source, await File.ReadAllBytesAsync(_docPath, Ct));
    }

    [Fact]
    public async Task Missing_images_and_block_errors_are_reported_but_the_file_is_written()
    {
        await StartAsync();
        PageExportsImage("images/gone.png", blockErrors: 2);
        string target = Path.Combine(_dir.Path, "notes.html");
        _dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        string written = await File.ReadAllTextAsync(target, Ct);
        Assert.Contains("<img alt=\"chart\" src=\"\">", written, StringComparison.Ordinal);
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Exported \"notes.md\" with omissions", title);
        Assert.Contains("1 image is not included", message, StringComparison.Ordinal);
        Assert.Contains("gone.png: file not found", message, StringComparison.Ordinal);
        Assert.Contains("2 diagrams, charts, maps or formulas", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_editor_page_the_user_is_told_and_nothing_is_written()
    {
        await StartAsync(connect: false);
        string target = Path.Combine(_dir.Path, "notes.html");
        _dialogs.SaveAsAnswers.Enqueue(target);

        Assert.False(await OnUi(() => Tab.ExportHtmlAsync(Ct)));

        Assert.Contains("not ready", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task A_csv_document_cannot_be_exported()
    {
        await StartAsync("data.csv", "a,b\n1,2\n", connect: false);

        bool exported = await OnUi(async () =>
        {
            Assert.False(Tab.CanExportHtml);
            return await Tab.ExportHtmlAsync(Ct);
        });

        Assert.False(exported);
        Assert.Empty(_dialogs.SaveRequests);
    }

    [Fact]
    public async Task The_command_is_registered_in_the_File_category_and_enabled_for_a_markdown_tab()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.FileExportHtml, out FolioCommand? command));
        Assert.Equal("Export to HTML...", command!.DisplayName);
        Assert.Equal("File", command.Category);
        Assert.False(command.IsEnabled); // no tab

        WindowViewModel window = t.App.NewWindow();
        await OpenAsync(window, t.Temp.Write("a.md", "# a\n"));
        Assert.True(command.IsEnabled);
        await OpenAsync(window, t.Temp.Write("b.txt", "b\n"));
        Assert.False(command.IsEnabled);
    }
}

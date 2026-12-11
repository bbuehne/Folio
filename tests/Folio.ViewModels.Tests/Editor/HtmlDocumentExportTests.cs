using System.Text;
using Folio.Core.Documents;
using Folio.Core.Net;
using Folio.ViewModels.Commands;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using TextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// File &gt; Export &gt; HTML on an HTML document tab (folio-u6y.5, ADR 0630), through a real app and window: the command is
/// enabled, the export needs no page (the host assembles it), takes the buffer with its unsaved edits, follows the tab's
/// "Disable scripts" and remote-content state and the <c>html.*</c> settings exactly as the view does, uses the app's fetcher,
/// reports omissions, and never writes the document. Core's assembler is covered by Folio.Core.Tests, the file in a browser by
/// Playwright.
/// </summary>
public sealed class HtmlDocumentExportTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 3, 1, 4];
    private const string Page = "<!DOCTYPE html><html><head><title>P</title><link rel=\"stylesheet\" href=\"s.css\"></head><body>"
        + "<h1>Page</h1><img id=\"local\" src=\"images/a.png\"><img id=\"remote\" src=\"https://images.example.com/r.png\">"
        + "<script>document.title = 'ran';</script></body></html>\n";

    private readonly TestApp _app = new();
    private readonly List<string> _fetched = [];
    private string _docPath = "";

    public void Dispose() => _app.Dispose();

    private async Task<DocumentTabViewModel> OpenPageAsync(string text = Page)
    {
        Directory.CreateDirectory(_app.Temp.File("site/images"));
        _app.Temp.Write("site/images/a.png", Png);
        _app.Temp.Write("site/s.css", "h1 { color: rgb(1, 2, 3); }");
        _docPath = _app.Temp.Write("site/page.html", text);
        WindowViewModel window = _app.App.NewWindow();
        return await OpenAsync(window, _docPath);
    }

    private void AttachFetcher() => _app.App.AttachHtmlDocumentRemoteFetcher((request, _) =>
    {
        _fetched.Add(request.Url);
        return Task.FromResult(new RemoteFetchResponse(RemoteFetchOutcome.Fetched, 200, "OK", [new("Content-Type", "image/png")], Png, null));
    });

    private string Target => _app.Temp.File("out/page.html");

    private async Task<string> ExportAsync(DocumentTabViewModel tab)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
        _app.Dialogs.SaveAsAnswers.Enqueue(Target);
        Assert.True(await tab.ExportHtmlAsync(Ct));
        return Encoding.UTF8.GetString(await File.ReadAllBytesAsync(Target, Ct));
    }

    [Fact]
    public async Task The_command_is_enabled_for_an_html_tab_and_the_export_needs_no_editor_page()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        Assert.True(_app.App.Commands.TryGet(CommandIds.FileExportHtml, out FolioCommand? command));

        Assert.True(tab.CanExportHtml);
        Assert.True(command!.IsEnabled);
        Assert.True(tab.CanExportPdf); // Print and PDF of HTML documents since folio-hgo (ADR 0613)
        Assert.Null(tab.PageLink);
        tab.HtmlScriptsOverride = false; // the page itself, not wrapped in the scripts frame, so its markup is read directly

        string html = await ExportAsync(tab);

        SaveFileRequestAssert(Assert.Single(_app.Dialogs.SaveRequests));
        Assert.Contains($"src=\"data:image/png;base64,{Convert.ToBase64String(Png)}\"", html, StringComparison.Ordinal);
        Assert.Contains("h1 { color: rgb(1, 2, 3); }", html, StringComparison.Ordinal);
        Assert.Empty(_app.Dialogs.Errors); // the remote image is the document's policy (blocked), not an omission
    }

    private void SaveFileRequestAssert(Shell.SaveFileRequest request)
    {
        Assert.Equal("Export to HTML", request.Title);
        Assert.Equal("page-export.html", request.SuggestedFileName); // not the document's own name
        Assert.Equal(Path.GetDirectoryName(_docPath), request.InitialDirectory);
    }

    [Fact]
    public async Task The_export_is_the_buffer_with_unsaved_edits_and_the_document_is_never_written()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        byte[] before = await File.ReadAllBytesAsync(_docPath, Ct);
        DateTime written = File.GetLastWriteTimeUtc(_docPath);
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "<!-- unsaved édition -->")]);
        Assert.True(tab.IsDirty);
        tab.HtmlScriptsOverride = false; // the page itself, not wrapped in the scripts frame

        string html = await ExportAsync(tab);

        Assert.Contains("<!-- unsaved édition -->", html, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(_docPath, Ct));
        Assert.Equal(written, File.GetLastWriteTimeUtc(_docPath));
        Assert.True(tab.IsDirty); // an export is not a save
    }

    [Fact]
    public async Task Scripts_follow_the_view_default_on_kept_in_a_sandbox_and_disabled_removed()
    {
        DocumentTabViewModel tab = await OpenPageAsync();

        string withScripts = await ExportAsync(tab); // html.scriptsEnabledByDefault is true by default
        Assert.Contains("sandbox=\"allow-scripts allow-top-navigation-by-user-activation\"", withScripts, StringComparison.Ordinal);
        Assert.Contains("document.title = 'ran';", withScripts, StringComparison.Ordinal);

        tab.HtmlScriptsOverride = false; // "Disable scripts" in the view's bar
        string without = await ExportAsync(tab);
        Assert.DoesNotContain("<script", without, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("document.title = 'ran';", without, StringComparison.Ordinal);
        Assert.DoesNotContain("<iframe", without, StringComparison.Ordinal);
        Assert.Contains("script-src 'none'", without, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_files_are_fetched_only_through_the_apps_fetcher_and_only_once_remote_content_is_allowed()
    {
        AttachFetcher();
        DocumentTabViewModel tab = await OpenPageAsync();

        await ExportAsync(tab);
        Assert.Empty(_fetched); // blocked for the document: nothing is fetched

        tab.RemoteContentAllowed = true; // "Load remote content for this document"
        string html = await ExportAsync(tab);

        Assert.Equal(["https://images.example.com/r.png"], _fetched);
        Assert.DoesNotContain("images.example.com", html, StringComparison.Ordinal);
        Assert.Empty(_app.Dialogs.Errors);
    }

    [Fact]
    public async Task Without_a_fetcher_an_allowed_remote_file_is_reported_and_the_file_is_still_written()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        tab.RemoteContentAllowed = true;

        await ExportAsync(tab);

        (string title, string message) = Assert.Single(_app.Dialogs.Errors);
        Assert.Equal("Exported \"page.html\" with omissions", title);
        Assert.Contains(Target, message, StringComparison.Ordinal);
        Assert.Contains("1 file, frame or object the page refers to is not included:", message, StringComparison.Ordinal);
        Assert.Contains("https://images.example.com/r.png: remote files are not available", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_files_and_frames_are_listed_in_the_omissions_message()
    {
        DocumentTabViewModel tab = await OpenPageAsync("<p><img src=\"gone.png\"><iframe src=\"other.html\"></iframe><img src=\".git/x.png\"></p>");

        await ExportAsync(tab);

        string message = Assert.Single(_app.Dialogs.Errors).Message;
        Assert.Contains("3 files, frames or objects the page refers to are not included:", message, StringComparison.Ordinal);
        Assert.Contains("/gone.png: file not found", message, StringComparison.Ordinal);
        Assert.Contains("<iframe> other.html: frames and embedded objects are not included", message, StringComparison.Ordinal);
        Assert.Contains("/.git/x.png: refused", message, StringComparison.Ordinal);
        Assert.True(File.Exists(Target));
    }

    [Fact]
    public async Task Choosing_the_document_itself_is_refused_and_nothing_is_written()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        byte[] before = await File.ReadAllBytesAsync(_docPath, Ct);
        _app.Dialogs.SaveAsAnswers.Enqueue(_docPath.ToUpperInvariant());

        Assert.False(await tab.ExportHtmlAsync(Ct));

        Assert.Contains("replace the document itself", Assert.Single(_app.Dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(_docPath, Ct));
    }

    [Fact]
    public async Task When_the_editor_text_cannot_be_confirmed_nothing_is_written()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        tab.SaveVerifier = _ => Task.FromResult(false);
        _app.Dialogs.SaveAsAnswers.Enqueue(Target);

        Assert.False(await tab.ExportHtmlAsync(Ct));

        Assert.Contains("could not be confirmed", Assert.Single(_app.Dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Target));
    }

    [Fact]
    public async Task Cancelling_the_dialog_writes_nothing()
    {
        DocumentTabViewModel tab = await OpenPageAsync();
        _app.Dialogs.SaveAsAnswers.Enqueue(null);

        Assert.False(await tab.ExportHtmlAsync(Ct));

        Assert.False(Directory.Exists(Path.GetDirectoryName(Target)));
        Assert.Empty(_app.Dialogs.Errors);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public void The_view_and_the_export_share_one_scripts_rule(bool? overrideChoice, bool settingDefault, bool expected)
    {
        var tab = new DocumentTabViewModel(TextDocument.Create("<p>x</p>", DocumentEncoding.Utf8, LineEnding.Lf), new FakeDialogs(), untitledNumber: 1)
        {
            HtmlScriptsOverride = overrideChoice,
        };

        Assert.Equal(expected, tab.HtmlScriptsEnabled(settingDefault));
        Assert.False(tab.HtmlRemoteAllowed(false));
        Assert.True(tab.HtmlRemoteAllowed(true));
        tab.RemoteContentAllowed = true;
        Assert.True(tab.HtmlRemoteAllowed(false));
    }
}

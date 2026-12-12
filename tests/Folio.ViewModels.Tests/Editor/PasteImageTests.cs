using System.Text;
using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The paste-image flow and the editor actions (folio-7aq.15, ADR 0243, 0244) through a real <see cref="BridgeEndpoint"/>
/// with a scripted page and a fake clipboard: the page asks, the host reads the clipboard itself, saves a new file under
/// <c>assets/</c> and answers with the relative path; untitled and read-only documents are refused with a message.
/// </summary>
public sealed class PasteImageTests : IAsyncDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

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

    private DocumentTabViewModel Tab => _tab!;

    /// <summary>A tab for <c>doc.md</c> on disk, or an untitled one, with a session attached and a connected page.</summary>
    private async Task StartAsync(bool untitled = false, bool readOnly = false)
    {
        string path = _dir.File("doc.md");
        if (!untitled)
        {
            await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("# Title\n"), TestContext.Current.CancellationToken);
            if (readOnly)
            {
                File.SetAttributes(path, FileAttributes.ReadOnly);
            }
        }

        DocumentLoadResult? load = untitled ? null : await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(async () =>
        {
            _tab = untitled ? DocumentTabViewModel.CreateUntitled(1, _dialogs) : new DocumentTabViewModel(load!.Document!, _dialogs);
            if (readOnly)
            {
                await _tab.RefreshFileAttributesAsync();
            }

            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US", _clipboard);
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _session!.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenAsync()
    {
        DocOpenPayload payload = await _session!.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        _session.NotifyDocumentOpened(result.Version);
    }

    private Task<Envelope> PasteAsync(string? docId = null) =>
        _page.RequestEnvelopeAsync(BridgeMessages.ClipboardPasteImage, new ClipboardPasteImagePayload { DocId = docId ?? _session!.DocId });

    private static string RelativePath(Envelope reply)
    {
        Assert.Null(reply.Error);
        return reply.Payload!.Value.Deserialize(BridgeJsonContext.Default.ClipboardPasteImageResult)!.RelativePath;
    }

    private string AssetsDir => Path.Combine(_dir.Path, "assets");

    [Fact]
    public async Task Saves_the_clipboard_image_beside_the_document_and_answers_with_the_relative_path()
    {
        await StartAsync();
        _clipboard.Image = new ClipboardImage(Png, ".png");

        string relative = RelativePath(await PasteAsync());

        Assert.Matches(@"^assets/image-\d{8}-\d{6}\.png$", relative);
        Assert.Equal(Png, await File.ReadAllBytesAsync(Path.Combine(_dir.Path, relative), TestContext.Current.CancellationToken));
        Assert.Equal(1, _clipboard.ImageReads);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Two_pastes_keep_both_images()
    {
        await StartAsync();
        _clipboard.Image = new ClipboardImage(Png, ".png");

        string first = RelativePath(await PasteAsync());
        _clipboard.Image = new ClipboardImage([0x89, 0x50, 0x4E, 0x47, 9], ".png");
        string second = RelativePath(await PasteAsync());

        Assert.NotEqual(first, second);
        Assert.Equal(2, Directory.GetFiles(AssetsDir).Length);
    }

    [Fact]
    public async Task The_document_text_is_not_touched_by_the_host()
    {
        await StartAsync();
        _clipboard.Image = new ClipboardImage(Png, ".png");

        await PasteAsync();

        await _ui.RunAsync(() =>
        {
            Assert.False(Tab.IsDirty);
            Assert.Equal("# Title\n", Tab.Document.Text);
            return Task.CompletedTask;
        });
        Assert.Equal("# Title\n", await File.ReadAllTextAsync(Tab.FilePath!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_untitled_document_is_refused_with_a_message_and_writes_nothing()
    {
        await StartAsync(untitled: true);
        _clipboard.Image = new ClipboardImage(Png, ".png");

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.Forbidden, reply.Error!.Code);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count == 1, "the message"));
        Assert.Contains("Save", _dialogs.Errors[0].Title, StringComparison.Ordinal);
        Assert.Equal(0, _clipboard.ImageReads);
        Assert.False(Directory.Exists(AssetsDir));
    }

    [Fact]
    public async Task A_read_only_document_is_refused_with_a_message_and_writes_nothing()
    {
        await StartAsync(readOnly: true);
        _clipboard.Image = new ClipboardImage(Png, ".png");

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.Forbidden, reply.Error!.Code);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count == 1, "the message"));
        Assert.Contains("read-only", _dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(AssetsDir));
        File.SetAttributes(Tab.FilePath!, FileAttributes.Normal);
    }

    [Fact]
    public async Task No_image_on_the_clipboard_is_not_found_and_silent()
    {
        await StartAsync();

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.NotFound, reply.Error!.Code);
        Assert.Empty(_dialogs.Errors);
        Assert.False(Directory.Exists(AssetsDir));
    }

    [Fact]
    public async Task A_clipboard_held_by_another_program_is_reported_not_silent()
    {
        // folio-9om: the page has already cancelled the browser's paste, so a busy clipboard must not look like "no image".
        await StartAsync();
        _clipboard.Image = new ClipboardImage(Png, ".png");
        _clipboard.ImageFailure = new ClipboardUnavailableException(busy: true, unchecked((int)0x80070005), attempts: 8, TimeSpan.FromMilliseconds(400));

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.Internal, reply.Error!.Code);
        Assert.NotEqual(ErrorCode.NotFound, reply.Error.Code);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count == 1, "the message"));
        Assert.Equal("Cannot paste the image", _dialogs.Errors[0].Title);
        Assert.Contains("Another program is using the clipboard", _dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("Try again", _dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.Equal(1, _clipboard.ImageReads);
        Assert.False(Directory.Exists(AssetsDir));
    }

    [Fact]
    public async Task A_clipboard_that_cannot_be_read_for_another_reason_is_reported_with_its_code()
    {
        await StartAsync();
        _clipboard.ImageFailure = new ClipboardUnavailableException(busy: false, unchecked((int)0x80004005), attempts: 1, TimeSpan.Zero);

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.Internal, reply.Error!.Code);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count == 1, "the message"));
        Assert.Contains("0x80004005", _dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(AssetsDir));
    }

    [Fact]
    public void The_unavailable_exception_keeps_its_code_and_counts()
    {
        var busy = new ClipboardUnavailableException(busy: true, unchecked((int)0x800401D0), attempts: 8, TimeSpan.FromMilliseconds(400));

        Assert.True(busy.Busy);
        Assert.Equal(unchecked((int)0x800401D0), busy.HResult);
        Assert.Equal(8, busy.Attempts);
        Assert.Equal(TimeSpan.FromMilliseconds(400), busy.Elapsed);
        Assert.IsAssignableFrom<IOException>(busy);
        Assert.False(new ClipboardUnavailableException(busy: false, unchecked((int)0x80004005), 1, TimeSpan.Zero).Busy);
    }

    [Fact]
    public async Task A_request_for_another_document_is_not_found()
    {
        await StartAsync();
        _clipboard.Image = new ClipboardImage(Png, ".png");

        Envelope reply = await PasteAsync("someone-else");

        Assert.Equal(ErrorCode.NotFound, reply.Error!.Code);
        Assert.Equal(0, _clipboard.ImageReads);
    }

    [Fact]
    public async Task A_file_named_assets_is_reported_and_left_alone()
    {
        await StartAsync();
        File.WriteAllText(AssetsDir, "mine");
        _clipboard.Image = new ClipboardImage(Png, ".png");

        Envelope reply = await PasteAsync();

        Assert.Equal(ErrorCode.Internal, reply.Error!.Code);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count == 1, "the message"));
        Assert.Contains("is a file", _dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.Equal("mine", File.ReadAllText(AssetsDir));
    }

    // ---- editor.action -----------------------------------------------------------------------------------

    [Fact]
    public async Task Requesting_the_format_table_action_sends_editor_action_to_the_page()
    {
        await StartAsync();

        await _ui.RunAsync(() =>
        {
            Tab.RequestEditorAction(EditorActions.FormatTable);
            return Task.CompletedTask;
        });

        await _page.WaitForAsync("editor.action");
        EditorActionPayload sent = _page.LastEvent(BridgeMessages.EditorAction)!;
        Assert.Equal(_session!.DocId, sent.DocId);
        Assert.Equal("formatTable", sent.Action);
    }
}

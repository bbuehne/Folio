using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Image files over the bridge (folio-d64.9, ADR 0875), against a scripted page: the document carries no text, <c>image.show</c> says what
/// to show, and an image above a limit gets no address at all.
/// </summary>
public sealed class BridgeSessionImageTests : IAsyncDisposable
{
    private const string Show = "image.show";

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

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

    private async Task<ImageShowPayload> StartAsync(byte[] bytes, string name = "a b#1.png")
    {
        string path = _dir.Write(name, bytes);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs, viewMode: ViewMode.Rendered);
            var commands = new CommandRegistry();
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, commands, "en-US");
            _session = new BridgeSession(_tab, context, commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync(Show);
        return _page.LastEvent(BridgeMessages.ImageShow)!;
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await _session!.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        _session.NotifyDocumentOpened(result.Version);
    }

    [Fact]
    public async Task The_page_gets_an_empty_document_and_the_address_of_the_picture()
    {
        byte[] bytes = FakePng.Of(640, 480);
        ImageShowPayload image = await StartAsync(bytes);

        DocOpenPayload open = Assert.Single(_page.OpenPayloads);
        Assert.Equal(("image", string.Empty, true), (open.LanguageId, open.Content, open.ReadOnly));
        Assert.Equal($"{open.ContentPolicy!.ResourceBase}a%20b%231.png?v={Tab.Document.Disk!.Sha256}", image.Url);
        Assert.Equal((Tab.Title, "PNG", 640L, 480L, (long)bytes.Length, true), (image.Name, image.Format, image.Width, image.Height, image.Bytes, image.Complete));
        Assert.Null(image.Problem);
        // The host serves exactly this file for it.
        DocumentFileResult served = DocumentFolderFiles.Resolve(_dir.Path, new Uri(image.Url!).Host, image.Url!);
        Assert.Equal(Tab.FilePath, served.Path, ignoreCase: true);
    }

    [Fact]
    public async Task A_rewritten_image_is_shown_from_a_new_address_and_an_unchanged_one_is_not_sent_again()
    {
        ImageShowPayload first = await StartAsync(FakePng.Of(4, 4));

        await _ui.RunAsync(async () => Assert.True(await Tab.RevertAsync(Ct))); // the same bytes
        await File.WriteAllBytesAsync(Tab.FilePath!, FakePng.Of(9, 9, complete: false), Ct);
        await _ui.RunAsync(async () => Assert.True(await Tab.RevertAsync(Ct)));
        await _page.WaitForAsync(Show, 2);

        ImageShowPayload second = _page.LastEvent(BridgeMessages.ImageShow)!;
        Assert.Equal(2, _page.Count(Show));
        Assert.NotEqual(first.Url, second.Url);
        Assert.Equal((9L, false), (second.Width, second.Complete));
        Assert.Equal(string.Empty, Tab.Document.Text);
    }

    [Fact]
    public async Task A_file_that_is_a_picture_no_longer_becomes_a_text_document_in_the_page()
    {
        await StartAsync(FakePng.Of(4, 4));
        string asText = Path.Combine(_dir.Path, "notes.md");
        File.Move(Tab.FilePath!, asText);
        await File.WriteAllTextAsync(asText, "# text\n", Ct);

        await _ui.RunAsync(async () =>
        {
            Tab.FollowMove(asText);
            Assert.True(await Tab.RevertAsync(Ct));
        });
        await _page.WaitForAsync("doc.applyEdits");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _page.LastEvent(BridgeMessages.DocSetOptions)?.LanguageId == "markdown", "the page to hear of the format"));

        Assert.Equal("# text\n", _page.Text);
        Assert.True(Tab.IsText);
        Assert.Equal(FormatKind.Markdown, Tab.Format.Kind);
    }

    [Fact]
    public async Task A_picture_of_too_many_pixels_gets_no_address()
    {
        ImageShowPayload image = await StartAsync(FakePng.Of(10_001, 10_000));
        Assert.Null(image.Url);
        Assert.Equal((ImageProblem.TooManyPixels, 10_001L, 10_000L), (image.Problem, image.Width, image.Height));
    }

    [Fact]
    public void Each_limit_has_its_reason()
    {
        const string Base = "https://doc-0123456789abcdef.folio.invalid/";
        var disk = new DiskState(Path.Combine(Path.GetTempPath(), "a.png"), "abc", 100, DateTime.UnixEpoch);
        var good = new ImageInfo(ImageFormat.Png, 10_000, 10_000, true);

        ImageShowPayload Of(DiskState d, ImageInfo? image, string? folder) => BridgeSession.DescribeImage("d", "a.png", d, image, folder);

        Assert.Equal(Base + "a.png?v=abc", Of(disk, good, Base).Url); // exactly 100 million pixels
        Assert.Equal((ImageProblem.TooManyPixels, null), (Of(disk, good with { Width = 10_001 }, Base).Problem, Of(disk, good with { Width = 10_001 }, Base).Url));
        Assert.Equal((ImageProblem.TooLarge, null), (Of(disk with { Length = DocumentFolderFiles.MaxFileBytes + 1 }, good, Base).Problem, Of(disk with { Length = DocumentFolderFiles.MaxFileBytes + 1 }, good, Base).Url));
        Assert.Equal((ImageProblem.Unreadable, null), (Of(disk, null, Base).Problem, Of(disk, null, Base).Url));
        Assert.Equal((ImageProblem.NotServed, null), (Of(disk, good, null).Problem, Of(disk, good, null).Url));
    }
}

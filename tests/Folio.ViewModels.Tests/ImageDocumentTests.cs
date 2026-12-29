using System.Buffers.Binary;
using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests;

/// <summary>Bytes with the structure of a PNG. The pixels are no real picture, which nothing in the host looks at.</summary>
internal static class FakePng
{
    public static byte[] Of(int width, int height, byte seed = 1, bool complete = true)
    {
        static byte[] Chunk(string type, byte[] data) => [.. Big(data.Length), .. Encoding.ASCII.GetBytes(type), .. data, 0, 0, 0, 0];
        static byte[] Big(int value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            return bytes;
        }

        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. Chunk("IHDR", [.. Big(width), .. Big(height), 8, 6, 0, 0, 0]),
            .. Chunk("IDAT", [seed, 0, 0x0A, 0x0D]),
            .. complete ? Chunk("IEND", []) : [],
        ];
    }
}

/// <summary>
/// Image files in a tab (folio-d64.9, ADR 0875): opened by every usual way, with every command that works on text off, never written,
/// restored with the session, loaded again when the file is rewritten, and left out of the history.
/// </summary>
public sealed class ImageDocumentTests
{
    /// <summary>The commands that would read, search, compare, change or write the text of a document.</summary>
    public static TheoryData<string> TextCommands =>
    [
        CommandIds.FileSave, CommandIds.FileSaveAs,
        CommandIds.EncodingChange, CommandIds.EncodingSaveWith, CommandIds.EncodingReopenWith, CommandIds.LineEndingChange, CommandIds.LineEndingLf, CommandIds.LineEndingCrLf,
        CommandIds.SearchFind, CommandIds.SearchFindNext, CommandIds.SearchFindPrevious, CommandIds.SearchReplace,
        CommandIds.EditUndo, CommandIds.EditRedo, CommandIds.EditCut, CommandIds.EditCopy, CommandIds.EditPaste, CommandIds.EditSelectAll,
        CommandIds.EditAddComment, CommandIds.EditCopyOpenComments, CommandIds.MarkdownFormatTable,
        CommandIds.ViewRaw, CommandIds.ViewSplit,
        CommandIds.ViewFollowEnd, CommandIds.ViewNextChange, CommandIds.ViewPreviousChange, CommandIds.ViewClearChangeMarks,
        CommandIds.ViewShowWhatChanged, CommandIds.ViewShowChangesSinceCommit,
    ];

    private static async Task<DocumentTabViewModel> OpenAsync(TestApp t, string name, byte[] bytes)
    {
        WindowViewModel window = t.App.MostRecentWindow ?? t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(t.Temp.Write(name, bytes), Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        return result.Tab!;
    }

    private static FolioCommand Command(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command), $"{id} is not registered");
        return command!;
    }

    // ---- formats ----

    [Theory]
    [InlineData("a.png", "PNG image")]
    [InlineData("a.JPG", "JPEG image")]
    [InlineData("a.jpeg", "JPEG image")]
    [InlineData("a.gif", "GIF image")]
    [InlineData("a.webp", "WebP image")]
    public void Raster_images_have_one_view_and_no_text(string name, string displayName)
    {
        FormatInfo format = FormatInfo.FromPath(name);
        Assert.Equal((FormatKind.Image, "image", displayName), (format.Kind, format.LanguageId, format.DisplayName));
        Assert.Equal([ViewMode.Rendered], format.AvailableViewModes);
        Assert.False(format.HasIsolatedRenderedView);
        Assert.True(FormatInfo.IsKnownExtension(name));
        Assert.True(RasterImage.IsRasterPath(name));
        Assert.Contains(FormatInfo.OpenFilters, f => f.Name == "Images" && f.Extensions.Contains(Path.GetExtension(name)[1..], StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Svg_is_text_with_every_view()
    {
        FormatInfo format = FormatInfo.FromPath("a.svg");
        Assert.Equal((FormatKind.Svg, "svg"), (format.Kind, format.LanguageId));
        Assert.Equal([ViewMode.Raw, ViewMode.Rendered, ViewMode.Split], format.AvailableViewModes);
        Assert.False(RasterImage.IsRasterPath("a.svg"));
        Assert.Equal(".svg", format.DefaultExtension);
    }

    [Theory]
    [InlineData(DefaultViewMode.Raw)]
    [InlineData(DefaultViewMode.Rendered)]
    [InlineData(DefaultViewMode.Split)]
    public void An_image_opens_rendered_whatever_the_setting_says(DefaultViewMode preferred) =>
        Assert.Equal(ViewMode.Rendered, OpenViewMode.ForOpenedFile(FormatInfo.FromPath("a.png"), preferred, string.Empty, 1));

    // ---- the tab ----

    [Theory]
    [MemberData(nameof(TextCommands))]
    public async Task Commands_that_work_on_text_are_off_for_an_image(string id)
    {
        using var t = new TestApp();
        await OpenAsync(t, "notes.md", "# text\n"u8.ToArray());
        DocumentTabViewModel tab = await OpenAsync(t, "shot.png", FakePng.Of(640, 480));
        Assert.Same(tab, t.App.MostRecentWindow!.ActiveTab);

        Assert.False(Command(t, id).IsEnabled, id);
    }

    [Fact]
    public async Task An_image_opens_clean_and_nothing_can_write_it()
    {
        using var t = new TestApp();
        byte[] bytes = FakePng.Of(640, 480);
        DocumentTabViewModel tab = await OpenAsync(t, "shot.png", bytes);

        Assert.False(tab.IsText);
        Assert.True(tab.IsReadOnly);
        Assert.False(tab.IsDirty);
        Assert.Equal(ViewMode.Rendered, tab.ViewMode);
        Assert.Null(tab.ReadOnlyMessage); // no bar over a picture
        Assert.Equal((string.Empty, string.Empty, string.Empty), (tab.EncodingDisplay, tab.LineEndingDisplay, tab.WordCountDisplay));
        Assert.Contains(tab.FilePath!, t.Recent.Files.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);

        Assert.False(await tab.SaveAsAsync(Ct));
        await tab.SaveAsync(Ct);
        Assert.False(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8));
        Assert.False(await tab.ReopenWithEncodingAsync(TextEncodingKind.Utf8));
        Assert.False(await tab.ChangeLineEndingsAsync(LineEnding.Lf));
        await tab.ChangeEncodingAsync();
        Assert.Empty(t.Dialogs.SaveRequests);
        Assert.Empty(t.Dialogs.Choices);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(tab.FilePath!, Ct));
        Assert.True(await tab.ConfirmCloseAsync(Ct));
        Assert.Empty(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Revert_reads_the_image_again()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = await OpenAsync(t, "shot.png", FakePng.Of(4, 4));
        await File.WriteAllBytesAsync(tab.FilePath!, FakePng.Of(9, 9), Ct);

        Assert.True(await tab.RevertAsync(Ct));

        Assert.Equal(9, tab.Document.Image!.Width);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Text_is_not_saved_under_the_name_of_an_image()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = await OpenAsync(t, "notes.md", "# text\n"u8.ToArray());
        byte[] picture = FakePng.Of(4, 4);
        string target = t.Temp.Write("shot.PNG", picture);
        t.Dialogs.SaveAsAnswers.Enqueue(target);

        Assert.False(await tab.SaveAsAsync(Ct));

        Assert.Contains("image", Assert.Single(t.Dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Equal(picture, await File.ReadAllBytesAsync(target, Ct));
        Assert.EndsWith("notes.md", tab.FilePath, StringComparison.Ordinal);
        Assert.True(tab.IsText);
    }

    [Fact]
    public async Task A_renamed_file_changes_kind_when_it_is_read_again()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = await OpenAsync(t, "notes.md", "text\n"u8.ToArray());
        string asImage = t.Temp.File("notes.png");
        File.Move(tab.FilePath!, asImage);
        tab.FollowMove(asImage);
        Assert.True(tab.IsText); // the text is still there, and is shown as text
        Assert.Equal((FormatKind.Text, ViewMode.Raw), (tab.Format.Kind, tab.ViewMode));

        Assert.True(await tab.RevertAsync(Ct));
        Assert.False(tab.IsText);
        Assert.Equal((FormatKind.Image, ViewMode.Rendered), (tab.Format.Kind, tab.ViewMode));

        string asText = t.Temp.File("notes.txt");
        File.Move(asImage, asText);
        tab.FollowMove(asText);
        Assert.Equal((FormatKind.Image, ViewMode.Rendered), (tab.Format.Kind, tab.ViewMode)); // still the picture
        Assert.True(await tab.RevertAsync(Ct));
        Assert.Equal("text\n", tab.Document.Text);
        Assert.Equal((FormatKind.Text, ViewMode.Raw, "UTF-8", "1 word"), (tab.Format.Kind, tab.ViewMode, tab.EncodingDisplay, tab.WordCountDisplay));
    }

    // ---- the session ----

    [Fact]
    public async Task The_session_restores_an_image_and_keeps_no_copy_of_it()
    {
        using var t = new TestApp();
        AppPaths paths = AppPaths.Resolve(t.Temp.File("session"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        DocumentTabViewModel tab = await OpenAsync(t, "shot.png", FakePng.Of(640, 480));
        SessionFlushResult exit;
        using (var coordinator = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher))
        using (var writer = new SessionStore(paths))
        {
            exit = await writer.ExitAsync(coordinator.BuildSnapshot(), Ct);
        }

        Assert.Equal(0, exit.BuffersWritten);
        using var restored = new TestApp();
        using var reader = new SessionStore(paths);
        using var session = new SessionCoordinator(restored.App, new FakePersistence(), restored.Dispatcher);
        await session.RestoreAsync(await reader.RestoreAsync(Ct), [new PlacementRect(0, 0, 1920, 1040)], Ct);

        DocumentTabViewModel again = Assert.Single(Assert.Single(restored.App.Windows).Tabs);
        Assert.Equal(tab.FilePath, again.FilePath, ignoreCase: true);
        Assert.Equal((false, false, ViewMode.Rendered), (again.IsText, again.IsDirty, again.ViewMode));
        Assert.Equal(640, again.Document.Image!.Width);
    }

    // ---- changes and history ----

    [Fact]
    public async Task A_rewritten_image_is_loaded_again_and_never_recorded()
    {
        using var t = new TestApp();
        using var source = new FakeChangeSource();
        using var settings = new SettingsHarness();
        var time = new FakeTimeProvider();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), time);
        var service = new ExternalChangeService(
            source, t.Dispatcher, t.Dialogs, t.App.CloseTabFromNoticeAsync, settings.Store, NullLogger.Instance, time, options: null, startReader: false);
        t.App.AttachChangeMonitor(service);
        AppPaths paths = AppPaths.Resolve(t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        HistoryStore store = HistoryStore.For(paths, clock: time);
        var recorder = new HistoryRecorder(store, clock: time);
        t.App.AttachHistory(recorder);
        DocumentTabViewModel tab = await OpenAsync(t, "shot.png", FakePng.Of(4, 4));
        DocumentTabViewModel text = await OpenAsync(t, "a.md", "text\n"u8.ToArray());
        Assert.NotNull(tab.History);

        byte[] next = FakePng.Of(9, 9);
        await File.WriteAllBytesAsync(tab.FilePath!, next, Ct);
        string sha = ContentHash.Compute(next);
        await service.DeliverAsync(new FileChange(
            time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, tab.Document.Disk!.Sha256, new FileContentSnapshot(sha, next.Length, time.GetUtcNow().UtcDateTime, next)));
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal((9, sha), (tab.Document.Image!.Width, tab.Document.Disk!.Sha256));
        Assert.False(tab.IsDirty);
        Assert.True(await tab.RevertAsync(Ct));
        await recorder.WhenIdleAsync(Ct);
        Assert.Empty((await store.ListAsync(tab.FilePath!, Ct)).Entries);
        Assert.Single((await store.ListAsync(text.FilePath!, Ct)).Entries); // the recorder does work
        await recorder.ShutdownAsync(TimeSpan.FromSeconds(5));
    }
}

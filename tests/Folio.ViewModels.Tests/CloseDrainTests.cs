using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Ipc;
using Folio.Core.Session;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Xunit;
using BridgeThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Closing a tab or window and exiting ask the page for edits it has not sent before they decide (folio-yzu.3, ADR 0854): typing just
/// before Ctrl+W, the title bar's X or Exit counts, also typing during the exit write.
/// </summary>
public sealed class CloseDrainTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Closing_a_tab_whose_page_holds_an_unsent_edit_asks_and_keeps_the_tab_on_cancel()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        tab.PageLink = new Page(tab) { Unsent = "typed " };
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        Assert.False(await window.CloseTabAsync(tab, Ct));

        Assert.Contains(tab, window.Tabs);
        Assert.Equal("typed a\n", tab.Document.Text);
        Assert.Single(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Closing_a_window_drains_every_tab_and_one_prompt_lists_them()
    {
        using var t = new TestApp();
        t.App.NewWindow();
        WindowViewModel window = t.App.NewWindow();
        foreach (string name in new[] { "a.md", "b.md" })
        {
            DocumentTabViewModel tab = (await window.OpenDocumentAsync(t.Temp.Write(name, "x\n"), Ct)).Tab!;
            tab.PageLink = new Page(tab) { Unsent = "typed " };
        }

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        Assert.False(await window.CloseAsync(Ct));

        Assert.Equal(2, Assert.Single(t.Dialogs.UnsavedPrompts).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_that_does_not_answer_holds_the_close_for_a_short_time_only_then_the_user_decides(bool closeAnyway)
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        var page = new Page(tab) { Answers = false };
        tab.PageLink = page;
        t.Dialogs.ConfirmAnswers.Enqueue(closeAnyway);

        Assert.Equal(closeAnyway, await window.CloseTabAsync(tab, Ct));

        Assert.Equal(CloseGuard.DrainBound, Assert.Single(page.Bounds));
        Assert.Contains("a.md", Assert.Single(t.Dialogs.Confirms).Message, StringComparison.Ordinal);
        Assert.Empty(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Exit_with_hot_exit_puts_the_unsent_edit_in_the_session()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        tab.PageLink = new Page(tab) { Unsent = "typed " };
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        Assert.True(await t.App.ExitAsync(Ct));

        TabSnapshot saved = Assert.Single(Assert.Single(store.Exits).Windows.SelectMany(w => w.Tabs));
        Assert.True(saved.IsDirty);
        Assert.Equal("typed a\n", saved.Document.Text);
    }

    [Fact]
    public async Task An_edit_made_while_the_exit_writes_is_written_too()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        var page = new Page(tab);
        tab.PageLink = page;
        var store = new FakePersistence();
        store.ExitResult = _ =>
        {
            if (store.Exits.Count == 1)
            {
                page.Unsent = "late ";
            }

            return new SessionFlushResult(true, true, [], 0, 0, 0, []);
        };
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Equal(2, store.Exits.Count);
        Assert.Equal(1, store.ResumeCalls);
        Assert.Equal("late a\n", store.Exits[^1].Windows[0].Tabs[0].Document.Text);
        Assert.Empty(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Without_hot_exit_an_edit_made_while_the_exit_writes_is_asked_about()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        var page = new Page(tab);
        tab.PageLink = page;
        var store = new FakePersistence { HotExitEnabled = false };
        store.ExitResult = _ =>
        {
            page.Unsent = "late ";
            return new SessionFlushResult(true, true, [], 0, 0, 0, []);
        };
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        Assert.False(await t.App.ExitAsync(Ct));

        Assert.Single(t.Dialogs.UnsavedPrompts);
        Assert.Single(t.App.Windows);
        Assert.Equal("late a\n", tab.Document.Text);
    }

    /// <summary>A page with an edit it has not sent yet; draining sends it.</summary>
    private sealed class Page(DocumentTabViewModel tab) : IEditorPageLink
    {
        public string? Unsent { get; set; }

        public bool Answers { get; init; } = true;

        public List<TimeSpan> Bounds { get; } = [];

        public Task<bool> DrainAsync(TimeSpan timeout)
        {
            Bounds.Add(timeout);
            if (Unsent is { } text)
            {
                Unsent = null;
                tab.ApplyEdits([TextEdit.Insert(1, 1, text)]);
            }

            return Task.FromResult(Answers);
        }

        public Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<HtmlExportAttempt> ExportHtmlAsync(BridgeThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

using Folio.ViewModels.Documents;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The open path the display commands of <c>folio mcp</c> use (ADR 0714, folio-cat): a path that is already open, or that
/// another request opens at the same moment, only has its tab selected; no window is activated. The ordinary open path
/// (second launch, Open dialog) still brings the window forward, as before.
/// </summary>
public sealed class DisplayOpenActivationTests
{
    [Fact]
    public async Task A_path_already_open_in_another_window_is_selected_there_without_activating_any_window()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel opened = (await w1.OpenDocumentAsync(path, Ct)).Tab!;
        w1.NewDocument(); // the file's tab is no longer the selected one
        t.WindowManager.Activated.Clear();

        OpenDocumentResult quiet = await w2.OpenDocumentAsync(path, bringForward: false, Ct);

        Assert.Equal(OpenStatus.Activated, quiet.Status);
        Assert.Same(opened, quiet.Tab);
        Assert.Same(opened, w1.ActiveTab);
        Assert.Empty(t.WindowManager.Activated);
        Assert.Same(w2, t.App.MostRecentWindow); // not made the most recent window either

        // The ordinary path is unchanged: it brings that window forward.
        w1.NewDocument();
        OpenDocumentResult normal = await w2.OpenDocumentAsync(path, Ct);
        Assert.Same(opened, normal.Tab);
        Assert.Equal([w1], t.WindowManager.Activated);
        Assert.Same(w1, t.App.MostRecentWindow);
    }

    [Fact]
    public async Task A_display_open_that_joins_another_open_of_the_same_path_activates_no_window()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("b.md", "b\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        t.WindowManager.Activated.Clear();

        // Both start before either finishes loading: the second shares the first's load (one tab), then finds the tab.
        Task<OpenDocumentResult> first = w1.OpenDocumentAsync(path, Ct);
        Task<OpenDocumentResult> second = w2.OpenDocumentAsync(path, bringForward: false, Ct);
        OpenDocumentResult[] results = await Task.WhenAll(first, second);

        Assert.Equal(OpenStatus.Opened, results[0].Status);
        Assert.Equal(OpenStatus.Activated, results[1].Status);
        Assert.Same(results[0].Tab, results[1].Tab);
        Assert.Single(w1.Tabs);
        Assert.Empty(w2.Tabs);
        Assert.Empty(t.WindowManager.Activated);
    }

    [Fact]
    public async Task An_ordinary_open_that_joins_another_open_of_the_same_path_still_brings_the_window_forward()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("c.md", "c\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        t.WindowManager.Activated.Clear();

        Task<OpenDocumentResult> first = w1.OpenDocumentAsync(path, bringForward: false, Ct);
        Task<OpenDocumentResult> second = w2.OpenDocumentAsync(path, Ct);
        OpenDocumentResult[] results = await Task.WhenAll(first, second);

        Assert.Same(results[0].Tab, results[1].Tab);
        Assert.Equal([w1], t.WindowManager.Activated);
    }
}

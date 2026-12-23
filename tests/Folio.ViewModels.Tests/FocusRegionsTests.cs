using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests;

/// <summary>Region cycling, Focus Next Region / Focus Previous Region (F6, Shift+F6; folio-1nw, ADR 0821).</summary>
public sealed class FocusRegionsTests
{
    private static readonly FocusRegion[] Everything =
    [
        FocusRegion.WindowBanner, FocusRegion.FindInFiles, FocusRegion.TabStrip, FocusRegion.ChangeBanner,
        FocusRegion.WhatChanged, FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline,
    ];

    // ---- visible regions ----

    [Fact]
    public void The_order_is_the_window_reading_order()
    {
        Assert.Equal(
            [FocusRegion.WindowBanner, FocusRegion.FindInFiles, FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.ChangeBanner,
             FocusRegion.WhatChanged, FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline, FocusRegion.History, FocusRegion.Comments, FocusRegion.Activity, FocusRegion.Problems, FocusRegion.Inbox],
            FocusRegions.Order);
    }

    [Fact]
    public void Everything_shown_is_listed_once_in_order_whatever_order_the_page_reported()
    {
        var layout = new FocusLayout
        {
            WindowBanner = true,
            FindInFiles = true,
            FolderTree = true, // Find in Files takes the left pane: the tree is not shown with it
            TabStrip = true,
            ChangeBanner = true,
            PageRegions = [FocusRegion.Outline, FocusRegion.Editor, FocusRegion.WhatChanged, FocusRegion.Preview, FocusRegion.Editor],
        };
        Assert.Equal(Everything, FocusRegions.Visible(layout));
    }

    [Fact]
    public void Hidden_regions_are_skipped()
    {
        Assert.Empty(FocusRegions.Visible(new FocusLayout()));
        Assert.Equal([FocusRegion.FolderTree], FocusRegions.Visible(new FocusLayout { FolderTree = true }));
        // A change banner belongs to a tab: without tabs there is none.
        Assert.Equal([FocusRegion.FolderTree], FocusRegions.Visible(new FocusLayout { FolderTree = true, ChangeBanner = true }));
        // Page regions list only page regions, whatever the page claims.
        Assert.Equal(
            [FocusRegion.TabStrip, FocusRegion.Editor],
            FocusRegions.Visible(new FocusLayout { TabStrip = true, PageRegions = [FocusRegion.FindInFiles, FocusRegion.Editor] }));
    }

    [Fact]
    public void An_html_view_is_the_preview_and_comes_after_the_whole_editor_page()
    {
        // Split HTML tab: [editor | outline] in the page, the isolated view to the right of it (ADR 0406).
        var layout = new FocusLayout { TabStrip = true, PageRegions = [FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline], HtmlView = true };
        Assert.Equal([FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Outline, FocusRegion.Preview], FocusRegions.Visible(layout));
    }

    [Fact]
    public async Task A_diff_or_a_version_in_an_html_tab_makes_the_editor_page_the_region_instead_of_the_html_view()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("a.html", "<p>a</p>\n"), Ct);
        DocumentTabViewModel tab = window.ActiveTab!;
        tab.ViewMode = ViewMode.Rendered;
        FocusRegion[] Regions() => [.. FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: null))];
        FocusRegion[] rendered = Regions();
        Assert.Contains(FocusRegion.Preview, rendered);
        Assert.DoesNotContain(FocusRegion.Editor, rendered);

        foreach (DiffKind kind in new[] { DiffKind.Disk, DiffKind.History })
        {
            tab.NoteDiffView(kind, 1);
            Assert.Contains(FocusRegion.Editor, Regions());
            Assert.DoesNotContain(FocusRegion.Preview, Regions());
            tab.NoteDiffView(null, null);
            Assert.Equal(rendered, Regions());
        }
    }

    // ---- next and previous ----

    [Fact]
    public void Next_and_previous_wrap_at_both_ends()
    {
        FocusRegion[] visible = [FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Preview];
        Assert.Equal(FocusRegion.TabStrip, FocusRegions.Next(visible, FocusRegion.FolderTree, forward: true));
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next(visible, FocusRegion.Preview, forward: true));
        Assert.Equal(FocusRegion.Preview, FocusRegions.Next(visible, FocusRegion.FolderTree, forward: false));
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, FocusRegion.Preview, forward: false));
    }

    [Fact]
    public void A_full_cycle_visits_every_shown_region_once_and_comes_back()
    {
        IReadOnlyList<FocusRegion> visible = FocusRegions.Visible(new FocusLayout
        {
            FolderTree = true,
            TabStrip = true,
            PageRegions = [FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline],
        });
        foreach (bool forward in new[] { true, false })
        {
            FocusRegion current = FocusRegion.TabStrip;
            var seen = new List<FocusRegion>();
            for (int i = 0; i < visible.Count; i++)
            {
                current = FocusRegions.Next(visible, current, forward)!.Value;
                seen.Add(current);
            }

            Assert.Equal(FocusRegion.TabStrip, current);
            Assert.Equal(visible.Order(), seen.Order());
        }
    }

    [Fact]
    public void No_current_region_starts_at_the_first_or_last_and_nothing_shown_gives_nothing()
    {
        FocusRegion[] visible = [FocusRegion.TabStrip, FocusRegion.Editor];
        Assert.Equal(FocusRegion.TabStrip, FocusRegions.Next(visible, null, forward: true));
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, null, forward: false));
        Assert.Null(FocusRegions.Next([], FocusRegion.Editor, forward: true));
        Assert.Null(FocusRegions.Next([], null, forward: false));
    }

    [Fact]
    public void A_current_region_that_is_no_longer_shown_counts_from_its_place()
    {
        // The change banner was dismissed, the outline closed, while they had the keyboard.
        FocusRegion[] visible = [FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.Editor];
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, FocusRegion.ChangeBanner, forward: true));
        Assert.Equal(FocusRegion.TabStrip, FocusRegions.Next(visible, FocusRegion.ChangeBanner, forward: false));
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next(visible, FocusRegion.Outline, forward: true));
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, FocusRegion.Outline, forward: false));
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, FocusRegion.WindowBanner, forward: false));
    }

    [Fact]
    public void A_closed_region_counts_from_its_place_also_when_an_html_view_is_last()
    {
        // HTML Split: the outline (in the page) closed while it had the keyboard; the isolated view is drawn right of it.
        FocusRegion[] visible = [FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Preview]; // Preview: the HTML view
        Assert.Equal(FocusRegion.Preview, FocusRegions.Next(visible, FocusRegion.Outline, forward: true, htmlView: true));
        Assert.Equal(FocusRegion.Editor, FocusRegions.Next(visible, FocusRegion.Outline, forward: false, htmlView: true));
        // A Markdown page's own preview is left of its outline.
        Assert.Equal(FocusRegion.TabStrip, FocusRegions.Next(visible, FocusRegion.Outline, forward: true));
        Assert.Equal(FocusRegion.Preview, FocusRegions.Next(visible, FocusRegion.Outline, forward: false));
    }

    // ---- the request's origin ----

    [Fact]
    public void The_argument_says_where_the_key_was_pressed()
    {
        Assert.Equal(new RegionFocusRequest(true, RegionFocusOrigin.Shell), FocusRegions.RequestFrom(null, forward: true));
        Assert.Equal(new RegionFocusRequest(false, RegionFocusOrigin.Shell), FocusRegions.RequestFrom("unexpected", forward: false));
        Assert.Equal(
            new RegionFocusRequest(true, RegionFocusOrigin.RenderedView, FocusRegion.Preview),
            FocusRegions.RequestFrom(FocusRegion.Preview, forward: true));
        Assert.Equal(
            new RegionFocusRequest(false, RegionFocusOrigin.EditorPage, FocusRegion.Outline),
            FocusRegions.RequestFrom(new Dictionary<string, string> { ["from"] = "outline" }, forward: false));
        // The page's focus was in none of its regions, or an unknown value: from the page, region unknown.
        Assert.Equal(
            new RegionFocusRequest(true, RegionFocusOrigin.EditorPage),
            FocusRegions.RequestFrom(new Dictionary<string, string> { ["from"] = "page" }, forward: true));
        Assert.Equal(new RegionFocusRequest(true, RegionFocusOrigin.EditorPage), FocusRegions.RequestFrom(new Dictionary<string, string>(), forward: true));
        // F6 the shell took from the page before the page saw it (ADR 0821): from the page, region unknown.
        Assert.Equal(new RegionFocusRequest(false, RegionFocusOrigin.EditorPage), FocusRegions.RequestFrom(FocusRegions.TakenFromPage, forward: false));
        Assert.Empty(FocusRegions.TakenFromPage);
    }

    [Fact]
    public void Page_regions_map_to_and_from_the_bridge()
    {
        foreach (PageRegion region in Enum.GetValues<PageRegion>())
        {
            Assert.Equal(region, FocusRegions.ToPage(FocusRegions.FromPage(region)));
            Assert.True(FocusRegions.IsPageRegion(FocusRegions.FromPage(region)));
        }

        Assert.Null(FocusRegions.ToPage(FocusRegion.TabStrip));
        Assert.False(FocusRegions.IsPageRegion(FocusRegion.ChangeBanner));
    }

    // ---- layout from the view models ----

    [Fact]
    public async Task The_layout_follows_the_window_folder_tree_find_in_files_tabs_and_view_mode()
    {
        using var t = new TestApp();
        string root = t.Temp.File("ws");
        Directory.CreateDirectory(root);
        string doc = Path.Combine(root, "a.md");
        File.WriteAllText(doc, "# A\n");
        WindowViewModel window = t.App.NewWindow();
        Assert.Empty(FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: false, page: null)));

        await window.OpenFolderAsync(root);
        await window.OpenDocumentAsync(doc, Ct);
        window.ActiveTab!.ViewMode = ViewMode.Split;
        Assert.Equal(
            [FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Preview],
            FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: null)));

        // The page's answer wins over the view mode (it knows the outline and the What changed bar).
        var answer = new PageRegionsAnswer([FocusRegion.WhatChanged, FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline], FocusRegion.Preview);
        Assert.Equal(
            [FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.WhatChanged, FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline],
            FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: answer)));

        // No live page (it failed to start, or is still loading): no page regions at all.
        Assert.Equal([FocusRegion.FolderTree, FocusRegion.TabStrip], FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: false, page: null)));

        window.ActiveTab.ViewMode = ViewMode.Rendered;
        Assert.Equal(
            [FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.Preview],
            FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: null)));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.SearchFindInFiles, null, Ct));
        Assert.Equal(
            [FocusRegion.FindInFiles, FocusRegion.TabStrip, FocusRegion.Preview],
            FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: null)));
    }

    [Fact]
    public async Task An_html_tab_shows_its_page_only_in_raw_and_split_and_its_isolated_view_in_rendered_and_split()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("page.html", "<h1>A</h1>"), Ct);
        DocumentTabViewModel tab = window.ActiveTab!;
        var answer = new PageRegionsAnswer([FocusRegion.Editor, FocusRegion.Outline], null);

        tab.ViewMode = ViewMode.Raw;
        Assert.Equal([FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Outline], FocusRegions.Visible(FocusRegions.LayoutOf(window, true, answer)));
        tab.ViewMode = ViewMode.Split;
        Assert.Equal(
            [FocusRegion.TabStrip, FocusRegion.Editor, FocusRegion.Outline, FocusRegion.Preview],
            FocusRegions.Visible(FocusRegions.LayoutOf(window, true, answer)));
        tab.ViewMode = ViewMode.Rendered;
        Assert.Equal([FocusRegion.TabStrip, FocusRegion.Preview], FocusRegions.Visible(FocusRegions.LayoutOf(window, true, answer)));
        Assert.Equal([FocusRegion.Editor], FocusRegions.DefaultPageRegions(tab));
    }

    // ---- the commands ----

    [Theory]
    [InlineData(CommandIds.WindowFocusNextRegion, "Focus Next Region", "F6", true)]
    [InlineData(CommandIds.WindowFocusPreviousRegion, "Focus Previous Region", "Shift+F6", false)]
    public async Task The_commands_are_in_the_window_category_with_their_keys_and_ask_the_window_to_move_focus(string id, string name, string gesture, bool forward)
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command));
        Assert.Equal(name, command!.DisplayName);
        Assert.Equal("Window", command.Category);
        Assert.Equal(gesture, command.DefaultGesture);

        WindowViewModel window = t.App.NewWindow();
        t.App.Commands.NotifyAllEnabledChanged();
        var requests = new List<RegionFocusRequest>();
        window.RegionFocusRequested += (_, r) => requests.Add(r);

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, null, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, new Dictionary<string, string> { ["from"] = "editor" }, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, FocusRegion.Preview, Ct));
        Assert.Equal(
            [
                new RegionFocusRequest(forward, RegionFocusOrigin.Shell),
                new RegionFocusRequest(forward, RegionFocusOrigin.EditorPage, FocusRegion.Editor),
                new RegionFocusRequest(forward, RegionFocusOrigin.RenderedView, FocusRegion.Preview),
            ],
            requests);
    }

    [Fact]
    public void The_commands_are_listed_in_the_palette_with_their_keys_and_forwarded_from_the_editor_page()
    {
        using var t = new TestApp();
        var palette = new CommandPaletteViewModel(t.App.Commands);
        Assert.Equal("F6", palette.Items.Single(i => i.Id == CommandIds.WindowFocusNextRegion).GestureText);
        Assert.Equal("Shift+F6", palette.Items.Single(i => i.Id == CommandIds.WindowFocusPreviousRegion).GestureText);

        // ADR 0123: function keys are forwarded from the page, so F6 pressed in Monaco or the preview reaches the host.
        IReadOnlyList<ForwardedShortcut> table = EditorShortcuts.FromCommands(t.App.Commands.Commands);
        Assert.Contains(table, s => s.Chord == "F6" && s.CommandId == CommandIds.WindowFocusNextRegion);
        Assert.Contains(table, s => s.Chord == "Shift+F6" && s.CommandId == CommandIds.WindowFocusPreviousRegion);
    }
}

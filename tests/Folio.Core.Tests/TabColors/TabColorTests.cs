using System.Text.Json.Nodes;
using Folio.Core.Paths;
using Folio.Core.TabColors;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.TabColors;

/// <summary>Tab colors in Core (folio-7s4, ADR 0823): palette, precedence, project roots and the rule store.</summary>
public sealed class TabColorTests
{
    // ---- palette ----

    [Fact]
    public void The_palette_has_two_sets_of_eight_named_colors_with_unique_ids_and_names()
    {
        Assert.Equal(16, TabColorPalette.All.Count);
        Assert.Equal(Enum.GetValues<TabColor>().Order(), TabColorPalette.All.Select(e => e.Color).Order());
        Assert.Equal(16, TabColorPalette.All.Select(e => e.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(16, TabColorPalette.All.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(2, TabColorPalette.SetCount);
        Assert.Equal(
            [TabColor.Red, TabColor.Orange, TabColor.Yellow, TabColor.Green, TabColor.Teal, TabColor.Blue, TabColor.Purple, TabColor.Pink],
            TabColorPalette.InSet(1).Select(e => e.Color));
        Assert.Equal(
            [TabColor.Brown, TabColor.Olive, TabColor.Lime, TabColor.Cyan, TabColor.Indigo, TabColor.Magenta, TabColor.Slate, TabColor.Coral],
            TabColorPalette.InSet(2).Select(e => e.Color));
        Assert.All(TabColorPalette.All, e => Assert.Equal(e.Id, e.Name.ToLowerInvariant()));
    }

    [Fact]
    public void The_automatic_order_gives_set_1_then_set_2_with_clearly_different_neighbours_in_both_themes()
    {
        IReadOnlyList<TabColor> order = TabColorPalette.AutomaticOrder;
        Assert.Equal(Enum.GetValues<TabColor>().Order(), order.Order()); // every color once
        Assert.All(order.Take(8), c => Assert.Equal(1, TabColorPalette.Get(c).Set));
        Assert.All(order.Skip(8), c => Assert.Equal(2, TabColorPalette.Get(c).Set));

        // CIEDE2000 between neighbours, light and dark values (ADR 0823). Palette order had Red next to Orange at 10.6 in light.
        for (int i = 1; i < order.Count; i++)
        {
            TabColorInfo a = TabColorPalette.Get(order[i - 1]);
            TabColorInfo b = TabColorPalette.Get(order[i]);
            double light = DeltaE2000(a.LightHex, b.LightHex);
            double dark = DeltaE2000(a.DarkHex, b.DarkHex);
            Assert.True(light >= 25 && dark >= 25, $"{a.Name} -> {b.Name}: light {light:F1}, dark {dark:F1}");
        }

        Assert.True(DeltaE2000("#C42B1C", "#B84800") < 25); // the check would have caught Red next to Orange
    }

    private static (double L, double A, double B) Lab(string hex)
    {
        static double Lin(int v)
        {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        int rgb = Convert.ToInt32(hex[1..], 16);
        double r = Lin((rgb >> 16) & 0xFF), g = Lin((rgb >> 8) & 0xFF), bl = Lin(rgb & 0xFF);
        double x = ((r * 0.4124) + (g * 0.3576) + (bl * 0.1805)) / 0.95047;
        double y = (r * 0.2126) + (g * 0.7152) + (bl * 0.0722);
        double z = ((r * 0.0193) + (g * 0.1192) + (bl * 0.9505)) / 1.08883;
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : (7.787 * t) + (16.0 / 116);
        return ((116 * F(y)) - 16, 500 * (F(x) - F(y)), 200 * (F(y) - F(z)));
    }

    // CIEDE2000 (Sharma, Wu and Dalal 2005), kL = kC = kH = 1.
    private static double DeltaE2000(string hex1, string hex2)
    {
        const double Rad = Math.PI / 180;
        (double l1, double a1, double b1) = Lab(hex1);
        (double l2, double a2, double b2) = Lab(hex2);
        double cBar = (Math.Sqrt((a1 * a1) + (b1 * b1)) + Math.Sqrt((a2 * a2) + (b2 * b2))) / 2;
        double g = 0.5 * (1 - Math.Sqrt(Math.Pow(cBar, 7) / (Math.Pow(cBar, 7) + Math.Pow(25, 7))));
        double a1p = a1 * (1 + g), a2p = a2 * (1 + g);
        double c1p = Math.Sqrt((a1p * a1p) + (b1 * b1)), c2p = Math.Sqrt((a2p * a2p) + (b2 * b2));
        double h1 = (Math.Atan2(b1, a1p) / Rad + 360) % 360, h2 = (Math.Atan2(b2, a2p) / Rad + 360) % 360;
        double dh = c1p * c2p == 0 ? 0 : h2 - h1;
        dh = dh > 180 ? dh - 360 : dh < -180 ? dh + 360 : dh;
        double dL = l2 - l1, dC = c2p - c1p, dH = 2 * Math.Sqrt(c1p * c2p) * Math.Sin(dh / 2 * Rad);
        double lBar = (l1 + l2) / 2, cBarP = (c1p + c2p) / 2;
        double hBar = h1 + h2;
        if (c1p * c2p != 0)
        {
            if (Math.Abs(h1 - h2) > 180)
            {
                hBar += hBar < 360 ? 360 : -360;
            }

            hBar /= 2;
        }

        double t = 1 - (0.17 * Math.Cos((hBar - 30) * Rad)) + (0.24 * Math.Cos(2 * hBar * Rad)) + (0.32 * Math.Cos(((3 * hBar) + 6) * Rad)) - (0.2 * Math.Cos(((4 * hBar) - 63) * Rad));
        double dTheta = 30 * Math.Exp(-Math.Pow((hBar - 275) / 25, 2));
        double rc = 2 * Math.Sqrt(Math.Pow(cBarP, 7) / (Math.Pow(cBarP, 7) + Math.Pow(25, 7)));
        double sl = 1 + (0.015 * Math.Pow(lBar - 50, 2) / Math.Sqrt(20 + Math.Pow(lBar - 50, 2)));
        double sc = 1 + (0.045 * cBarP), sh = 1 + (0.015 * cBarP * t);
        double rt = -Math.Sin(2 * dTheta * Rad) * rc;
        return Math.Sqrt(Math.Pow(dL / sl, 2) + Math.Pow(dC / sc, 2) + Math.Pow(dH / sh, 2) + (rt * (dC / sc) * (dH / sh)));
    }

    [Theory]
    [InlineData("blue", TabColor.Blue)]
    [InlineData("BLUE", TabColor.Blue)]
    [InlineData(" Pink ", TabColor.Pink)]
    [InlineData("Teal", TabColor.Teal)]
    [InlineData("magenta", TabColor.Magenta)]
    [InlineData("Slate", TabColor.Slate)]
    public void Ids_and_names_parse_ignoring_case(string text, TabColor expected)
    {
        Assert.True(TabColorPalette.TryParse(text, out TabColor color));
        Assert.Equal(expected, color);
        Assert.Equal(expected, TabColorPalette.ParseOrNull(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("chartreuse")]
    [InlineData("#123456")] // a later build may store hex values; this one reads palette ids only
    [InlineData("1")]
    public void Unknown_text_is_no_color(string? text)
    {
        Assert.False(TabColorPalette.TryParse(text, out _));
        Assert.Null(TabColorPalette.ParseOrNull(text));
    }

    [Fact]
    public void Contrast_follows_WCAG()
    {
        Assert.Equal(21, TabColorPalette.ContrastRatio("#000000", "#FFFFFF"), 3);
        Assert.Equal(1, TabColorPalette.ContrastRatio("#777777", "#777777"), 3);
        Assert.Throws<FormatException>(() => TabColorPalette.ContrastRatio("#12345", "#FFFFFF"));
    }

    // The Fluent backgrounds a tab stripe sits on (window, selected tab, hover fill over the window). The shell test reads the same
    // brushes from the real Fluent dictionaries; these literals (a little wider than Fluent's) keep Core honest on its own.
    [Theory]
    [InlineData(false, "#F3F3F3")]
    [InlineData(false, "#FFFFFF")]
    [InlineData(false, "#E5E5E5")]
    [InlineData(true, "#202020")]
    [InlineData(true, "#1C1C1C")]
    [InlineData(true, "#2D2D2D")]
    public void Every_stripe_of_both_sets_has_at_least_four_to_one_contrast_on_its_theme_backgrounds(bool dark, string background)
    {
        foreach (TabColorInfo info in TabColorPalette.All)
        {
            double ratio = TabColorPalette.ContrastRatio(dark ? info.DarkHex : info.LightHex, background);
            Assert.True(ratio >= TabColorPalette.MinimumContrast, $"{info.Name} on {background}: {ratio:0.00}");
        }
    }

    // ---- precedence ----

    private static readonly TabColorRule[] Nested =
    [
        new(Here(@"C:\work"), TabColor.Slate), // a folder above the repository
        new(Here(@"C:\work\repo"), TabColor.Green), // the repository root
        new(Here(@"C:\work\repo\docs"), TabColor.Blue),
        new(Here(@"C:\work\repo\docs\deep"), TabColor.Red),
        new(Here(@"C:\work\repo\docs\deep\pinned.md"), TabColor.Pink), // a file rule
    ];

    [Fact]
    public void An_untitled_tab_takes_only_its_own_color()
    {
        TabColorResolution r = TabColorRules.Resolve(TabColor.Pink, null, Nested);
        Assert.Equal(new TabColorResolution(TabColor.Pink, TabColorSource.Tab, null), r);
        Assert.Equal("Color: Pink", r.Description);
        Assert.Equal(TabColorResolution.None, TabColorRules.Resolve(null, null, Nested));
    }

    [Fact]
    public void A_file_tab_ignores_an_own_color_its_rules_decide()
    {
        Assert.Equal(TabColor.Red, TabColorRules.Resolve(TabColor.Pink, Here(@"C:\work\repo\docs\deep\a.md"), Nested).Color);
        Assert.Null(TabColorRules.Resolve(TabColor.Pink, Here(@"D:\a.md"), Nested).Color);
    }

    [Theory]
    [InlineData(@"C:\work\repo\docs\deep\pinned.md", TabColor.Pink, TabColorSource.File, @"C:\work\repo\docs\deep\pinned.md")]
    [InlineData(@"C:\work\repo\docs\deep\a.md", TabColor.Red, TabColorSource.Folder, @"C:\work\repo\docs\deep")]
    [InlineData(@"C:\work\repo\docs\deep\more\a.md", TabColor.Red, TabColorSource.Folder, @"C:\work\repo\docs\deep")]
    [InlineData(@"C:\work\repo\docs\a.md", TabColor.Blue, TabColorSource.Folder, @"C:\work\repo\docs")]
    [InlineData(@"C:\work\repo\src\a.md", TabColor.Green, TabColorSource.Folder, @"C:\work\repo")]
    [InlineData(@"C:\work\other\a.md", TabColor.Slate, TabColorSource.Folder, @"C:\work")]
    public void The_deepest_rule_wins_and_a_file_rule_beats_every_folder(string file, TabColor color, TabColorSource source, string rulePath)
    {
        Assert.Equal(new TabColorResolution(color, source, Here(rulePath)), TabColorRules.Resolve(null, Here(file), Nested));
    }

    [Fact]
    public void A_file_rule_colors_only_that_file()
    {
        TabColorRule[] rules = [new(Here(@"C:\docs\a.md"), TabColor.Cyan)];
        Assert.Equal(TabColor.Cyan, TabColorRules.Resolve(null, Here(@"C:\docs\a.md"), rules).Color);
        Assert.Null(TabColorRules.Resolve(null, Here(@"C:\docs\a.md.bak"), rules).Color);
        Assert.Null(TabColorRules.Resolve(null, Here(@"C:\docs\b.md"), rules).Color);
    }

    [Theory]
    [InlineData(@"C:\workshop\a.md")] // a sibling whose name starts like the rule's
    [InlineData(@"D:\repo\a.md")]
    [InlineData("relative\\a.md")]
    public void Files_outside_every_rule_have_no_color(string file)
    {
        Assert.Equal(TabColorResolution.None, TabColorRules.Resolve(null, Here(file), Nested));
        Assert.Null(TabColorResolution.None.Description);
    }

    [Fact]
    public void Paths_compare_without_case_and_after_normalization()
    {
        Assert.Equal(TabColor.Red, TabColorRules.Resolve(null, Here(@"c:\WORK\Repo\Docs\DEEP\A.md"), Nested).Color);
        Assert.Equal(TabColor.Red, TabColorRules.Resolve(null, Here("C:/work/repo/docs/x/../deep/a.md"), Nested).Color);
        Assert.Equal(TabColor.Blue, TabColorRules.Resolve(null, OperatingSystem.IsWindows() ? @"\\?\C:\work\repo\docs\a.md" : Here(@"C:\work\repo\docs\a.md"), Nested).Color);
        Assert.Equal(TabColorSource.File, TabColorRules.Resolve(null, Here(@"C:\WORK\REPO\DOCS\DEEP\PINNED.MD"), Nested).Source);
    }

    [Fact]
    public void A_drive_root_rule_contains_everything_on_the_drive()
    {
        TabColorRule[] rules = [new(Here(@"C:\"), TabColor.Yellow)];
        Assert.Equal(TabColor.Yellow, TabColorRules.Resolve(null, Here(@"C:\a.md"), rules).Color);
        Assert.Equal(TabColor.Yellow, TabColorRules.Resolve(null, Here(@"C:\x\y\a.md"), rules).Color);

        // Another drive has its own root on Windows; elsewhere every volume is below the one root.
        TabColor? elsewhere = OperatingSystem.IsWindows() ? null : TabColor.Yellow;
        Assert.Equal(elsewhere, TabColorRules.Resolve(null, Here(@"D:\a.md"), rules).Color);
    }

    [Fact]
    public void Descriptions_name_the_color_and_where_it_comes_from()
    {
        Assert.Equal("Color: Blue, from folder " + Here(@"C:\work\repo\docs"), TabColorRules.Resolve(null, Here(@"C:\work\repo\docs\a.md"), Nested).Description);
        Assert.Equal("Color: Pink, set on this file", TabColorRules.Resolve(null, Here(@"C:\work\repo\docs\deep\pinned.md"), Nested).Description);
    }

    [Fact]
    public void FolderOf_and_Levels_give_normalized_paths()
    {
        Assert.Equal(Here(@"C:\repo\docs"), TabColorRules.FolderOf(Here("C:/repo/docs/a.md")));
        Assert.Equal(Here(@"C:\"), TabColorRules.FolderOf(Here(@"C:\a.md")));
        Assert.Null(TabColorRules.FolderOf(null));
        Assert.Null(TabColorRules.FolderOf("a.md"));
        Assert.Equal([Here(@"C:\"), Here(@"C:\repo"), Here(@"C:\repo\docs"), Here(@"C:\repo\docs\a.md")], TabColorRules.Levels(Here("C:/repo/docs/a.md")));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal([@"\\server\share", @"\\server\share\a.md"], TabColorRules.Levels(@"\\server\share\a.md")); // a share is a root
        }

        Assert.Empty(TabColorRules.Levels(null));
        Assert.Empty(TabColorRules.Levels("a.md"));
    }

    [Fact]
    public void IsSameOrInside_covers_the_path_itself_and_what_is_inside()
    {
        string root = OperatingSystem.IsWindows() ? Here(@"C:\") : "/";
        string repo = root + "repo";
        Assert.True(TabColorRules.IsSameOrInside(repo, root + "REPO"));
        Assert.True(TabColorRules.IsSameOrInside(repo, Path.Combine(repo, "a.md")));
        Assert.False(TabColorRules.IsSameOrInside(repo, root + "repository"));
    }

    [Fact]
    public void Folder_rules_apply_with_this_platforms_own_paths()
    {
        string root = Path.GetPathRoot(Path.GetTempPath())!;
        string repo = Path.Combine(root, "work", "repo");
        string file = Path.Combine(repo, "docs", "a.md");
        Assert.True(TabColorRules.Contains(root, file));
        Assert.True(TabColorRules.Contains(repo, file));
        Assert.False(TabColorRules.Contains(repo, Path.Combine(root, "work", "repository", "a.md")));

        Assert.Equal(new TabColorResolution(TabColor.Blue, TabColorSource.Folder, repo), TabColorRules.Resolve(null, file, [new(root, TabColor.Red), new(repo, TabColor.Blue)]));
        Assert.Equal(new ProjectRootResult(repo, ProjectRootKind.WorkspaceFolder), ProjectRoot.Find(file, repo, _ => false));
        Assert.Contains("repository repo)", new TabColorResolution(TabColor.Blue, TabColorSource.Automatic, repo).Description, StringComparison.Ordinal);
    }

    // ---- project root ----

    [Fact]
    public void A_git_folder_marks_the_project_root()
    {
        using var dir = new TempTree();
        dir.Folder(@"repo\.git");
        string file = dir.File(@"repo\docs\deep\a.md");

        ProjectRootResult? root = ProjectRoot.Find(file, workspaceRoot: null);

        Assert.Equal(new ProjectRootResult(dir.Path("repo"), ProjectRootKind.GitRepository), root);
    }

    [Fact]
    public void A_git_file_marks_a_worktree_or_submodule_root_and_the_nearest_one_wins()
    {
        using var dir = new TempTree();
        dir.Folder(@"outer\.git");
        dir.File(@"outer\sub\.git", "gitdir: ../.git/modules/sub");
        string file = dir.File(@"outer\sub\notes\a.md");

        Assert.Equal(new ProjectRootResult(dir.Path(@"outer\sub"), ProjectRootKind.GitRepository), ProjectRoot.Find(file, null));
    }

    [Fact]
    public void Without_a_repository_the_workspace_folder_is_the_project_if_it_contains_the_file()
    {
        using var dir = new TempTree();
        string file = dir.File(@"work\docs\a.md");
        string outside = dir.File(@"elsewhere\b.md");

        Assert.Equal(new ProjectRootResult(dir.Path("work"), ProjectRootKind.WorkspaceFolder), ProjectRoot.Find(file, dir.Path("work"), _ => false));
        Assert.Null(ProjectRoot.Find(outside, dir.Path("work"), _ => false));
        Assert.Null(ProjectRoot.Find(file, null, _ => false));
        Assert.Null(ProjectRoot.Find(null, dir.Path("work")));
    }

    [Fact]
    public void A_repository_beats_the_workspace_folder_and_a_failing_check_counts_as_no_marker()
    {
        Assert.Equal(new ProjectRootResult(Here(@"C:\ws\repo"), ProjectRootKind.GitRepository),
            ProjectRoot.Find(Here(@"C:\ws\repo\a.md"), Here(@"C:\ws"), d => string.Equals(d, Here(@"C:\ws\repo"), StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(new ProjectRootResult(Here(@"C:\ws"), ProjectRootKind.WorkspaceFolder),
            ProjectRoot.Find(Here(@"C:\ws\repo\a.md"), Here(@"C:\ws"), _ => throw new UnauthorizedAccessException()));
    }

    [Fact]
    public void The_walk_stops_at_the_drive_root()
    {
        var asked = new List<string>();
        Assert.Null(ProjectRoot.Find(Here(@"C:\a\b\c.md"), null, d => { asked.Add(d); return false; }));
        Assert.Equal([Here(@"C:\a\b"), Here(@"C:\a"), Here(@"C:\")], asked);
    }

    // ---- store ----

    [Fact]
    public void Rules_on_every_level_coexist_and_removing_one_leaves_the_others()
    {
        using TabColorStore store = TabColorStore.InMemory();
        store.SetRule(Here(@"C:\repo"), TabColor.Green);
        store.SetRule(Here(@"C:\repo\docs"), TabColor.Blue);
        store.SetRule(Here(@"C:\repo\docs\a.md"), TabColor.Pink);
        Assert.Equal(3, store.Rules.Count);
        Assert.Equal(TabColor.Pink, store.Resolve(null, Here(@"C:\repo\docs\a.md")).Color);

        Assert.True(store.RemoveRule(Here(@"C:\repo\docs\a.md")));
        Assert.Equal(TabColor.Blue, store.Resolve(null, Here(@"C:\repo\docs\a.md")).Color);
        Assert.True(store.RemoveRule(Here(@"C:\repo\docs")));
        Assert.Equal(TabColor.Green, store.Resolve(null, Here(@"C:\repo\docs\a.md")).Color);
    }

    [Fact]
    public void Moving_a_file_or_folder_moves_its_rules_along()
    {
        using TabColorStore store = TabColorStore.InMemory();
        store.SetRule(Here(@"C:\repo\docs"), TabColor.Blue);
        store.SetRule(Here(@"C:\repo\docs\a.md"), TabColor.Pink);
        store.SetRule(Here(@"C:\repo\docsx"), TabColor.Red); // a sibling with the same prefix stays
        int changes = 0;
        store.Changed += (_, _) => changes++;

        Assert.Equal(1, store.MoveRules(Here(@"C:\repo\docs\a.md"), Here(@"C:\repo\docs\b.md")));
        Assert.Equal(TabColor.Pink, store.RuleAt(Here(@"C:\repo\docs\b.md"))!.Color);
        Assert.Null(store.RuleAt(Here(@"C:\repo\docs\a.md")));

        Assert.Equal(2, store.MoveRules(Here(@"C:\repo\docs"), Here(@"C:\repo\notes")));
        Assert.Equal(TabColor.Blue, store.RuleAt(Here(@"C:\repo\notes"))!.Color);
        Assert.Equal(TabColor.Pink, store.RuleAt(Here(@"C:\repo\notes\b.md"))!.Color);
        Assert.Equal(TabColor.Red, store.RuleAt(Here(@"C:\repo\docsx"))!.Color);
        Assert.Equal(0, store.MoveRules(Here(@"C:\nothing"), Here(@"C:\else")));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Rules_round_trip_through_the_file()
    {
        using var dir = new TempTree();
        using (var store = new TabColorStore(dir.Paths))
        {
            store.SetRule(Here(@"C:\repo"), TabColor.Green);
            store.SetRule(Here(@"C:\repo\docs\"), TabColor.Blue);
            Assert.True(store.Flush());
        }

        using var reopened = new TabColorStore(dir.Paths);
        Assert.Empty(reopened.Diagnostics);
        Assert.Equal(
            [new TabColorRule(Here(@"C:\repo"), TabColor.Green), new TabColorRule(Here(@"C:\repo\docs"), TabColor.Blue)],
            reopened.Rules);
        JsonObject json = JsonNode.Parse(File.ReadAllText(dir.Paths.TabColorsFile))!.AsObject();
        Assert.Equal(1, (int)json["schemaVersion"]!);
        Assert.Equal("blue", (string?)json["rules"]![1]!["color"]);
        Assert.Null(json["rules"]![1]!["scope"]);
        Assert.StartsWith(dir.Paths.StateDirectory, reopened.FilePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void One_rule_per_path_compared_without_case_and_changes_are_announced()
    {
        using var dir = new TempTree();
        using var store = new TabColorStore(dir.Paths);
        int changes = 0;
        store.Changed += (_, _) => changes++;

        store.SetRule(Here(@"C:\Repo"), TabColor.Green);
        store.SetRule(Here(@"c:\repo"), TabColor.Red);
        store.SetRule(Here(@"c:\repo"), TabColor.Red); // no change, no event

        Assert.Equal(2, changes);
        TabColorRule rule = Assert.Single(store.Rules);
        Assert.Equal(TabColor.Red, rule.Color);
        Assert.Equal(TabColor.Red, store.RuleAt(Here(@"C:\REPO\"))!.Color);
        Assert.Equal(TabColor.Red, store.Resolve(null, Here(@"C:\repo\x\a.md")).Color);
        Assert.Equal(TabColor.Teal, store.Resolve(TabColor.Teal, null).Color);

        Assert.True(store.RemoveRule(Here(@"C:\REPO")));
        Assert.False(store.RemoveRule(Here(@"C:\REPO")));
        Assert.False(store.RemoveRule("not absolute"));
        Assert.Equal(3, changes);
        Assert.Empty(store.Rules);
        Assert.Throws<ArgumentException>(() => store.SetRule("relative", TabColor.Red));
    }

    [Fact]
    public void A_missing_file_is_no_rules_and_is_not_created_until_a_change()
    {
        using var dir = new TempTree();
        using (var store = new TabColorStore(dir.Paths))
        {
            Assert.Empty(store.Rules);
            Assert.Empty(store.Diagnostics);
        }

        Assert.False(File.Exists(dir.Paths.TabColorsFile));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    public void A_corrupt_file_loads_as_no_rules_is_kept_until_the_next_change_and_then_backed_up(string garbage)
    {
        using var dir = new TempTree();
        Directory.CreateDirectory(dir.Paths.StateDirectory);
        File.WriteAllText(dir.Paths.TabColorsFile, garbage);

        using var store = new TabColorStore(dir.Paths);
        Assert.Empty(store.Rules);
        Assert.Contains(store.Diagnostics, d => d.Code == TabColorDiagnosticCode.CorruptFile);
        Assert.True(store.Flush());
        Assert.Equal(garbage, File.ReadAllText(dir.Paths.TabColorsFile)); // nothing changed: left alone

        store.SetRule(Here(@"C:\repo"), TabColor.Blue);
        Assert.True(store.Flush());
        Assert.Equal(garbage, File.ReadAllText(dir.Paths.TabColorsFile + ".corrupt"));
        Assert.Contains("\"blue\"", File.ReadAllText(dir.Paths.TabColorsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void Bad_entries_are_skipped_and_a_newer_schema_is_read_best_effort()
    {
        using var dir = new TempTree();
        Directory.CreateDirectory(dir.Paths.StateDirectory);
        File.WriteAllText(dir.Paths.TabColorsFile, HereInJson("""
            { "schemaVersion": 9, "future": true, "rules": [
              { "path": "C:\\ok", "color": "teal", "scope": "project", "extra": 1 },
              { "path": "relative", "color": "red" },
              { "path": "C:\\nocolor", "color": "chartreuse" },
              { "path": "C:\\noscope", "color": "PINK" },
              42 ] }
            """));

        using var store = new TabColorStore(dir.Paths);

        Assert.Equal(
            [new TabColorRule(Here(@"C:\noscope"), TabColor.Pink), new TabColorRule(Here(@"C:\ok"), TabColor.Teal)],
            store.Rules);
        Assert.Contains(store.Diagnostics, d => d.Code == TabColorDiagnosticCode.NewerSchema);
        Assert.Equal(3, store.Diagnostics.Count(d => d.Code == TabColorDiagnosticCode.InvalidEntry));
    }

    [Fact]
    public void An_in_memory_store_never_writes()
    {
        using var store = TabColorStore.InMemory();
        store.SetRule(Here(@"C:\repo"), TabColor.Blue);
        Assert.Null(store.FilePath);
        Assert.True(store.Flush());
        Assert.Single(store.Rules);
    }

    [Fact]
    public void A_failed_write_is_reported_and_cleared_by_the_next_good_one()
    {
        using var dir = new TempTree();
        using var store = new TabColorStore(dir.Paths);
        store.SetRule(Here(@"C:\repo"), TabColor.Blue);
        Assert.True(store.Flush());

        store.SetRule(Here(@"C:\repo"), TabColor.Red);
        using (HeldFile.AgainstReplacing(dir.Paths.TabColorsFile))
        {
            Assert.False(store.Flush());
            Assert.Contains(store.Diagnostics, d => d.Code == TabColorDiagnosticCode.WriteFailed);
        }

        Assert.True(store.Flush());
        Assert.DoesNotContain(store.Diagnostics, d => d.Code == TabColorDiagnosticCode.WriteFailed);
        Assert.Contains("\"red\"", File.ReadAllText(dir.Paths.TabColorsFile), StringComparison.Ordinal);
    }

    /// <summary>A throwaway folder tree and data directory (never the real app data).</summary>
    private sealed class TempTree : IDisposable
    {
        private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "folio-tabcolor-tests-" + Guid.NewGuid().ToString("N"));

        public TempTree()
        {
            Directory.CreateDirectory(_root);
            Paths = AppPaths.Resolve(System.IO.Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException("No real known folders."));
        }

        public AppPaths Paths { get; }

        /// <summary>A path below the tree; <c>\</c> in <paramref name="relative"/> separates folders on every platform.</summary>
        public string Path(string relative) => System.IO.Path.Combine(_root, relative.Replace('\\', System.IO.Path.DirectorySeparatorChar));

        public string Folder(string relative)
        {
            string path = Path(relative);
            Directory.CreateDirectory(path);
            return path;
        }

        public string File(string relative, string text = "x")
        {
            string path = Path(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, text);
            return path;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}

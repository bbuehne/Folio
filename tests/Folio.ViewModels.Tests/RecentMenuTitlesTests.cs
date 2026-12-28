using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The titles of the Mac's Open Recent menu (ADR 0888).</summary>
public sealed class RecentMenuTitlesTests
{
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;
    private static readonly string Home = At("Users", "ann");
    private static readonly char Slash = Path.DirectorySeparatorChar;

    private static string At(params string[] parts) => Path.Combine([Root, .. parts]);

    [Fact]
    public void A_name_that_occurs_once_stands_alone() =>
        Assert.Equal(["a.md", "b.md"], RecentMenuTitles.For([At("Users", "ann", "a.md"), At("work", "b.md")], Home));

    [Fact]
    public void Entries_with_the_same_name_say_their_folder_and_keep_their_place() =>
        Assert.Equal(
            [$"README.md — ~{Slash}one", "b.md", $"readme.md — {At("work", "two")}", "README.md — ~"],
            RecentMenuTitles.For([At("Users", "ann", "one", "README.md"), At("work", "b.md"), At("work", "two", "readme.md"), At("Users", "ann", "README.md")], Home));

    [Fact]
    public void A_folder_beside_the_home_folder_is_not_shortened() =>
        Assert.Equal(
            [$"a.md — {At("Users", "annette")}", "a.md — ~"],
            RecentMenuTitles.For([At("Users", "annette", "a.md"), At("Users", "ann", "a.md")], Home));

    [Fact]
    public void A_drive_or_the_root_shows_its_path() => Assert.Equal([Root], RecentMenuTitles.For([Root], Home));

    [Fact]
    public void An_empty_list_has_no_titles() => Assert.Empty(RecentMenuTitles.For([], Home));
}

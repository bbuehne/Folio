using Folio.Core.Integration;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class UserPathTests
{
    private const string Entry = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\bin";

    [Theory]
    [InlineData(null, Entry)]
    [InlineData("", Entry)]
    [InlineData(@"C:\a", @"C:\a;" + Entry)]
    [InlineData(@"C:\a;", @"C:\a;" + Entry + ";")]
    [InlineData(@"%USERPROFILE%\bin;;C:\b", @"%USERPROFILE%\bin;;C:\b;" + Entry)]
    public void Add_appends_once_and_keeps_everything_else(string? list, string expected)
    {
        Assert.Equal(expected, PathList.Add(list, Entry));
        Assert.Equal(expected, PathList.Add(expected, Entry));
    }

    [Theory]
    [InlineData(@"C:\a")]
    [InlineData(@"C:\a;")]
    [InlineData(@"C:\a;;")]
    [InlineData(@"%LOCALAPPDATA%\Microsoft\WindowsApps;""C:\odd;dir"";C:\Program Files\Git\cmd")]
    [InlineData(@" C:\spaced ;C:\b\")]
    public void Remove_after_Add_gives_back_the_exact_original(string original)
    {
        Assert.Equal(original, PathList.Remove(PathList.Add(original, Entry), Entry));
    }

    [Fact]
    public void Remove_drops_every_copy_however_it_is_spelled_and_nothing_else()
    {
        string list = @"C:\a;" + Entry.ToUpperInvariant() + @";""" + Entry + @""";C:\b;" + Entry + @"\;C:\c";
        Assert.Equal(@"C:\a;C:\b;C:\c", PathList.Remove(list, Entry));
        Assert.Equal(@"C:\a;C:\b", PathList.Remove(@"C:\a;C:\b", Entry));
    }

    [Fact]
    public void An_entry_with_a_semicolon_is_quoted_and_still_recognised()
    {
        string odd = @"C:\odd;dir\FolioApp\current\bin";
        string added = PathList.Add(@"C:\a", odd);
        Assert.Equal(@"C:\a;""C:\odd;dir\FolioApp\current\bin""", added);
        Assert.True(PathList.Contains(added, odd));
        Assert.Equal(@"C:\a", PathList.Remove(added, odd));
    }

    [Fact]
    public void Segments_split_only_at_semicolons_outside_quotes()
    {
        Assert.Equal([@"C:\a", @"""C:\b;c""", "", @"D:\"], PathList.Segments(@"C:\a;""C:\b;c"";;D:\"));
        Assert.Equal([""], PathList.Segments(""));
    }

    [Fact]
    public void A_drive_root_entry_is_not_confused_with_its_trailing_backslash_form()
    {
        Assert.False(PathList.Contains(@"C:", @"C:\"));
    }

    [Fact]
    public void A_missing_Path_is_created_as_REG_EXPAND_SZ_and_deleted_again_on_remove()
    {
        var registry = new InMemoryRegistry();
        registry.SeedKey("Environment");
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.Equal(UserPathChange.Added, UserPath.Add(registry, Entry));
        Assert.Equal(RegistryData.ExpandString(Entry), registry.GetValue("Environment", "Path"));
        Assert.Equal(UserPathChange.Removed, UserPath.Remove(registry, Entry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Theory]
    [InlineData(RegistryValueType.ExpandString)]
    [InlineData(RegistryValueType.String)]
    public void The_value_type_and_other_entries_are_preserved(RegistryValueType type)
    {
        var registry = new InMemoryRegistry();
        const string original = @"%USERPROFILE%\.dotnet\tools;C:\Tools;";
        registry.Seed("Environment", "Path", new RegistryData(type, original));
        registry.Seed("Environment", "TEMP", RegistryData.ExpandString(@"%USERPROFILE%\AppData\Local\Temp"));
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.Equal(UserPathChange.Added, UserPath.Add(registry, Entry));
        Assert.Equal(new RegistryData(type, original + Entry + ";"), registry.GetValue("Environment", "Path"));
        Assert.Equal(UserPathChange.AlreadyPresent, UserPath.Add(registry, Entry));
        Assert.Equal(UserPathChange.Removed, UserPath.Remove(registry, Entry));
        Assert.Equal(UserPathChange.NotPresent, UserPath.Remove(registry, Entry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void A_Path_of_an_unexpected_type_is_never_rewritten()
    {
        var registry = new InMemoryRegistry();
        registry.Seed("Environment", "Path", new RegistryData(RegistryValueType.Other, string.Empty));
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.Equal(UserPathChange.UnsupportedValueType, UserPath.Add(registry, Entry));
        Assert.Equal(UserPathChange.UnsupportedValueType, UserPath.Remove(registry, Entry));
        Assert.Equal(before, registry.Snapshot());
    }
}

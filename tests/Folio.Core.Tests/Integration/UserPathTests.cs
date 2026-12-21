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
    public void A_quoted_folder_with_a_semicolon_is_never_cut_or_taken_for_two()
    {
        const string list = @"C:\a;""C:\b;c"";;D:\";
        Assert.False(PathList.Contains(list, @"C:\b"));
        Assert.Equal(list, PathList.Remove(list, @"C:\b"));
        Assert.True(PathList.Contains(list, @"C:\b;c"));
        Assert.Equal(@"C:\a;;D:\", PathList.Remove(list, @"C:\b;c"));
        Assert.Equal(list, PathList.Remove(PathList.Add(list, Entry), Entry));
    }

    public static TheoryData<string> UnbalancedLists =>
    [
        @"""C:\Program Files\Tool;C:\b",
        @"C:\Tool"";C:\b",
        @"C:\a;"";C:\b;",
        @"C:\a;""C:\odd;dir"";""C:\c;C:\d",
        @"C:\a;""",
        @"""",
    ];

    [Theory]
    [MemberData(nameof(UnbalancedLists))]
    public void After_an_unmatched_quote_the_entry_is_still_added_once_and_removed_exactly(string original)
    {
        foreach (string entry in new[] { Entry, @"C:\odd;name\FolioApp\current\bin" })
        {
            string once = PathList.Add(original, entry);
            Assert.StartsWith(original, once, StringComparison.Ordinal);
            Assert.True(PathList.Contains(once, entry));
            Assert.Equal(once, PathList.Add(once, entry));
            Assert.Equal(original, PathList.Remove(once, entry));
        }
    }

    [Theory]
    [InlineData(@"""C:\Tool;C:\b;{0};{0};{0}", @"""C:\Tool;C:\b")]
    [InlineData(@"""C:\Tool;C:\b;{0};{0};{0};", @"""C:\Tool;C:\b;")]
    [InlineData(@"""C:\Tool;{0};{0};""C:\later;C:\b", @"""C:\Tool;""C:\later;C:\b")] // a second quote written after the copies
    [InlineData(@"C:\Tool"";{0};C:\between;{0}", @"C:\Tool"";C:\between")]
    public void Copies_added_at_every_start_behind_an_unmatched_quote_are_all_removed(string damaged, string expected)
    {
        string list = damaged.Replace("{0}", Entry, StringComparison.Ordinal);
        Assert.Equal(list, PathList.Add(list, Entry));

        var registry = new InMemoryRegistry();
        registry.Seed("Environment", "Path", RegistryData.ExpandString(list));
        Assert.Equal(UserPathChange.AlreadyPresent, UserPath.Add(registry, Entry));
        Assert.Equal(UserPathChange.Removed, UserPath.Remove(registry, Entry));
        Assert.Equal(RegistryData.ExpandString(expected), registry.GetValue("Environment", "Path"));
        Assert.Equal(UserPathChange.NotPresent, UserPath.Remove(registry, Entry));
    }

    [Fact]
    public void An_entry_that_would_make_the_variable_too_long_is_not_written()
    {
        string full = string.Join(';', Enumerable.Range(0, 1000).Select(i => $@"C:\tools\{i:D4}"))[..(UserPath.MaxLength - Entry.Length)];
        var registry = new InMemoryRegistry();
        registry.Seed("Environment", "Path", RegistryData.ExpandString(full));
        IReadOnlyList<string> before = registry.Snapshot();
        Assert.Equal(UserPathChange.TooLong, UserPath.Add(registry, Entry));
        Assert.Equal(before, registry.Snapshot());

        // One character less (the separator) fits; and an entry already in a longer list can always be removed.
        registry.Seed("Environment", "Path", RegistryData.ExpandString(full[..^1]));
        Assert.Equal(UserPathChange.Added, UserPath.Add(registry, Entry));
        registry.Seed("Environment", "Path", RegistryData.ExpandString(full + full + ";" + Entry));
        Assert.Equal(UserPathChange.Removed, UserPath.Remove(registry, Entry));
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

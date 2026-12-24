using Folio.Core.Paths;
using Xunit;

namespace Folio.Core.Tests.Paths;

public sealed class PathCharactersTests
{
    [Theory]
    [InlineData("notes.md", false, false)]
    [InlineData("10:30.md", false, false)] // the caller's to decide
    [InlineData("Why?.md", true, false)]
    [InlineData("*", true, false)]
    [InlineData("a|b", true, false)]
    [InlineData("<a>", true, false)]
    [InlineData("\"a\"", true, false)]
    [InlineData("a\0b", true, true)]
    [InlineData("a\nb", true, true)]
    public void Windows_refuses_more_characters_than_a_Mac(string path, bool onWindows, bool onMac)
    {
        Assert.Equal(onWindows, PathCharacters.HasRefused(path, windows: true));
        Assert.Equal(onMac, PathCharacters.HasRefused(path, windows: false));
    }
}

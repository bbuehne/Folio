using Folio.Core.Theming;
using Xunit;

namespace Folio.Core.Tests.Theming;

public sealed class ContrastThemeTests
{
    [Theory]
    [InlineData(0x00, 0x00, 0x00, false)] // black
    [InlineData(0x20, 0x20, 0x20, false)] // Windows 11 "Aquatic" and "Night sky" are near black
    [InlineData(0x2D, 0x32, 0x36, false)] // a dark slate
    [InlineData(0x00, 0x00, 0xFF, false)] // pure blue: white text reads better
    [InlineData(0xFF, 0xFF, 0xFF, true)] // white
    [InlineData(0xFF, 0xFA, 0xEF, true)] // cream, as in Windows 11 "Desert"
    [InlineData(0xFF, 0xFF, 0x00, true)] // pure yellow: black text reads better
    [InlineData(0x75, 0x75, 0x75, false)] // just below the middle: white text 4.6:1
    [InlineData(0x77, 0x77, 0x77, true)] // just above it: black text 4.7:1
    public void A_background_is_light_when_black_text_reads_better_on_it(byte r, byte g, byte b, bool light) =>
        Assert.Equal(light, ContrastTheme.IsLightBackground(r, g, b));
}

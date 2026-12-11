using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>The path rule for untrusted paths from folio mcp tool calls (ADR 0710, 0711).</summary>
public sealed class DisplayPathsTests
{
    [Theory]
    [InlineData(@"C:\docs\notes.md", @"C:\docs\notes.md")]
    [InlineData(@"c:/docs/notes.md", @"c:\docs\notes.md")]
    [InlineData(@"C:\docs\sub\..\notes.md", @"C:\docs\notes.md")]
    [InlineData(@"C:\docs\.\notes.md", @"C:\docs\notes.md")]
    [InlineData(@"D:\a b\c d.markdown", @"D:\a b\c d.markdown")]
    [InlineData(@"C:\docs\console.md", @"C:\docs\console.md")]
    [InlineData(@"C:\docs\Ünïcödé 😀.md", @"C:\docs\Ünïcödé 😀.md")]
    public void LocalDrivePaths_AreAccepted_AndNormalized(string raw, string expected)
    {
        Assert.True(DisplayPaths.TryNormalize(raw, out string? full, out string? error), error);
        Assert.Equal(expected, full);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"notes.md")] // relative
    [InlineData(@"docs\notes.md")]
    [InlineData(@"\docs\notes.md")] // rooted on the current drive, not fully qualified
    [InlineData(@"C:notes.md")] // drive-relative
    [InlineData(@"\\server\share\notes.md")] // UNC: contacting it can leak credentials
    [InlineData(@"//server/share/notes.md")]
    [InlineData(@"\/server\share\notes.md")]
    [InlineData(@"/\server\share\notes.md")]
    [InlineData(@"\\?\C:\docs\notes.md")] // namespace
    [InlineData(@"\\.\C:\docs\notes.md")] // device
    [InlineData(@"\\.\pipe\folio")]
    [InlineData(@"C:\docs\notes.md:secret")] // alternate data stream
    [InlineData(@"C:\docs\notes.md::$DATA")]
    [InlineData(@"C:\docs\*.md")]
    [InlineData(@"C:\docs\note?.md")]
    [InlineData("C:\\docs\\\"notes\".md")]
    [InlineData(@"C:\docs\<notes>.md")]
    [InlineData(@"C:\docs\a|b.md")]
    [InlineData("C:\\docs\\notes\u0000.md")]
    [InlineData("C:\\docs\\notes\n.md")]
    [InlineData(@"C:\docs\CON")] // reserved device names, in any segment, with or without extension
    [InlineData(@"C:\docs\nul.md")]
    [InlineData(@"C:\docs\com1.txt")]
    [InlineData(@"C:\docs\LPT9\notes.md")]
    [InlineData(@"C:\CONIN$")]
    [InlineData(@"C:\docs\COM¹.md")]
    [InlineData(@"C:\docs\aux .md")]
    [InlineData(@"1:\docs\notes.md")]
    [InlineData("http://example.com/notes.md")]
    [InlineData("file:///C:/docs/notes.md")]
    public void UntrustedPaths_AreRefused_WithAReason(string? raw)
    {
        Assert.False(DisplayPaths.TryNormalize(raw, out string? full, out string? error));
        Assert.Null(full);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void AnOverlongPath_IsRefused()
    {
        string raw = @"C:\" + new string('a', DisplayProtocol.MaxPathLength);

        Assert.False(DisplayPaths.TryNormalize(raw, out _, out string? error));
        Assert.Contains("longer", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DotDot_CannotClimbAboveTheDrive_OrChangeIt()
    {
        Assert.True(DisplayPaths.TryNormalize(@"C:\..\..\Windows\win.ini", out string? full, out _));
        Assert.Equal(@"C:\Windows\win.ini", full);
    }
}

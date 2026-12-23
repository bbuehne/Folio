using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>The path rule for untrusted paths from folio mcp tool calls (ADR 0710, 0711).</summary>
public sealed class DisplayPathsTests
{
    private const string WindowsPaths = "Drive letters are absolute paths on Windows only.";
    private const string UnixPaths = "Paths that start with / are absolute on macOS only.";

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPaths);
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
        string raw = Path.GetPathRoot(DisplayPaths.Example) + new string('a', DisplayProtocol.MaxPathLength);

        Assert.False(DisplayPaths.TryNormalize(raw, out _, out string? error));
        Assert.Contains("longer", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DotDot_CannotClimbAboveTheDrive_OrChangeIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPaths);
        Assert.True(DisplayPaths.TryNormalize(@"C:\..\..\Windows\win.ini", out string? full, out _));
        Assert.Equal(@"C:\Windows\win.ini", full);
    }

    // ---- macOS (folio-kgc.16) ----

    [Theory]
    [InlineData("/Users/me/notes.md", "/Users/me/notes.md")]
    [InlineData("/Users/me/sub/.././notes.md", "/Users/me/notes.md")]
    [InlineData("/Users/me//notes.md", "/Users/me/notes.md")]
    [InlineData("/Volumes/USB/a b.md", "/Volumes/USB/a b.md")]
    [InlineData("/Users/me/Why? \"A|B\" 10:30 *.md", "/Users/me/Why? \"A|B\" 10:30 *.md")] // ordinary names on a Mac
    [InlineData("/Users/me/con.md", "/Users/me/con.md")]
    [InlineData("/Users/me/.config/dev/net/notes.md", "/Users/me/.config/dev/net/notes.md")]
    [InlineData("/private/tmp/Ünïcödé 😀.md", "/private/tmp/Ünïcödé 😀.md")]
    [InlineData("/../../etc/hosts", "/etc/hosts")]
    [InlineData("/System/Volumes/Data/Users/me/notes.md", "/System/Volumes/Data/Users/me/notes.md")]
    [InlineData("/developer/notes.md", "/developer/notes.md")]
    public void MacPaths_AreAccepted_AndNormalized(string raw, string expected)
    {
        Assert.Null(DisplayPaths.UnixProblem(raw));
        Assert.SkipWhen(OperatingSystem.IsWindows(), UnixPaths);
        Assert.True(DisplayPaths.TryNormalize(raw, out string? full, out string? error), error);
        Assert.Equal(expected, full);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("notes.md")]
    [InlineData("~/notes.md")]
    [InlineData("C:\\docs\\notes.md")]
    [InlineData("file:///Users/me/notes.md")]
    [InlineData("//server/share/notes.md")]
    [InlineData("/net/server/share/notes.md")] // looking the name up mounts the server
    [InlineData("/home/someone/notes.md")]
    [InlineData("/Network/Servers/server/notes.md")]
    [InlineData("/NET/server/notes.md")] // letter case does not matter
    [InlineData("/System/Volumes/Data/home/someone/notes.md")] // the same folder by its other name
    [InlineData("/system/volumes/data/System/Volumes/Data/home/someone/notes.md")]
    [InlineData("/dev/fd/0")]
    [InlineData("/Dev/tty")]
    [InlineData("/.vol/16777229/2/notes.md")] // files by number
    [InlineData("/.file/id=1.2")]
    [InlineData("/.nofollow/Users/me/notes.md")]
    [InlineData("/Users/me/notes.md/..namedfork/rsrc")] // a stream of the file
    [InlineData("/Users/me/notes.md/..NamedFork/rsrc")]
    [InlineData("/Users/me/notes\n.md")]
    [InlineData("/Users/me/notes\u0000.md")]
    public void UntrustedMacPaths_AreRefused_WithAReason(string raw)
    {
        Assert.False(string.IsNullOrWhiteSpace(DisplayPaths.UnixProblem(raw)));
        Assert.SkipWhen(OperatingSystem.IsWindows(), UnixPaths);
        Assert.False(DisplayPaths.TryNormalize(raw, out string? full, out string? error));
        Assert.Null(full);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("/Users/../dev/tty")]
    [InlineData("/Users/me/../../net/server/notes.md")]
    [InlineData("/Users/me/../../.vol/1/2")]
    [InlineData("/./dev/tty")]
    public void DotDot_CannotReachARefusedMacFolder(string raw)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), UnixPaths);
        Assert.False(DisplayPaths.TryNormalize(raw, out _, out string? error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

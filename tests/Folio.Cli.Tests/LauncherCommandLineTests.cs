using Folio.Cli;
using Xunit;

namespace Folio.Cli.Tests;

public sealed class LauncherCommandLineTests
{
    [Theory]
    [InlineData(@"""C:\Program Files\FolioApp\current\bin\folio.exe"" --wait ""C:\a b\x.md""", @"--wait ""C:\a b\x.md""")]
    [InlineData(@"folio --wait x.md", "--wait x.md")]
    [InlineData("folio\t \t--help", "--help")]
    [InlineData("folio", "")]
    [InlineData(@"""C:\a b\folio.exe""", "")]
    [InlineData(@"""C:\a b\folio.exe""   ", "")]
    [InlineData(@"""C:\a b\folio.exe""x  y", "y")] // text glued to the closing quote still belongs to the program name
    [InlineData(@"folio ""quo\""te"" back\\slash\\ """" end", @"""quo\""te"" back\\slash\\ """" end")]
    [InlineData(@"folio  two  spaces  kept", "two  spaces  kept")]
    public void ArgumentsOf_drops_only_the_program_name(string commandLine, string expected)
    {
        Assert.Equal(expected, LauncherCommandLine.ArgumentsOf(commandLine));
    }

    [Fact]
    public void For_quotes_the_target_and_appends_the_arguments_untouched()
    {
        Assert.Equal(@"""C:\a b\Folio.exe"" --wait ""x y.md""", LauncherCommandLine.For(@"C:\a b\Folio.exe", @"--wait ""x y.md"""));
        Assert.Equal(@"""C:\a b\Folio.exe""", LauncherCommandLine.For(@"C:\a b\Folio.exe", ""));
        Assert.Throws<ArgumentException>(() => LauncherCommandLine.For("C:\\a\"b.exe", ""));
    }

    [Fact]
    public void The_target_is_Folio_exe_one_folder_up()
    {
        Assert.Equal(@"C:\Users\A B\AppData\Local\FolioApp\current\Folio.exe",
            LauncherCommandLine.TargetFor(@"C:\Users\A B\AppData\Local\FolioApp\current\bin\"));
    }
}

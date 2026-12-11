using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Folio.Setup.Tests;

public sealed partial class SetupArgumentsTests
{
    [Fact]
    public void No_arguments_means_ask_first()
    {
        SetupOptions options = SetupArguments.Parse([]).Options!;
        Assert.False(options.Unattended);
        Assert.False(options.DryRun);
        Assert.Null(options.InstallTo);
    }

    [Theory]
    [InlineData("--yes")]
    [InlineData("-y")]
    [InlineData("/YES")]
    public void Yes_skips_the_confirm_screen_but_is_not_silent(string arg)
    {
        SetupOptions options = SetupArguments.Parse([arg]).Options!;
        Assert.True(options.Yes);
        Assert.False(options.Silent);
        Assert.True(options.Unattended);
    }

    [Theory]
    [InlineData("--silent")]
    [InlineData("-s")]
    [InlineData("/S")]
    [InlineData("/silent")]
    public void Silent_is_unattended(string arg)
    {
        SetupOptions options = SetupArguments.Parse([arg]).Options!;
        Assert.True(options.Silent);
        Assert.True(options.Unattended);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("/?")]
    public void Help(string arg) => Assert.True(SetupArguments.Parse([arg]).Options!.Help);

    [Fact]
    public void Values_are_read()
    {
        SetupOptions options = SetupArguments.Parse(["--installto", @"D:\Apps\Folio", "-l", @"C:\t\setup.log", "--dry-run"]).Options!;
        Assert.Equal(@"D:\Apps\Folio", options.InstallTo);
        Assert.Equal(@"C:\t\setup.log", options.LogFile);
        Assert.True(options.DryRun);
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--installto")]
    [InlineData("--log", "--yes")]
    [InlineData("-t", "")]
    public void Bad_arguments_are_errors(params string[] args)
    {
        ParseResult result = SetupArguments.Parse(args);
        Assert.Null(result.Options);
        Assert.False(string.IsNullOrEmpty(result.Error));
    }

    [Fact]
    public void Setup_gets_only_what_was_asked_for()
    {
        Assert.Empty(SetupCommandLine.ArgumentsFor(new SetupOptions()));
        Assert.Empty(SetupCommandLine.ArgumentsFor(new SetupOptions { Yes = true }));
        Assert.Equal(["--silent"], SetupCommandLine.ArgumentsFor(new SetupOptions { Silent = true }));
        Assert.Equal(
            ["--silent", "--installto", @"D:\Apps\Folio", "--log", @"C:\t\s.log"],
            SetupCommandLine.ArgumentsFor(new SetupOptions { Silent = true, InstallTo = @"D:\Apps\Folio", LogFile = @"C:\t\s.log" }));
    }

    [Fact]
    public void Relative_paths_become_absolute_before_Setup_sees_them()
    {
        IReadOnlyList<string> args = SetupCommandLine.ArgumentsFor(new SetupOptions { InstallTo = "apps" });
        Assert.Equal(Path.GetFullPath("apps"), args[1]);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("two words")]
    [InlineData("")]
    [InlineData(@"C:\x y\")]
    [InlineData(@"C:\x y\\")]
    [InlineData(@"quo""te")]
    [InlineData(@"back\""slash")]
    [InlineData("tab\there")]
    [InlineData(@"\\server\share\dir with space")]
    public void Quoted_arguments_read_back_unchanged(string argument)
    {
        string line = SetupCommandLine.For(@"C:\Temp\Folio-Setup-1\FolioApp-win-Setup.exe", [argument, "--next"]);
        Assert.Equal([@"C:\Temp\Folio-Setup-1\FolioApp-win-Setup.exe", argument, "--next"], ParseLikeWindows(line));
    }

    [Fact]
    public void The_program_is_always_quoted_and_cannot_contain_a_quote()
    {
        Assert.Equal(@"""C:\a\Setup.exe""", SetupCommandLine.For(@"C:\a\Setup.exe", []));
        Assert.Throws<ArgumentException>(() => SetupCommandLine.For("C:\\a\"b.exe", []));
    }

    [Fact]
    public void The_usage_text_names_every_switch_and_exit_code()
    {
        foreach (string text in new[] { "--yes", "--silent", "/S", "--installto", "--log", "--dry-run", "1602", "1603", "87" })
        {
            Assert.Contains(text, SetupArguments.Usage, StringComparison.Ordinal);
        }
    }

    private static unsafe string[] ParseLikeWindows(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        Assert.NotEqual(0, argv);
        try
        {
            var result = new string[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = Marshal.PtrToStringUni(((nint*)argv)[i])!;
            }

            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint hMem);
}

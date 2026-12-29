using System.Diagnostics;
using Folio.Core.CommandLine;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.CommandLine;

/// <summary>The command line and environment of the background primary a <c>--wait</c> launch starts (ADR 0150).</summary>
public sealed class BackgroundPrimaryLaunchTests
{
    private static LaunchOptions WaitLaunch(string? dataDir) =>
        new(Here(@"C:\work"), [new OpenTarget(Here(@"C:\work\COMMIT_EDITMSG"), 3)], newWindow: true, wait: true, dataDir);

    [Fact]
    public void Arguments_AreTheHiddenFlagAndTheDataDirectory_NeverThePathsOrFlags()
    {
        Assert.Equal(["--background-primary"], BackgroundPrimaryLaunch.Arguments(WaitLaunch(null)));
        Assert.Equal(["--background-primary", "--data-dir", Here(@"D:\my data\")], BackgroundPrimaryLaunch.Arguments(WaitLaunch(Here(@"D:\my data\"))));
    }

    [Fact]
    public void A_wait_launch_starts_an_ordinary_background_primary_but_folio_mcp_starts_a_quiet_one()
    {
        // folio-cat: the primary folio mcp starts for a display command must never take the foreground; the one a --wait
        // launch starts serves the person's own launch and brings its window forward as before.
        var mcp = new LaunchOptions(Here(@"C:\work"), [], newWindow: false, wait: false, Here(@"D:\data"), mcp: true);
        var mcpDefault = new LaunchOptions(Here(@"C:\work"), [], newWindow: false, wait: false, null, mcp: true);

        Assert.Equal(["--background-primary", "--quiet-start", "--data-dir", Here(@"D:\data")], BackgroundPrimaryLaunch.Arguments(mcp));
        Assert.Equal(["--background-primary", "--quiet-start"], BackgroundPrimaryLaunch.Arguments(mcpDefault));
        Assert.DoesNotContain("--quiet-start", BackgroundPrimaryLaunch.Arguments(WaitLaunch(Here(@"D:\data"))));

        LaunchOptions quiet = CommandLineParser.Parse(BackgroundPrimaryLaunch.Arguments(mcp), Here(@"C:\elsewhere")).Options!;
        Assert.True(quiet.BackgroundPrimary);
        Assert.True(quiet.QuietStart);
        Assert.Equal(Here(@"D:\data"), quiet.DataDir);
        Assert.False(CommandLineParser.Parse(BackgroundPrimaryLaunch.Arguments(WaitLaunch(Here(@"D:\data"))), Here(@"C:\elsewhere")).Options!.QuietStart);
    }

    [Fact]
    public void Folio_bridge_also_starts_a_quiet_background_primary()
    {
        // ADR 0840: a Claude session starting its bridge must never bring Folio forward.
        var bridge = new LaunchOptions(Here(@"C:\work"), [], newWindow: false, wait: false, Here(@"D:\data"), sessionBridge: true);

        Assert.Equal(["--background-primary", "--quiet-start", "--data-dir", Here(@"D:\data")], BackgroundPrimaryLaunch.Arguments(bridge));
        Assert.True(CommandLineParser.Parse(BackgroundPrimaryLaunch.Arguments(bridge), Here(@"C:\elsewhere")).Options!.QuietStart);
    }

    [Fact]
    public void Arguments_ParseBackAsABackgroundPrimaryLaunch()
    {
        CommandLineParseResult parsed = CommandLineParser.Parse(BackgroundPrimaryLaunch.Arguments(WaitLaunch(Here(@"D:\data"))), Here(@"C:\elsewhere"));

        Assert.Equal(CommandLineAction.Run, parsed.Action);
        Assert.True(parsed.Options!.BackgroundPrimary);
        Assert.Equal(Here(@"D:\data"), parsed.Options.DataDir);
    }

    [Fact]
    public void EnvironmentBlock_DropsGitsCommandScopedVariables_AndKeepsTheRest()
    {
        string block = BackgroundPrimaryLaunch.EnvironmentBlock(
        [
            new("Path", @"C:\Windows"),
            new("GIT_INDEX_FILE", @"C:\repo\.git\index.lock"),
            new("git_dir", @"C:\repo\.git"),
            new("GIT_WORK_TREE", @"C:\repo"),
            new("GIT_SSH_COMMAND", "ssh -i key"),
            new("FOLIO_DATA_DIR", @"D:\data"),
            new("FOLIO_NO_ACTIVATE", "1"),
        ]);

        Assert.Equal(
            "FOLIO_DATA_DIR=D:\\data\0FOLIO_NO_ACTIVATE=1\0GIT_SSH_COMMAND=ssh -i key\0Path=C:\\Windows\0\0",
            block);
    }

    [Fact]
    public void The_background_primary_gets_the_users_environment_and_only_folios_own_variables_of_the_caller()
    {
        // folio-9pbd: it outlives the terminal, git command or Claude session that started it.
        IReadOnlyDictionary<string, string> environment = BackgroundPrimaryLaunch.StartEnvironment(
            user: [new("Path", @"C:\Windows;C:\texlive\bin"), new("USERNAME", "somebody"), new("FOLIO_NO_ACTIVATE", "0")],
            caller:
            [
                new("PATH", @"C:\venv\Scripts"),
                new("VIRTUAL_ENV", @"C:\venv"),
                new("GIT_DIR", @"C:\repo\.git"),
                new("SOME_TOKEN", "secret"),
                new("FOLIO_DATA_DIR", @"D:\data"),
                new("folio_no_activate", "1"),
                new("DOTNET_ROOT", @"D:\dotnet"),
            ]);

        Assert.Equal(
            [
                new("DOTNET_ROOT", @"D:\dotnet"),
                new("FOLIO_DATA_DIR", @"D:\data"),
                new("FOLIO_NO_ACTIVATE", "1"),
                new("Path", @"C:\Windows;C:\texlive\bin"),
                new("USERNAME", "somebody"),
            ],
            environment.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void ParseEnvironmentBlock_ReadsWhatEnvironmentBlockWrites()
    {
        KeyValuePair<string, string>[] variables = [new("A", "1"), new("EMPTY", ""), new("OPTIONS", "x=y;z=1")];

        Assert.Equal(variables, BackgroundPrimaryLaunch.ParseEnvironmentBlock(BackgroundPrimaryLaunch.EnvironmentBlock(variables)));
        Assert.Equal([new("=C:", @"C:\work")], BackgroundPrimaryLaunch.ParseEnvironmentBlock("=C:=C:\\work\0no separator\0\0"));
        Assert.Empty(BackgroundPrimaryLaunch.ParseEnvironmentBlock("\0\0"));
    }

    [Fact]
    public void EnvironmentBlock_IsSortedCaseInsensitively_AndSkipsInexpressibleEntries()
    {
        string block = BackgroundPrimaryLaunch.EnvironmentBlock(
        [
            new("b", "2"),
            new("A", "1"),
            new("=C:", @"C:\work"),
            new("", "x"),
            new("BAD", "nul\0inside"),
        ]);

        Assert.Equal("A=1\0b=2\0\0", block);
        Assert.Equal("\0\0", BackgroundPrimaryLaunch.EnvironmentBlock([]));
    }

    [Theory]
    [InlineData(new[] { "--background-primary" }, "\"C:\\Program Files\\Folio\\Folio.exe\" --background-primary")]
    [InlineData(new[] { "--data-dir", @"C:\my data" }, "\"C:\\Program Files\\Folio\\Folio.exe\" --data-dir \"C:\\my data\"")]
    [InlineData(new[] { "--data-dir", @"C:\my data\" }, "\"C:\\Program Files\\Folio\\Folio.exe\" --data-dir \"C:\\my data\\\\\"")]
    [InlineData(new[] { @"C:\plain\dir\" }, "\"C:\\Program Files\\Folio\\Folio.exe\" C:\\plain\\dir\\")]
    [InlineData(new[] { "" }, "\"C:\\Program Files\\Folio\\Folio.exe\" \"\"")]
    [InlineData(new[] { "say \"hi\"" }, "\"C:\\Program Files\\Folio\\Folio.exe\" \"say \\\"hi\\\"\"")]
    [InlineData(new[] { "a\\\"b c" }, "\"C:\\Program Files\\Folio\\Folio.exe\" \"a\\\\\\\"b c\"")]
    public void WindowsCommandLine_QuotesOnlyWhatNeedsIt(string[] arguments, string expected)
    {
        Assert.Equal(expected, WindowsCommandLine.Build(@"C:\Program Files\Folio\Folio.exe", arguments));
    }

    [Fact]
    public void WindowsCommandLine_RejectsWhatCannotBeExpressed()
    {
        Assert.Throws<ArgumentException>(() => WindowsCommandLine.Build("C:\\a\"b.exe", []));
        Assert.Throws<ArgumentException>(() => WindowsCommandLine.Build(@"C:\a.exe", ["x\0y"]));
    }

    /// <summary>
    /// Round trip through an independent implementation of the documented splitting rules (CommandLineToArgvW / CRT,
    /// arguments after the program name). The real child-process round trip is covered by the UI tests, which start
    /// the background primary with a data directory containing a space and ending in a backslash.
    /// </summary>
    [Theory]
    [InlineData(@"D:\my data\")]
    [InlineData(@"\\server\share\folio data")]
    [InlineData("tab\there")]
    [InlineData("quote\"in\\\"side\\\\")]
    public void WindowsCommandLine_RoundTripsThroughTheRuntimesSplitter(string argument)
    {
        string commandLine = WindowsCommandLine.Build(@"C:\x.exe", ["--data-dir", argument, "--background-primary"]);
        string arguments = commandLine["\"C:\\x.exe\" ".Length..];

        Assert.Equal(["--data-dir", argument, "--background-primary"], SplitLikeWindows(arguments));
    }

    /// <summary>The documented CommandLineToArgvW / MSVC CRT rules for arguments after the program name.</summary>
    private static List<string> SplitLikeWindows(string commandLine)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        bool hasArgument = false;
        int i = 0;
        while (i < commandLine.Length)
        {
            char c = commandLine[i];
            if (c == '\\')
            {
                int count = 0;
                while (i < commandLine.Length && commandLine[i] == '\\')
                {
                    count++;
                    i++;
                }

                if (i < commandLine.Length && commandLine[i] == '"')
                {
                    current.Append('\\', count / 2);
                    if (count % 2 == 1)
                    {
                        current.Append('"');
                        i++;
                    }
                }
                else
                {
                    current.Append('\\', count);
                }

                hasArgument = true;
                continue;
            }

            if (c == '"')
            {
                if (inQuotes && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    current.Append('"'); // "" inside quotes: a literal quote (post-2008 CRT rule)
                    i += 2;
                    continue;
                }

                inQuotes = !inQuotes;
                hasArgument = true;
                i++;
                continue;
            }

            if ((c == ' ' || c == '\t') && !inQuotes)
            {
                if (hasArgument)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    hasArgument = false;
                }

                i++;
                continue;
            }

            current.Append(c);
            hasArgument = true;
            i++;
        }

        if (hasArgument)
        {
            result.Add(current.ToString());
        }

        return result;
    }
}

using Folio.Core.CommandLine;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.CommandLine;

public sealed class CommandLineParserTests
{
    private static readonly string Cwd = Here(@"C:\work\repo");

    private static CommandLineParseResult Parse(params string[] args) => CommandLineParser.Parse(args, Cwd);

    private static LaunchOptions Ok(params string[] args)
    {
        CommandLineParseResult result = Parse(args);
        Assert.True(result.Action == CommandLineAction.Run, $"Expected Run but got {result.Action}: {result.Error}");
        Assert.Equal(ExitCodes.Success, result.ExitCode);
        return result.Options!;
    }

    private static string Fails(params string[] args)
    {
        CommandLineParseResult result = Parse(args);
        Assert.Equal(CommandLineAction.Error, result.Action);
        Assert.Equal(ExitCodes.UsageError, result.ExitCode);
        Assert.Null(result.Options);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        return result.Error!;
    }

    [Fact]
    public void NoArguments_RunsWithNothingToOpen()
    {
        LaunchOptions options = Ok();

        Assert.Empty(options.Targets);
        Assert.False(options.NewWindow);
        Assert.False(options.Wait);
        Assert.Null(options.DataDir);
        Assert.Equal(Cwd, options.WorkingDirectory);
    }

    [Fact]
    public void RelativePaths_ResolveAgainstTheCallersWorkingDirectory()
    {
        LaunchOptions options = Ok("README.md", Here(@"docs\guide.md"), Here(@"..\other"), ".");

        Assert.Equal(
            [Here(@"C:\work\repo\README.md"), Here(@"C:\work\repo\docs\guide.md"), Here(@"C:\work\other"), Here(@"C:\work\repo")],
            options.Targets.Select(t => t.Path));
        Assert.All(options.Targets, t => Assert.Null(t.Line));
    }

    [Fact]
    public void AbsolutePaths_AreKeptAndNormalized()
    {
        LaunchOptions options = Ok(Here(@"D:\notes\a.md"), Here(@"D:\notes\sub\..\b.md"), Here("D:/x/y.md"));

        Assert.Equal([Here(@"D:\notes\a.md"), Here(@"D:\notes\b.md"), Here(@"D:\x\y.md")], options.Targets.Select(t => t.Path));
    }

    [Fact]
    public void Flags_AreRecognizedAnywhereAndMayRepeat()
    {
        LaunchOptions options = Ok("a.md", "--new-window", "--wait", "b.md", "--wait");

        Assert.True(options.NewWindow);
        Assert.True(options.Wait);
        Assert.Equal(2, options.Targets.Count);
    }

    [Fact]
    public void Line_AppliesToTheNextPathOnly()
    {
        LaunchOptions options = Ok("--line", "42", "a.md", "b.md");

        Assert.Equal(42, options.Targets[0].Line);
        Assert.Null(options.Targets[1].Line);
    }

    [Fact]
    public void Line_EqualsForm_IsAccepted()
    {
        LaunchOptions options = Ok("a.md", "--line=7", "b.md");

        Assert.Null(options.Targets[0].Line);
        Assert.Equal(7, options.Targets[1].Line);
    }

    [Fact]
    public void Line_PerPath_CanDiffer()
    {
        LaunchOptions options = Ok("--line", "1", "a.md", "--line", "2", "b.md");

        Assert.Equal([1, 2], options.Targets.Select(t => t.Line!.Value));
    }

    [Fact]
    public void Line_AfterTheOnlyPath_AppliesToIt()
    {
        LaunchOptions options = Ok("a.md", "--line", "12");

        Assert.Equal(12, Assert.Single(options.Targets).Line);
    }

    [Fact]
    public void Line_AfterTheLastOfSeveralPaths_IsAnError()
    {
        Assert.Contains("exactly one path", Fails("a.md", "b.md", "--line", "3"), StringComparison.Ordinal);
    }

    [Fact]
    public void Line_TrailingWhenTheOnlyPathAlreadyHasALine_IsAnError()
    {
        Fails("--line", "1", "a.md", "--line", "2");
    }

    [Fact]
    public void Line_WithoutAnyPath_IsAnError()
    {
        Assert.Contains("needs a path", Fails("--line", "3"), StringComparison.Ordinal);
    }

    [Fact]
    public void Line_TwiceWithoutPathBetween_IsAnError()
    {
        Assert.Contains("twice", Fails("--line", "1", "--line", "2", "a.md"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData(" 5")]
    [InlineData("2147483648")]
    [InlineData("99999999999999999999")]
    public void Line_InvalidNumber_IsAnError(string value)
    {
        Assert.Contains("not a valid line number", Fails("--line", value, "a.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void Line_MaxInt_IsAccepted()
    {
        Assert.Equal(int.MaxValue, Assert.Single(Ok("--line", "2147483647", "a.md").Targets).Line);
    }

    [Theory]
    [InlineData("--line")]
    [InlineData("--line=")]
    public void Line_MissingValue_IsAnError(string option)
    {
        Assert.Contains("needs a line number", Fails(option), StringComparison.Ordinal);
    }

    [Fact]
    public void Line_FollowedByAnOption_ReportsMissingValue()
    {
        Assert.Contains("needs a line number", Fails("--line", "--wait", "a.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void DataDir_RelativeValue_ResolvesAgainstWorkingDirectory()
    {
        Assert.Equal(Here(@"C:\work\repo\tmp\data"), Ok("--data-dir", Here(@"tmp\data")).DataDir);
        Assert.Equal(Here(@"E:\folio-data"), Ok(Here(@"--data-dir=E:\folio-data")).DataDir);
    }

    [Fact]
    public void DataDir_IsNotTakenAsAPath()
    {
        LaunchOptions options = Ok("--data-dir", Here(@"E:\d"), "a.md");

        Assert.Equal(Here(@"C:\work\repo\a.md"), Assert.Single(options.Targets).Path);
    }

    [Fact]
    public void DataDir_Twice_IsAnError()
    {
        Assert.Contains("more than once", Fails("--data-dir", Here(@"E:\a"), "--data-dir", Here(@"E:\b")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--data-dir")]
    [InlineData("--data-dir=")]
    public void DataDir_MissingValue_IsAnError(string option)
    {
        Assert.Contains("needs a directory path", Fails(option), StringComparison.Ordinal);
    }

    [Fact]
    public void DataDir_FollowedByAnOption_ReportsMissingValue()
    {
        Assert.Contains("needs a directory path", Fails("--data-dir", "--wait", "a.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void Wait_WithoutPaths_IsAnError()
    {
        Assert.Contains("--wait needs at least one path", Fails("--wait"), StringComparison.Ordinal);
    }

    [Fact]
    public void Automation_IsAHiddenFlag_OffByDefault()
    {
        Assert.False(Ok("a.md").Automation);
        LaunchOptions options = Ok("--automation", "--data-dir", Here(@"D:\snap"), "--automation");

        Assert.True(options.Automation);
        Assert.Equal(Here(@"D:\snap"), options.DataDir);
        Assert.Empty(options.Targets);
        Assert.DoesNotContain("--automation", CommandLineParser.HelpText, StringComparison.Ordinal);
    }

    [Fact]
    public void Automation_WithWait_IsAnError()
    {
        Assert.Contains("--automation cannot be combined with --wait", Fails("--automation", "--wait", "a.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void BackgroundPrimary_IsAHiddenFlag_AllowedOnlyAlone()
    {
        Assert.False(Ok("a.md").BackgroundPrimary);
        LaunchOptions options = Ok("--background-primary", "--data-dir", Here(@"D:\data"));

        Assert.True(options.BackgroundPrimary);
        Assert.Equal(Here(@"D:\data"), options.DataDir);
        Assert.Empty(options.Targets);
        Assert.True(Ok("--background-primary", "--automation", "--data-dir", Here(@"D:\data")).Automation);
        Assert.DoesNotContain("--background-primary", CommandLineParser.HelpText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a.md")]
    [InlineData("--wait", "a.md")]
    [InlineData("--new-window")]
    public void BackgroundPrimary_WithPathsWaitOrNewWindow_IsAnError(params string[] rest)
    {
        Assert.Contains(
            "--background-primary cannot be combined with paths, --wait or --new-window",
            Fails(["--background-primary", .. rest]),
            StringComparison.Ordinal);
    }

    [Fact]
    public void QuietStart_IsAHiddenFlag_OnlyForABackgroundPrimary()
    {
        Assert.False(Ok("--background-primary", "--data-dir", Here(@"D:\data")).QuietStart);
        LaunchOptions options = Ok("--background-primary", "--quiet-start", "--data-dir", Here(@"D:\data"));

        Assert.True(options.BackgroundPrimary);
        Assert.True(options.QuietStart);
        Assert.Equal(Here(@"D:\data"), options.DataDir);
        Assert.DoesNotContain("--quiet-start", CommandLineParser.HelpText, StringComparison.Ordinal);
        Assert.Contains("--quiet-start is only valid with --background-primary", Fails("--quiet-start"), StringComparison.Ordinal);
        Assert.Contains("--quiet-start is only valid with --background-primary", Fails("--quiet-start", "--data-dir", Here(@"D:\data")), StringComparison.Ordinal);
        Assert.Contains("does not take a value", Fails("--background-primary", "--quiet-start=1"), StringComparison.Ordinal);
    }

    [Fact]
    public void Help_ListsTheWaitCancelledExitCode()
    {
        Assert.Contains("6  --wait: stopped waiting (Ctrl+C)", CommandLineParser.HelpText, StringComparison.Ordinal);
        Assert.Equal(6, ExitCodes.WaitCancelled);
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("-x")]
    [InlineData("--New-Window")]
    [InlineData("--Automation")]
    public void UnknownOption_IsAnError(string option)
    {
        Assert.Contains("Unknown option", Fails(option, "a.md"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--wait=yes")]
    [InlineData("--new-window=1")]
    [InlineData("--automation=1")]
    [InlineData("--background-primary=1")]
    public void FlagWithValue_IsAnError(string option)
    {
        Assert.Contains("does not take a value", Fails(option, "a.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void LoneDash_IsAnError()
    {
        Assert.Contains("standard input", Fails("-"), StringComparison.Ordinal);
    }

    [Fact]
    public void DoubleDash_MakesLaterDashArgumentsPaths()
    {
        LaunchOptions options = Ok("--wait", "--", "-notes.md", "--help", "--line");

        Assert.True(options.Wait);
        Assert.Equal(
            [Here(@"C:\work\repo\-notes.md"), Here(@"C:\work\repo\--help"), Here(@"C:\work\repo\--line")],
            options.Targets.Select(t => t.Path));
    }

    [Fact]
    public void LineBeforeDoubleDash_AppliesToTheFirstPathAfterIt()
    {
        Assert.Equal(9, Assert.Single(Ok("--line", "9", "--", "-a.md").Targets).Line);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("-?")]
    [InlineData("/?")]
    public void Help_WinsOverEverythingIncludingErrors(string help)
    {
        CommandLineParseResult result = Parse("--bogus", "--line", "x", help, "--version");

        Assert.Equal(CommandLineAction.ShowHelp, result.Action);
        Assert.Equal(ExitCodes.Success, result.ExitCode);
    }

    [Fact]
    public void Version_WinsOverOtherArguments()
    {
        CommandLineParseResult result = Parse("a.md", "--wait", "--version");

        Assert.Equal(CommandLineAction.ShowVersion, result.Action);
        Assert.Equal(ExitCodes.Success, result.ExitCode);
    }

    [Fact]
    public void HelpAfterDoubleDash_IsAPath()
    {
        Assert.Equal(CommandLineAction.Run, Parse("--", "--help").Action);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyPath_IsAnError(string path)
    {
        Assert.Contains("empty path", Fails(path), StringComparison.Ordinal);
    }

    [Fact]
    public void TrailingBackslashQuoteArtifact_IsExplained()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only a Windows command line leaves such a quote; elsewhere it is part of the name.");

        // cmd.exe: folio "C:\my dir\" yields the argument C:\my dir" (the backslash escapes the quote).
        Assert.Contains("trailing backslash", Fails("C:\\my dir\""), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("C:\"", @"C:\")]
    [InlineData("d:\"", @"d:\")]
    public void QuotedDriveRoot_IsReadBackAsTheRoot(string arg, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);

        // Explorer's folder-background verb passes "%V" (ADR 0737); for a drive root that is "C:\", which arrives as C:".
        LaunchOptions options = Ok(arg);
        Assert.Equal(expected, Assert.Single(options.Targets).Path);
    }

    [Theory]
    [InlineData("C:\\dir\"")]
    [InlineData("CD:\"")]
    [InlineData("1:\"")]
    public void QuoteArtifactsOtherThanADriveRoot_StayErrors(string arg)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only a Windows command line leaves such a quote; elsewhere it is part of the name.");
        Assert.Contains("quote", Fails(arg), StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderPath_IsATargetLikeAFile()
    {
        // The parser does no file system access: a folder (the Explorer "Open with Folio" verb's %1) is an ordinary target,
        // and the shell decides it is a folder (ADR 0525).
        LaunchOptions options = Ok(Here(@"C:\Users\Ada Lovelace\notes"));
        Assert.Equal(new OpenTarget(Here(@"C:\Users\Ada Lovelace\notes"), null), Assert.Single(options.Targets));
    }

    [Theory]
    [InlineData("*.md")]
    [InlineData("a?.md")]
    [InlineData("a|b")]
    [InlineData("a<b")]
    [InlineData("a\u0001b")]
    public void ForbiddenCharacters_AreAnError(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || path.Any(char.IsControl), "Only Windows refuses these characters in a name.");
        Assert.Contains("not allowed", Fails(path), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Why?.md")]
    [InlineData("*.md")] // the shell has replaced a wildcard already, so this is a name
    [InlineData("\"a|b\" <c>.md")]
    public void Characters_that_only_Windows_refuses_are_part_of_a_name_elsewhere(string name)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows refuses these characters in a name.");
        Assert.True(CommandLineParser.TryResolvePath(name, "/Users/ada", out string? path, out string? error), error);
        Assert.Equal("/Users/ada/" + name, path);
    }

    [Fact]
    public void RelativeWorkingDirectory_IsAProgrammingError()
    {
        Assert.Throws<ArgumentException>(() => CommandLineParser.Parse([], @"relative\dir"));
    }

    [Fact]
    public void HelpText_DocumentsEveryOptionAndExitCode()
    {
        foreach (string token in new[] { "--new-window", "--line", "--wait", "--data-dir", "--help", "--version", "--" })
        {
            Assert.Contains(token, CommandLineParser.HelpText, StringComparison.Ordinal);
        }

        foreach (int code in new[] { ExitCodes.Success, ExitCodes.UsageError, ExitCodes.InstanceUnavailable, ExitCodes.RequestRejected, ExitCodes.WaitAborted })
        {
            Assert.Contains($"  {code}  ", CommandLineParser.HelpText, StringComparison.Ordinal);
        }
    }

    // ---- folio mcp (folio-8mi, ADR 0710) ----------------------------------------------------------------------------

    [Fact]
    public void Mcp_AsTheFirstArgument_RunsTheMcpServer_WithNothingToOpen()
    {
        LaunchOptions options = Ok("mcp");

        Assert.True(options.Mcp);
        Assert.Empty(options.Targets);
        Assert.False(options.Wait);
        Assert.False(options.Automation);
        Assert.False(options.BackgroundPrimary);
        Assert.Null(options.DataDir);
    }

    [Theory]
    [InlineData("--data-dir", @"D:\folio-data")]
    [InlineData(@"--data-dir=D:\folio-data")]
    public void Mcp_TakesADataDirectory(params string[] rest)
    {
        LaunchOptions options = Ok(["mcp", .. rest.Select(Here)]);

        Assert.True(options.Mcp);
        Assert.Equal(Here(@"D:\folio-data"), options.DataDir);
    }

    [Theory]
    [InlineData("mcp", "notes.md")]
    [InlineData("mcp", "--wait")]
    [InlineData("mcp", "--new-window")]
    [InlineData("mcp", "--automation")]
    [InlineData("mcp", "--background-primary")]
    [InlineData("mcp", "--data-dir")]
    [InlineData("mcp", "--data-dir", @"D:\a", "--data-dir", @"D:\b")]
    [InlineData("mcp", "--", "notes.md")]
    public void Mcp_RefusesAnythingElse(params string[] args)
    {
        Fails(args);
    }

    [Theory]
    [InlineData(".\\mcp")]
    [InlineData("--", "mcp")]
    [InlineData("--new-window", "mcp")]
    [InlineData("MCP")]
    public void Mcp_ElsewhereOrSpelledDifferently_IsAFileToOpen(params string[] args)
    {
        LaunchOptions options = Ok(args);

        Assert.False(options.Mcp);
        Assert.Single(options.Targets);
    }

    [Fact]
    public void Mcp_Help_ShowsTheHelp_WhichDocumentsMcp()
    {
        Assert.Equal(CommandLineAction.ShowHelp, Parse("mcp", "--help").Action);
        Assert.Contains("folio mcp", CommandLineParser.HelpText, StringComparison.Ordinal);
        Assert.Contains("claude mcp add folio -- folio mcp", CommandLineParser.HelpText, StringComparison.Ordinal);
    }

    // ---- folio --ask-open (folio-15c4, ADR 0881) --------------------------------------------------------------------

    [Fact]
    public void AskOpen_AsTheFirstArgument_PassesOnARequest_WithNothingToOpen()
    {
        LaunchOptions options = Ok("--ask-open", "--data-dir", Here(@"D:\folio-data"));

        Assert.True(options.AskOpen);
        Assert.Empty(options.Targets);
        Assert.Equal(Here(@"D:\folio-data"), options.DataDir);
        Assert.False(options.BackgroundPrimary);
        Assert.Null(Ok("--ask-open").DataDir);
        Assert.False(Ok("notes.md").AskOpen);
        Assert.Contains("--ask-open", CommandLineParser.HelpText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--ask-open", "notes.md")]
    [InlineData("--ask-open", "--wait")]
    [InlineData("--ask-open", "--automation")]
    [InlineData("--ask-open", "--", "notes.md")]
    [InlineData("--ask-open=1")]
    [InlineData("--new-window", "--ask-open")]
    [InlineData("notes.md", "--ask-open")]
    [InlineData("mcp", "--ask-open")]
    public void AskOpen_StandsAlone(params string[] args)
    {
        Fails(args);
    }

    // ---- folio bridge (folio-ltg.1, ADR 0840) -----------------------------------------------------------------------

    [Fact]
    public void Bridge_AsTheFirstArgument_RunsTheSessionRelay_WithNothingToOpen()
    {
        LaunchOptions options = Ok("bridge");

        Assert.True(options.SessionBridge);
        Assert.False(options.Mcp);
        Assert.Empty(options.Targets);
        Assert.False(options.Wait);
        Assert.False(options.BackgroundPrimary);
        Assert.Null(options.DataDir);
        Assert.False(Ok("mcp").SessionBridge);
    }

    [Theory]
    [InlineData("--data-dir", @"D:\folio-data")]
    [InlineData(@"--data-dir=D:\folio-data")]
    public void Bridge_TakesADataDirectory(params string[] rest)
    {
        LaunchOptions options = Ok(["bridge", .. rest.Select(Here)]);

        Assert.True(options.SessionBridge);
        Assert.Equal(Here(@"D:\folio-data"), options.DataDir);
    }

    [Theory]
    [InlineData("bridge", "--no-start")]
    [InlineData("bridge", "--no-start", "--data-dir", @"D:\folio-data")]
    [InlineData("bridge", @"--data-dir=D:\folio-data", "--no-start")]
    public void Bridge_NoStart_ConnectsToARunningFolioOnly(params string[] args)
    {
        LaunchOptions options = Ok([.. args.Select(Here)]);

        Assert.True(options.SessionBridge);
        Assert.True(options.NoStart);
        Assert.Equal(args.Length > 2 ? Here(@"D:\folio-data") : null, options.DataDir);
        Assert.False(Ok("bridge").NoStart);
        Assert.Contains("--no-start", CommandLineParser.HelpText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--no-start")]
    [InlineData("--no-start", "notes.md")]
    [InlineData("mcp", "--no-start")]
    [InlineData("bridge", "--no-start=true")]
    [InlineData("bridge", "--NO-START")]
    public void NoStart_BelongsToBridgeOnly(params string[] args)
    {
        Fails(args);
    }

    [Theory]
    [InlineData("bridge", "notes.md")]
    [InlineData("bridge", "--wait")]
    [InlineData("bridge", "--new-window")]
    [InlineData("bridge", "--automation")]
    [InlineData("bridge", "--background-primary")]
    [InlineData("bridge", "mcp")]
    [InlineData("bridge", "--data-dir")]
    [InlineData("bridge", "--", "notes.md")]
    public void Bridge_RefusesAnythingElse(params string[] args)
    {
        Fails(args);
    }

    [Theory]
    [InlineData(".\\bridge")]
    [InlineData("--", "bridge")]
    [InlineData("BRIDGE")]
    [InlineData("notes.md", "bridge")]
    public void Bridge_ElsewhereOrSpelledDifferently_IsAFileToOpen(params string[] args)
    {
        LaunchOptions options = Ok(args);

        Assert.False(options.SessionBridge);
        Assert.NotEmpty(options.Targets);
    }

    [Fact]
    public void Bridge_IsDocumentedInTheHelp()
    {
        Assert.Contains("folio bridge [--data-dir PATH]", CommandLineParser.HelpText, StringComparison.Ordinal);
    }
}

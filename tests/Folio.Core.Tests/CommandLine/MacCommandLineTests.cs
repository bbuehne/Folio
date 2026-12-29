using System.Diagnostics;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;

namespace Folio.Core.Tests.CommandLine;

/// <summary>The arguments of the program inside Folio.app (ADR 0902).</summary>
public sealed class MacCommandLineTests
{
    private static readonly string Cwd = Path.GetFullPath(Path.GetTempPath());
    private static readonly string Data = Path.Combine(Cwd, "folio data");

    [Fact]
    public void Bridge_as_the_first_argument_relays()
    {
        MacCommandLine line = MacCommandLine.Parse(["bridge", "--no-start", "--data-dir", Data], Cwd);

        Assert.Null(line.Error);
        Assert.True(line.Bridge!.SessionBridge);
        Assert.True(line.Bridge.NoStart);
        Assert.Equal(Data, line.Bridge.DataDir);
        Assert.Empty(line.Paths);
        Assert.False(MacCommandLine.Parse(["bridge"], Cwd).Bridge!.NoStart);
    }

    [Fact]
    public void Bridge_anywhere_else_or_written_differently_is_a_file()
    {
        string file = Path.Combine(Cwd, "bridge");
        string[][] lines = [["notes.md", "bridge"], [file], ["Bridge"], ["./bridge"], ["--data-dir", Data, "bridge"], ["-NSSomething", "bridge"]];
        foreach (string[] args in lines)
        {
            MacCommandLine line = MacCommandLine.Parse(args, Cwd);

            Assert.Null(line.Bridge);
            Assert.Null(line.Error);
            Assert.Contains(args[^1], line.Paths);
        }
    }

    [Theory]
    [InlineData("bridge", "notes.md")]
    [InlineData("bridge", "--wait")]
    [InlineData("bridge", "--help")]
    [InlineData("bridge", "--data-dir")]
    [InlineData("bridge", "--data-dir", "data")]
    [InlineData("bridge", "--data-dir=data")]
    [InlineData("--data-dir")]
    [InlineData("--data-dir", "data")]
    [InlineData("--data-dir=", "notes.md")]
    public void What_cannot_be_used_is_said(params string[] args)
    {
        MacCommandLine line = MacCommandLine.Parse(args, Cwd);

        Assert.False(string.IsNullOrWhiteSpace(line.Error));
        Assert.Null(line.Bridge);
    }

    [Fact]
    public void Two_data_folders_are_refused() =>
        Assert.NotNull(MacCommandLine.Parse(["--data-dir", Data, "--data-dir=" + Data], Cwd).Error);

    [Fact]
    public void The_app_takes_files_and_leaves_out_what_macOS_adds()
    {
        MacCommandLine line = MacCommandLine.Parse(["-psn_0_12345", "a.md", "--data-dir=" + Data, "-NSDocumentRevisionsDebugMode", "b.md"], Cwd);

        Assert.Null(line.Error);
        Assert.Equal(["a.md", "b.md"], line.Paths);
        Assert.Equal(Data, line.DataDir);
        Assert.False(line.IsBackground);
    }

    [Fact]
    public void A_Folio_started_by_the_bridge_has_the_bridges_identity()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "Instances exist on Windows and macOS only.");
        string given = Data + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar;
        AppPaths bridge = AppPaths.FromEnvironment(MacCommandLine.Parse(["bridge", "--data-dir", given], Cwd).Bridge!.DataDir);
        IReadOnlyList<string> open = MacCommandLine.OpenArguments("/Applications/Folio.app", bridge.OverrideRoot);
        int args = open.ToList().IndexOf("--args");

        MacCommandLine started = MacCommandLine.Parse([.. open.Skip(args + 1)], Path.GetPathRoot(Cwd)!);
        AppPaths app = AppPaths.FromEnvironment(started.DataDir);

        Assert.True(started.IsBackground);
        Assert.Empty(started.Paths);
        Assert.Equal(InstanceIdentity.ForCurrentProcess(bridge).PipeName, InstanceIdentity.ForCurrentProcess(app).PipeName);
    }

    [Fact]
    public void Folio_is_started_in_the_background_as_its_own_program()
    {
        Assert.Equal(["-g", "-n", "/Applications/Folio.app", "--args", "--background-primary"], MacCommandLine.OpenArguments("/Applications/Folio.app", null));
        Assert.Equal(["-g", "-n", "/Applications/Folio.app", "--args", "--background-primary", "--data-dir", Data], MacCommandLine.OpenArguments("/Applications/Folio.app", Data));
    }

    [Fact]
    public void Folio_does_not_get_the_environment_of_the_bridge()
    {
        Assert.NotEmpty(Environment.GetEnvironmentVariables());

        ProcessStartInfo open = MacCommandLine.OpenCommand("/Applications/Folio.app", Data);

        Assert.Empty(open.Environment);
        Assert.False(open.UseShellExecute);
        Assert.True(open is { RedirectStandardInput: true, RedirectStandardOutput: true, RedirectStandardError: true });
        Assert.Equal("/usr/bin/open", open.FileName);
        Assert.Equal(MacCommandLine.OpenArguments("/Applications/Folio.app", Data), open.ArgumentList);
    }
}

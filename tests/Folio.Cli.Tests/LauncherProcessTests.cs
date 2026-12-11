using System.Diagnostics;
using System.Text;
using Xunit;

namespace Folio.Cli.Tests;

/// <summary>
/// The launcher as a real process in a temporary install layout (<c>&lt;tmp&gt;\Folio App\current\bin\folio.exe</c> and a test
/// double as <c>current\Folio.exe</c>). Opens no window, never runs the real Folio.exe, never touches the registry or the
/// user's PATH: PATH is changed only in the environment of the processes started here.
/// <para>
/// By default the launcher under test is this build's framework-dependent <c>folio.exe</c>. Set <c>FOLIO_LAUNCHER_UNDER_TEST</c>
/// to the NativeAOT <c>folio.exe</c> from a package's publish folder (<c>artifacts\publish\win-x64\bin\folio.exe</c>) to run the
/// same tests against the shipped binary.
/// </para>
/// </summary>
public sealed class LauncherProcessTests : IDisposable
{
    private const string EditorMessage = "Commit from the test editor";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-cli-tests-" + Guid.NewGuid().ToString("N"), "Folio App");

    public LauncherProcessTests()
    {
        string current = Path.Combine(_root, "current");
        Bin = Path.Combine(current, "bin");
        Directory.CreateDirectory(Bin);
        string? shipped = Environment.GetEnvironmentVariable("FOLIO_LAUNCHER_UNDER_TEST");
        if (!string.IsNullOrEmpty(shipped))
        {
            File.Copy(shipped, Path.Combine(Bin, "folio.exe"));
        }
        else
        {
            foreach (string file in new[] { "folio.exe", "folio.dll", "folio.runtimeconfig.json", "folio.deps.json" })
            {
                File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(Bin, file));
            }
        }

        foreach (string file in new[] { "Folio.Cli.TestEditor.dll", "Folio.Cli.TestEditor.runtimeconfig.json", "Folio.Cli.TestEditor.deps.json" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(current, file));
        }

        File.Copy(Path.Combine(AppContext.BaseDirectory, "Folio.Cli.TestEditor.exe"), Path.Combine(current, "Folio.exe"));
        FolioExe = Path.Combine(current, "Folio.exe");
        Log = Path.Combine(_root, "..", "editor-command-line.txt");
    }

    private string Bin { get; }

    private string FolioExe { get; }

    private string Log { get; }

    public void Dispose()
    {
        string top = Path.GetDirectoryName(_root)!;
        try
        {
            // git writes its objects read-only.
            foreach (string file in Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(top, recursive: true);
        }
        catch (IOException)
        {
            // A process that has not quite exited yet; the temp folder is cleaned up by the OS eventually.
        }
    }

    [Fact]
    public void The_arguments_reach_Folio_exe_character_for_character()
    {
        const string arguments = @"--wait ""C:\a b\x.md"" """" ""quo\""te"" back\\slash\\ --line 3  two  spaces";
        Result result = RunLauncher(arguments);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"\"{FolioExe}\" {arguments}", File.ReadAllText(Log));
    }

    [Fact]
    public void Exit_code_stdout_and_stderr_of_Folio_exe_pass_through()
    {
        Result result = RunLauncher("--version", ("FOLIO_TEST_EDITOR_EXIT", "42"));

        Assert.Equal(42, result.ExitCode);
        Assert.Contains("test-editor stdout", result.Stdout, StringComparison.Ordinal);
        Assert.Contains("test-editor stderr", result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_Folio_exe_the_launcher_says_so_and_exits_3()
    {
        File.Delete(FolioExe);
        Result result = RunLauncher("x.md");

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Folio.exe was not found", result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void Git_uses_folio_wait_from_PATH_as_its_editor_and_commits_the_message()
    {
        string repo = NewRepository();

        Result commit = Git(repo, "commit");

        Assert.True(commit.ExitCode == 0, $"git commit failed ({commit.ExitCode}): {commit.Stderr}");
        Assert.Equal(EditorMessage, Git(repo, "log", "-1", "--format=%B").Stdout.Trim());
        string commandLine = File.ReadAllText(Log);
        Assert.StartsWith($"\"{FolioExe}\" --wait ", commandLine, StringComparison.Ordinal);
        Assert.EndsWith("COMMIT_EDITMSG", commandLine.TrimEnd('"'), StringComparison.Ordinal);
    }

    [Fact]
    public void Git_aborts_the_commit_when_the_editor_fails()
    {
        string repo = NewRepository();

        Result commit = Git(repo, [("FOLIO_TEST_EDITOR_EXIT", "5")], "commit");

        Assert.NotEqual(0, commit.ExitCode);
        Assert.Contains("editor", commit.Stderr, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(0, Git(repo, "rev-parse", "--verify", "HEAD").ExitCode); // nothing was committed
    }

    private string NewRepository()
    {
        string repo = Path.Combine(_root, "..", "repo with space");
        Directory.CreateDirectory(repo);
        Assert.Equal(0, Git(repo, "init", "-q").ExitCode);
        File.WriteAllText(Path.Combine(repo, "a.md"), "# a\n");
        Assert.Equal(0, Git(repo, "add", "a.md").ExitCode);
        return repo;
    }

    private Result Git(string repo, params string[] arguments) => Git(repo, [], arguments);

    private Result Git(string repo, (string Name, string Value)[] environment, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = repo };
        // Isolated from the machine's and the user's git configuration; the identity is given on the command line.
        foreach (string a in new[] { "-c", "user.name=Folio Test", "-c", "user.email=folio-test@example.invalid", "-c", "commit.gpgsign=false" })
        {
            start.ArgumentList.Add(a);
        }

        foreach (string a in arguments)
        {
            start.ArgumentList.Add(a);
        }

        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(_root, "..", "empty.gitconfig");
        start.Environment.Remove("GIT_EDITOR");
        start.Environment.Remove("VISUAL");
        start.Environment.Remove("EDITOR");
        // The scenario of folio-4x5.3: the install put current\bin on PATH and the user ran git config core.editor "folio --wait".
        start.Environment["PATH"] = Bin + ";" + Environment.GetEnvironmentVariable("PATH");
        start.Environment["GIT_EDITOR"] = "folio --wait";
        start.Environment["FOLIO_TEST_EDITOR_LOG"] = Log;
        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        return Run(start);
    }

    private Result RunLauncher(string arguments, params (string Name, string Value)[] environment)
    {
        var start = new ProcessStartInfo(Path.Combine(Bin, "folio.exe"), arguments);
        start.Environment["FOLIO_TEST_EDITOR_LOG"] = Log;
        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        return Run(start);
    }

    private static Result Run(ProcessStartInfo start)
    {
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{start.FileName} did not exit within {Timeout}.");
        }

        return new Result(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    private sealed record Result(int ExitCode, string Stdout, string Stderr);
}

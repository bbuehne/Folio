using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// <c>folio --wait</c> when no Folio is running (folio-72m.18, ADR 0150): the launch starts a background primary and
/// waits like any second launch. Real processes only: the waiting launch is started with redirected standard output and
/// error, as git starts its editor, and Folio is driven through UI Automation patterns (no real input, ADR 0072). Every
/// Folio started here runs in no-activate mode with a private data directory (ADR 0114).
/// </summary>
public class WaitLaunchTests
{
    /// <summary>How long the waiting launch's output pipes may stay open after it exited (they must close with it).</summary>
    private static readonly TimeSpan PipeCloseGrace = TimeSpan.FromSeconds(5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_first_wait_launch_starts_Folio_returns_0_when_its_tab_closes_and_leaves_Folio_running()
    {
        using var workspace = new TestWorkspace();
        string waited = workspace.CopyFixture("markdown", "alerts.md");
        string later = workspace.CopyFixture("data", "sample.json");
        // A data directory with a space and a trailing backslash: the background primary must get exactly this
        // --data-dir (quoting round trip) or it would serve another identity and the launch would time out (exit 3).
        string dataDir = Path.Combine(workspace.Root, "my data") + Path.DirectorySeparatorChar;
        string[] Args(params string[] rest) => ["--data-dir", dataDir, .. rest];

        using var client = new WaitingLaunch(FolioApp.StartProcess(Args("--wait", waited)));
        int primaryId = FolioApp.WaitForPrimaryProcessId(dataDir);
        Assert.NotEqual(client.Process.Id, primaryId);
        using FolioApp primary = FolioApp.Attach(primaryId);
        Window window = primary.WaitForWindow();

        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "alerts.md"));
        Assert.False(client.Process.HasExited, "--wait must block while the document is open");

        FolioApp.Find(tab, "CloseTabButton").AsButton().Invoke();

        ProcessResult result = client.WaitForExitAndOutput();
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.StdErr);
        Assert.False(primary.Application.HasExited, "Folio must keep running after the waited-for tab closed");
        FolioApp.WaitForElement(window, "EmptyState");

        // A later launch joins the same Folio: no second primary, its file opens in the same window.
        Assert.Equal(0, FolioApp.Run(Args(later), FolioApp.Timeout).ExitCode);
        FolioApp.WaitForTabs(window, "sample.json");
        Assert.Equal(primaryId, FolioApp.WaitForPrimaryProcessId(dataDir));
    }

    [Fact]
    public void Killing_the_started_Folio_while_a_first_wait_launch_waits_exits_5()
    {
        using var workspace = new TestWorkspace();
        string waited = workspace.CopyFixture("markdown", "alerts.md");

        using var client = new WaitingLaunch(FolioApp.StartProcess(workspace.Args("--wait", waited)));
        int primaryId = FolioApp.WaitForPrimaryProcessId(workspace.DataDir);
        using (FolioApp primary = FolioApp.Attach(primaryId))
        {
            FolioApp.WaitForTabs(primary.WaitForWindow(), "alerts.md"); // the request was acknowledged and opened

            using Process process = Process.GetProcessById(primaryId);
            process.Kill();
            Assert.True(process.WaitForExit(FolioApp.Timeout));
        }

        ProcessResult result = client.WaitForExitAndOutput();
        Assert.Equal(5, result.ExitCode);
        Assert.Contains("exited before the documents were closed", result.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_wait_launch_for_a_file_the_restored_session_already_shows_waits_on_that_tab()
    {
        using var workspace = new TestWorkspace();
        string other = workspace.CopyFixture("data", "sample.json");
        string waited = workspace.CopyFixture("markdown", "alerts.md");
        await SeedSessionAsync(workspace, other, waited);

        using var client = new WaitingLaunch(FolioApp.StartProcess(workspace.Args("--wait", waited)));
        using FolioApp primary = FolioApp.Attach(FolioApp.WaitForPrimaryProcessId(workspace.DataDir));
        Window window = primary.WaitForWindow();

        // The session comes back first; the waited-for file is the restored tab, not a second one (ADR 0100, 0070).
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "sample.json", "alerts.md");
        Assert.Single(primary.Application.GetAllTopLevelWindows(primary.Automation), w => w.AutomationId == "MainWindow");

        FolioApp.Find(tabs[0], "CloseTabButton").AsButton().Invoke();
        tabs = FolioApp.WaitForTabs(window, "alerts.md");
        Assert.False(client.Process.HasExited, "closing another tab must not end the wait");

        FolioApp.Find(tabs[0], "CloseTabButton").AsButton().Invoke();
        ProcessResult result = client.WaitForExitAndOutput();
        Assert.Equal(0, result.ExitCode);
        Assert.False(primary.Application.HasExited);
    }

    [Fact]
    public void Two_first_wait_launches_at_once_share_one_Folio_and_each_ends_with_its_own_tab()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("markdown", "alerts.md");
        string second = workspace.CopyFixture("data", "sample.json");

        using var a = new WaitingLaunch(FolioApp.StartProcess(workspace.Args("--wait", first)));
        using var b = new WaitingLaunch(FolioApp.StartProcess(workspace.Args("--wait", second)));
        using FolioApp primary = FolioApp.Attach(FolioApp.WaitForPrimaryProcessId(workspace.DataDir));
        Window window = primary.WaitForWindow();

        AutomationElement[] tabs = WaitForTabSet(window, "alerts.md", "sample.json");
        Assert.Single(primary.Application.GetAllTopLevelWindows(primary.Automation), w => w.AutomationId == "MainWindow");

        FolioApp.Find(tabs.Single(t => t.Name == "sample.json"), "CloseTabButton").AsButton().Invoke();
        Assert.Equal(0, b.WaitForExitAndOutput().ExitCode);
        Assert.False(a.Process.HasExited, "the other launch still waits for its own tab");

        FolioApp.Find(FolioApp.WaitForTabs(window, "alerts.md")[0], "CloseTabButton").AsButton().Invoke();
        Assert.Equal(0, a.WaitForExitAndOutput().ExitCode);
    }

    [Fact]
    public void Git_commit_with_folio_wait_as_core_editor_completes_when_the_message_tab_is_closed()
    {
        if (FindOnPath("git.exe") is not { } git)
        {
            Assert.Skip("git is not on PATH");
            return;
        }

        using var workspace = new TestWorkspace();
        string repo = Path.Combine(workspace.Root, "repo");
        Directory.CreateDirectory(repo);
        string emptyConfig = Path.Combine(workspace.Root, "empty.gitconfig");
        File.WriteAllText(emptyConfig, string.Empty);
        File.WriteAllText(Path.Combine(repo, "readme.md"), "# test\n");

        RunGit(git, repo, emptyConfig, "init", "--quiet");
        RunGit(git, repo, emptyConfig, "add", "readme.md");

        // git runs core.editor through its shell; single quotes keep the Windows backslashes.
        string editor = $"'{FolioApp.LocateExe()}' --wait --data-dir '{workspace.DataDir}'";
        using Process commit = StartGit(git, repo, emptyConfig, "-c", "core.editor=" + editor, "commit");
        using var waiting = new WaitingLaunch(commit);

        using FolioApp primary = FolioApp.Attach(FolioApp.WaitForPrimaryProcessId(workspace.DataDir));
        Window window = primary.WaitForWindow();
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "COMMIT_EDITMSG"));
        Assert.False(commit.HasExited, "git must wait for the editor");

        // "Typing" the message: the test writes the file git gave the editor (no real input, ADR 0072), then closes
        // the tab as the user would after saving.
        string messageFile = Path.Combine(repo, ".git", "COMMIT_EDITMSG");
        File.WriteAllText(messageFile, "Commit written with Folio as the git editor\n" + File.ReadAllText(messageFile));
        FolioApp.Find(tab, "CloseTabButton").AsButton().Invoke();

        ProcessResult result = waiting.WaitForExitAndOutput();
        Assert.True(result.ExitCode == 0, $"git commit failed ({result.ExitCode}): {result.StdErr}");
        Assert.Equal("Commit written with Folio as the git editor", RunGit(git, repo, emptyConfig, "log", "-1", "--format=%s").Trim());
        Assert.False(primary.Application.HasExited, "Folio keeps running after git finished");
    }

    /// <summary>
    /// A started launch (Folio.exe or git) whose redirected output is read from the start. <see cref="WaitForExitAndOutput"/>
    /// checks what git relies on: the output pipes reach end-of-file once the process exits, i.e. no process that
    /// outlives it (the background primary) holds them.
    /// </summary>
    private sealed class WaitingLaunch : IDisposable
    {
        private readonly Task<string> _stdout;
        private readonly Task<string> _stderr;

        public WaitingLaunch(Process process)
        {
            Process = process;
            _stdout = process.StandardOutput.ReadToEndAsync(Ct);
            _stderr = process.StandardError.ReadToEndAsync(Ct);
        }

        public Process Process { get; }

        public ProcessResult WaitForExitAndOutput()
        {
            Assert.True(Process.WaitForExit(FolioApp.Timeout), "the waiting launch did not exit");
            Assert.True(
                Task.WhenAll(_stdout, _stderr).Wait(PipeCloseGrace, Ct),
                "the launch exited but its stdout/stderr pipes stayed open: a process it started inherited them");
            return new ProcessResult(Process.ExitCode, _stdout.Result, _stderr.Result);
        }

        public void Dispose()
        {
            if (!Process.HasExited)
            {
                Process.Kill(entireProcessTree: false);
            }

            Process.Dispose();
        }
    }

    private static AutomationElement[] WaitForTabSet(Window window, params string[] names)
    {
        AutomationElement[] tabs = [];
        bool ok = Retry.WhileFalse(
            () =>
            {
                tabs = FolioApp.Tabs(window);
                return tabs.Select(t => t.Name).Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal));
            },
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return ok ? tabs : throw new TimeoutException($"Expected tabs {{{string.Join(", ", names)}}} but saw [{string.Join(", ", tabs.Select(t => t.Name))}].");
    }

    /// <summary>A previous session with one window showing <paramref name="paths"/> as clean tabs, the last one active.</summary>
    private static async Task SeedSessionAsync(TestWorkspace workspace, params string[] paths)
    {
        var tabs = new List<TabSnapshot>();
        foreach (string path in paths)
        {
            TextDocument document = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document
                ?? throw new InvalidOperationException($"{path} did not load.");
            tabs.Add(new TabSnapshot(Guid.NewGuid().ToString("N"), document, IsDirty: false) { Path = path });
        }

        using var store = new SessionStore(AppPaths.Resolve(workspace.DataDir, _ => null, _ => workspace.DataDir));
        SessionFlushResult result = await store.ExitAsync(new SessionSnapshot([new WindowSnapshot(null, tabs, ActiveTabIndex: tabs.Count - 1)]), Ct);
        Assert.True(result.Succeeded);
    }

    private static string? FindOnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(dir => Path.Combine(dir.Trim(), exe))
            .FirstOrDefault(File.Exists);

    /// <summary>git isolated from the machine's configuration (no system or global config, so no hooks, signing or
    /// editor settings of the owner apply), with a fixed identity. FOLIO_NO_ACTIVATE reaches the editor (ADR 0114).</summary>
    private static Process StartGit(string git, string repo, string globalConfig, params string[] args)
    {
        var info = new ProcessStartInfo(git)
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = globalConfig;
        info.Environment.Remove("GIT_EDITOR");
        info.Environment.Remove("EDITOR");
        info.Environment.Remove("VISUAL");
        info.Environment["FOLIO_NO_ACTIVATE"] = "1";
        foreach (string arg in (string[])["-c", "user.name=Folio Test", "-c", "user.email=folio-test@example.invalid", "-c", "commit.gpgsign=false", .. args])
        {
            info.ArgumentList.Add(arg);
        }

        return Process.Start(info) ?? throw new InvalidOperationException("git did not start.");
    }

    private static string RunGit(string git, string repo, string globalConfig, params string[] args)
    {
        using Process process = StartGit(git, repo, globalConfig, args);
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(Ct);
        Task<string> stderr = process.StandardError.ReadToEndAsync(Ct);
        Assert.True(process.WaitForExit(FolioApp.Timeout), $"git {string.Join(' ', args)} did not finish");
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', args)} failed: {stderr.Result}");
        return stdout.Result;
    }
}

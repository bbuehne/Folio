using System.Diagnostics;
using System.Reflection;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Folio.Core.Ipc;
using Folio.Core.Paths;

namespace Folio.UiTests;

/// <summary>
/// A throwaway folder for one test: a private data directory (passed as <c>--data-dir</c>, so the app never touches
/// real user data and gets its own single-instance identity) and copies of fixtures. Fixture originals are never
/// opened by the app.
/// </summary>
internal sealed class TestWorkspace : IDisposable
{
    public TestWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-ui-tests", Guid.NewGuid().ToString("N"));
        DataDir = Path.Combine(Root, "data");
        Directory.CreateDirectory(DataDir);
    }

    public string Root { get; }

    public string DataDir { get; }

    /// <summary>The settings file the app reads for this data directory (AppPaths: &lt;data&gt;\roaming\settings.json).</summary>
    public string SettingsFile => Path.Combine(DataDir, "roaming", "settings.json");

    /// <summary>Copies <c>fixtures/&lt;folder&gt;/&lt;name&gt;</c> into the workspace and returns the copy's path.</summary>
    public string CopyFixture(string folder, string name, string? asName = null)
    {
        string target = Path.Combine(Root, asName ?? name);
        File.Copy(Path.Combine(FolioApp.RepoRoot, "fixtures", folder, name), target);
        return target;
    }

    public void WriteSettings(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, json);
    }

    /// <summary>Command-line arguments: the data directory first, then <paramref name="args"/>.</summary>
    public string[] Args(params string[] args) => ["--data-dir", DataDir, .. args];

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a log file may still be closing; a leftover temp folder must not fail a test.
        }
    }
}

/// <summary>Result of running Folio.exe to completion with redirected output.</summary>
internal sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

/// <summary>Launches the built Folio.exe under UI Automation and tears it down reliably.</summary>
internal sealed class FolioApp : IDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private FolioApp(Application application)
    {
        Application = application;
    }

    public UIA3Automation Automation { get; } = new();

    public Application Application { get; }

    /// <summary>The repository root (global.json + src/).</summary>
    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>
    /// FOLIO_NO_ACTIVATE=1 (ADR 0114): every Folio started by the UI tests shows its windows without activating them,
    /// so a test run never takes the keyboard from the person at the machine. Honoured only with --data-dir.
    /// </summary>
    private const string NoActivateVariable = "FOLIO_NO_ACTIVATE";

    /// <summary>Launches Folio with <paramref name="args"/>; callers pass <c>--data-dir</c> (see <see cref="TestWorkspace.Args"/>).</summary>
    public static FolioApp Launch(IReadOnlyList<string> args)
    {
        if (!args.Contains("--data-dir"))
        {
            throw new ArgumentException("UI tests must pass --data-dir so the app never touches real user data.", nameof(args));
        }

        string exe = LocateExe();
        var info = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
        info.Environment[NoActivateVariable] = "1";
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        return new FolioApp(Application.Launch(info));
    }

    /// <summary>
    /// Attaches UI Automation to a Folio started by something other than this helper (the background primary a
    /// <c>--wait</c> launch starts, ADR 0150). Disposing it closes that Folio like <see cref="Launch"/>'s.
    /// </summary>
    public static FolioApp Attach(int processId) => new(Application.Attach(processId));

    /// <summary>
    /// Waits until a primary serves <paramref name="dataDir"/>'s identity and returns its process id, learned from the
    /// pipe handshake (hello/welcome only; no request is sent, so nothing opens).
    /// </summary>
    public static int WaitForPrimaryProcessId(string dataDir)
    {
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir));
        DateTime deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            try
            {
                InstanceClient client = InstanceClient.ConnectAsync(identity.PipeName, TimeSpan.FromSeconds(1), Timeout, CancellationToken.None)
                    .GetAwaiter().GetResult();
                int pid = client.ServerProcessId;
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
                return pid;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or IpcException && DateTime.UtcNow < deadline)
            {
                // Not started yet: the waiting launch starts it, and its pipe server comes up before its window.
            }
        }
    }

    /// <summary>Starts Folio.exe as a plain process with redirected output (CLI behaviour, second launches).</summary>
    public static Process StartProcess(IReadOnlyList<string> args)
    {
        string exe = LocateExe();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.Environment[NoActivateVariable] = "1";
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        return Process.Start(info) ?? throw new InvalidOperationException("Folio.exe did not start.");
    }

    /// <summary>Runs Folio.exe to completion and returns its exit code and output; kills it after <paramref name="timeout"/>.</summary>
    public static ProcessResult Run(IReadOnlyList<string> args, TimeSpan timeout)
    {
        using Process process = StartProcess(args);
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Folio {string.Join(' ', args)} did not exit within {timeout.TotalSeconds:0}s.");
        }

        return new ProcessResult(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    /// <summary>Waits (polling, no fixed sleep) for the top-level window with the given AutomationId.</summary>
    public Window WaitForWindow(string automationId = "MainWindow")
    {
        Window? window = Retry.WhileNull(
            () => Application.GetAllTopLevelWindows(Automation).FirstOrDefault(w => w.AutomationId == automationId),
            timeout: Timeout,
            interval: TimeSpan.FromMilliseconds(100)).Result;

        return window ?? throw new TimeoutException(
            $"No top-level window with AutomationId '{automationId}' appeared within {Timeout.TotalSeconds:0.#}s " +
            $"(process id {Application.ProcessId}, exited: {Application.HasExited}).");
    }

    /// <summary>
    /// Waits until the process shows exactly <paramref name="count"/> main windows and returns them. The top-level
    /// window query is a UIA FindAll over the desktop: it is answered by each window's UI Automation provider, and
    /// while a window's UI thread is busy (WebView2 hosting, tab restore) the window can be missing from one
    /// answer and present in the next. A single immediate query is therefore not an assertion; polling for the
    /// expected count is (folio-72m.25, ADR 0190).
    /// </summary>
    public Window[] WaitForMainWindows(int count)
    {
        Window[] windows = [];
        bool ok = Retry.WhileFalse(
            () => (windows = [.. Application.GetAllTopLevelWindows(Automation).Where(w => w.AutomationId == "MainWindow")]).Length == count,
            timeout: Timeout,
            interval: TimeSpan.FromMilliseconds(100)).Result;

        return ok ? windows : throw new TimeoutException(
            $"Expected {count} main window(s) but saw {windows.Length} within {Timeout.TotalSeconds:0.#}s " +
            $"(process id {Application.ProcessId}, exited: {Application.HasExited}).");
    }

    /// <summary>The document tabs of <paramref name="window"/>, in strip order.</summary>
    public static AutomationElement[] Tabs(Window window) =>
        window.FindAllDescendants(cf => cf.ByAutomationId("DocumentTab"));

    /// <summary>Waits until the tab titles of <paramref name="window"/> equal <paramref name="expected"/> (in order) and returns the tabs.</summary>
    public static AutomationElement[] WaitForTabs(Window window, params string[] expected)
    {
        AutomationElement[] tabs = [];
        bool ok = Retry.WhileFalse(
            () =>
            {
                tabs = Tabs(window);
                return tabs.Select(t => t.Name).SequenceEqual(expected);
            },
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;

        if (!ok)
        {
            throw new TimeoutException(
                $"Expected tabs [{string.Join(", ", expected)}] but saw [{string.Join(", ", tabs.Select(t => t.Name))}].");
        }

        return tabs;
    }

    /// <summary>Waits for a descendant with <paramref name="automationId"/> whose Name satisfies <paramref name="predicate"/>.</summary>
    public static AutomationElement WaitForElement(AutomationElement root, string automationId, Func<AutomationElement, bool>? predicate = null)
    {
        AutomationElement? found = Retry.WhileNull(
            () => root.FindAllDescendants(cf => cf.ByAutomationId(automationId)).FirstOrDefault(e => predicate is null || predicate(e)),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return found ?? throw new TimeoutException($"No element '{automationId}' matching the condition appeared.");
    }

    /// <summary>The first descendant with <paramref name="automationId"/>; fails the test if there is none.</summary>
    public static AutomationElement Find(AutomationElement root, string automationId) =>
        root.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new InvalidOperationException($"No element with AutomationId '{automationId}' under '{root.Name}'.");

    /// <summary>Opens a top-level menu and invokes the item with the given AutomationId (a command id).</summary>
    public static void InvokeMenu(Window window, string menuAutomationId, string itemAutomationId)
    {
        MenuItem menu = Find(window, menuAutomationId).AsMenuItem();
        menu.Expand();
        AutomationElement item = Retry.WhileNull(
            () => menu.FindFirstDescendant(new PropertyCondition(menu.Automation.PropertyLibrary.Element.AutomationId, itemAutomationId)),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException($"Menu item '{itemAutomationId}' did not appear under '{menuAutomationId}'.");
        item.AsMenuItem().Invoke();
    }

    /// <summary>Closes the app gracefully, killing it if it does not exit in time.</summary>
    public void Dispose()
    {
        try
        {
            if (!Application.HasExited)
            {
                Application.Close();
                if (!Retry.WhileFalse(() => Application.HasExited, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Success)
                {
                    Application.Kill();
                }
            }
        }
        finally
        {
            Application.Dispose();
            Automation.Dispose();
        }
    }

    /// <summary>
    /// Finds Folio.exe in the WPF project's build output for the configuration this test assembly was
    /// built with. The UI test project has a build-order reference to the app, so a normal solution or
    /// project build always produces it first.
    /// </summary>
    internal static string LocateExe()
    {
        string configuration = typeof(FolioApp).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "BuildConfiguration").Value!;

        string binDir = Path.Combine(RepoRoot, "src", "Folio.App.Wpf", "bin", configuration);
        string[] candidates = Directory.Exists(binDir)
            ? Directory.GetFiles(binDir, "Folio.exe", SearchOption.AllDirectories)
            : [];

        if (candidates.Length == 0)
        {
            throw new FileNotFoundException(
                $"Folio.exe was not found under '{binDir}'. Build the app first: " +
                $"dotnet build Folio.slnx -c {configuration}");
        }

        return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"Could not locate the repository root (global.json + src/) above '{AppContext.BaseDirectory}'.");
    }
}

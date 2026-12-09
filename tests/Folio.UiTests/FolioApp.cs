using System.Diagnostics;
using System.Reflection;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace Folio.UiTests;

/// <summary>Launches the built Folio.exe under UI Automation and tears it down reliably.</summary>
internal sealed class FolioApp : IDisposable
{
    private readonly UIA3Automation _automation = new();

    private FolioApp(Application application)
    {
        Application = application;
    }

    public Application Application { get; }

    public static FolioApp Launch()
    {
        string exe = LocateExe();
        return new FolioApp(Application.Launch(new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        }));
    }

    /// <summary>Waits (polling, no fixed sleep) for the top-level window with the given AutomationId.</summary>
    public Window WaitForWindow(string automationId, TimeSpan timeout)
    {
        Window? window = Retry.WhileNull(
            () => Application.GetAllTopLevelWindows(_automation)
                .FirstOrDefault(w => w.AutomationId == automationId),
            timeout: timeout,
            interval: TimeSpan.FromMilliseconds(100)).Result;

        return window ?? throw new TimeoutException(
            $"No top-level window with AutomationId '{automationId}' appeared within {timeout.TotalSeconds:0.#}s " +
            $"(process id {Application.ProcessId}, exited: {Application.HasExited}).");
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
            _automation.Dispose();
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

        string root = FindRepoRoot();
        string binDir = Path.Combine(root, "src", "Folio.App.Wpf", "bin", configuration);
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

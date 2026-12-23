using System.Diagnostics;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.CommandLine;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// <c>folio --ask-open</c> end to end with the real Folio.exe (folio-15c4, ADR 0881): a program's request shows the question in the running
/// window, "Allow for this folder" opens the file and is remembered, and the next file of that folder opens without a question. The caller
/// only ever learns that Folio asked. Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114).
/// <para>Written for CI; not run on the development machine when it was written (machine-load rule).</para>
/// </summary>
public class OpenRequestUiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_program_asks_once_for_a_folder_and_its_files_open_in_the_running_window()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "connections": { "openRequests": true } }""");
        string project = Directory.CreateDirectory(Path.Combine(workspace.Root, "project")).FullName;
        Directory.CreateDirectory(Path.Combine(project, ".git")); // what makes it a project folder
        string first = Path.Combine(workspace.Root, "first.md");
        await File.WriteAllTextAsync(first, "first\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(project, "one.md"), "one\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(project, "two.md"), "two\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(first));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "first.md");
        Assert.False(IsBarShown(window)); // a hidden bar stays in the tree, marked off screen

        Assert.Equal((ExitCodes.Success, "file.asked"), await AskAsync(workspace, project, "one.md"));
        Assert.True(Retry.WhileFalse(() => IsBarShown(window), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Success, "the question must appear");
        AutomationElement bar = FolioApp.WaitForRegion(window, "OpenRequestBar");
        Assert.Contains("one.md", bar.Name, StringComparison.Ordinal);
        Assert.Contains("Test program", bar.Name, StringComparison.Ordinal);
        FolioApp.WaitForTabs(window, "first.md"); // nothing opens before the answer
        Assert.Equal((ExitCodes.Busy, "file.refused"), await AskAsync(workspace, project, "two.md"));

        // The opening buttons are off for a moment after the question appears.
        FolioApp.WaitForElement(bar, "OpenRequest_AllowFolder", e => e.IsEnabled).Patterns.Invoke.Pattern.Invoke();
        FolioApp.WaitForTabs(window, "first.md", "one.md");
        Assert.True(Retry.WhileTrue(() => IsBarShown(window), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Success, "the question must go after the answer");
        using (JsonDocument settings = JsonDocument.Parse(await File.ReadAllTextAsync(workspace.SettingsFile, Ct)))
        {
            JsonElement folder = Assert.Single(settings.RootElement.GetProperty("connections").GetProperty("openRequestFolders").EnumerateArray());
            Assert.EndsWith("project", folder.GetString(), StringComparison.OrdinalIgnoreCase);
        }

        // Folio takes one request a second, and starting a program can be faster than that.
        await Task.Delay(TimeSpan.FromSeconds(1.2), Ct);
        Assert.Equal((ExitCodes.Success, "file.asked"), await AskAsync(workspace, project, "two.md"));
        FolioApp.WaitForTabs(window, "first.md", "one.md", "two.md");
        Assert.False(IsBarShown(window));
        Assert.Equal("one\n", await File.ReadAllTextAsync(Path.Combine(project, "one.md"), Ct));
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    private static bool IsBarShown(Window window) => FolioApp.HasVisibleChild(window, "OpenRequestBar");

    private static async Task<(int ExitCode, string? Type)> AskAsync(TestWorkspace workspace, string project, string path)
    {
        string exe = FolioApp.LocateExe();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        info.Environment["FOLIO_NO_ACTIVATE"] = "1";
        info.Environment[TestMonitor.EnvironmentVariable] = FolioApp.TestMonitorValue;
        foreach (string arg in (string[])["--ask-open", "--data-dir", workspace.DataDir]) // the command comes first
        {
            info.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException("Folio.exe did not start.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(FolioApp.Timeout);
        try
        {
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { type = "file.askOpen", protocol = 1, client = "Test program", project, path }) + "\n");
            process.StandardInput.Close();
            string answer = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            using JsonDocument json = JsonDocument.Parse(answer);
            return (process.ExitCode, json.RootElement.GetProperty("type").GetString());
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}

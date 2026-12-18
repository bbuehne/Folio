using System.Diagnostics;
using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// End-to-end shell behaviour against the real Folio.exe (folio-72m.8). Every launch uses a private data directory
/// and copies of fixtures (<see cref="TestWorkspace"/>). Waits poll UI Automation; there are no fixed sleeps.
/// </summary>
public class ShellTests
{
    [Fact]
    public void Opening_a_file_from_the_command_line_shows_a_tab_with_its_name_and_the_window_title()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();

        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "alerts.md"));
        Assert.StartsWith(file + ". ", tab.HelpText, StringComparison.Ordinal); // the full path (the tab's tool tip text, folio-8gx.6), then the watch mode (ADR 0838)
        Assert.True(Retry.WhileFalse(() => window.Title == "alerts.md - Folio", FolioApp.Timeout).Result, window.Title);
        Assert.NotNull(FolioApp.TryEditorHost(window));
    }

    [Fact]
    public void A_second_launch_adds_its_file_to_the_running_window_and_exits_0()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("markdown", "alerts.md");
        string second = workspace.CopyFixture("data", "sample.json");
        using FolioApp app = FolioApp.Launch(workspace.Args(first));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        ProcessResult result = FolioApp.Run(workspace.Args(second), FolioApp.Timeout);

        Assert.Equal(0, result.ExitCode);
        FolioApp.WaitForTabs(window, "alerts.md", "sample.json");
        app.WaitForMainWindows(1);
    }

    [Fact]
    public void File_New_from_the_menu_adds_an_untitled_tab()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        FolioApp.InvokeMenu(window, "Menu_File", "file.new");

        AutomationElement untitled = Assert.Single(FolioApp.WaitForTabs(window, "Untitled-1"));
        Assert.StartsWith("Unsaved document. ", untitled.HelpText, StringComparison.Ordinal); // the tab's tool tip text (folio-8gx.6), then the watch mode (ADR 0838)
        // An untitled tab is Markdown (ADR 0063) and the status bar shows it.
        FolioApp.WaitForStatus(window, "StatusLanguage", e => e.Name == "Language: Markdown");
    }

    [Fact]
    public void The_close_button_and_File_Close_Tab_close_tabs_and_the_last_close_leaves_an_empty_window()
    {
        using var workspace = new TestWorkspace();
        string a = workspace.CopyFixture("markdown", "alerts.md");
        string b = workspace.CopyFixture("data", "sample.json");
        using FolioApp app = FolioApp.Launch(workspace.Args(a, b));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "alerts.md", "sample.json");

        AutomationElement close = FolioApp.FindChild(tabs[0], "CloseTabButton");
        Assert.Equal("Close alerts.md", close.Name);
        close.AsButton().Invoke();
        tabs = FolioApp.WaitForTabs(window, "sample.json");

        // Middle click is covered in-process (Folio.App.Wpf.Tests): neither real input (it goes to the foreground
        // window, which a test cannot reliably own) nor posted mouse messages (WPF ignores them) can drive it here.
        FolioApp.InvokeMenu(window, "Menu_File", "file.close");
        FolioApp.WaitForTabs(window);

        FolioApp.WaitForRegion(window, "EmptyState");
        Assert.Equal("Folio", window.Title);
        Assert.False(app.Application.HasExited); // closing the last tab keeps the window (ADR 0063)
    }

    [Fact]
    public void The_status_bar_shows_encoding_and_line_endings_of_a_crlf_file_with_bom()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md");

        FolioApp.WaitForStatus(window, "StatusEncoding", e => e.Name == "Encoding: UTF-8 with BOM");
        FolioApp.WaitForStatus(window, "StatusLineEnding", e => e.Name == "Line endings: CRLF");
        // A Markdown file opens in the default view, rendered (view.defaultMode, ADR 0733); the status bar shows the tab's mode.
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
    }

    [Fact]
    public void Move_tab_left_and_right_commands_reorder_tabs_and_show_their_shortcuts()
    {
        using var workspace = new TestWorkspace();
        string a = workspace.CopyFixture("markdown", "alerts.md");
        string b = workspace.CopyFixture("data", "sample.json");
        using FolioApp app = FolioApp.Launch(workspace.Args(a, b));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md", "sample.json"); // sample.json opened last, so it is active

        // Driven through the menu: real key presses would go to whichever window is in the foreground (see
        // WindowCapture). The shortcut is checked through the menu item's UIA AcceleratorKey, which the shell
        // fills from the same registry gesture it turns into the window's key binding.
        FolioApp.InvokeMenu(window, "Menu_Window", "tab.moveLeft");
        FolioApp.WaitForTabs(window, "sample.json", "alerts.md");
        FolioApp.InvokeMenu(window, "Menu_Window", "tab.moveRight");
        FolioApp.WaitForTabs(window, "alerts.md", "sample.json");

        MenuItem windowMenu = FolioApp.TopMenu(window, "Menu_Window");
        windowMenu.Expand();
        AutomationElement moveLeft = FolioApp.WaitForElement(windowMenu, "tab.moveLeft");
        Assert.Equal("Ctrl+Shift+PageUp", moveLeft.Properties.AcceleratorKey.ValueOrDefault);
        Assert.Equal("Ctrl+Shift+PageDown", FolioApp.Find(windowMenu, "tab.moveRight").Properties.AcceleratorKey.ValueOrDefault);
        windowMenu.Collapse();
    }

    [Fact]
    public void A_waiting_second_launch_exits_0_when_its_tab_is_closed()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("markdown", "alerts.md");
        string waited = workspace.CopyFixture("data", "sample.json");
        // folio-8gx.7: this hand-off once gave the primary the foreground. The watcher also catches an activation that the
        // foreground lock refused (the window becoming active in Folio's own UI thread), so a regression shows up even when
        // the person at the machine is typing.
        using var watcher = FolioActivationWatcher.Start();
        using FolioApp app = FolioApp.Launch(workspace.Args(first));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        using Process client = FolioApp.StartProcess(workspace.Args("--wait", waited));
        try
        {
            AutomationElement[] tabs = FolioApp.WaitForTabs(window, "alerts.md", "sample.json");
            Assert.False(client.HasExited, "--wait must block while the document is open");

            FolioApp.FindChild(tabs[1], "CloseTabButton").AsButton().Invoke();

            Assert.True(client.WaitForExit(FolioApp.Timeout), "--wait client did not exit after its tab closed");
            Assert.Equal(0, client.ExitCode);
            FolioApp.WaitForTabs(window, "alerts.md");
            FolioApp.AssertNoActivateStyle(window); // still on after the hand-off and the tab changes
        }
        finally
        {
            if (!client.HasExited)
            {
                client.Kill();
            }
        }

        string[] violations = watcher.Stop();
        TestContext.Current.SendDiagnosticMessage($"[folio-8gx.7] {watcher.Describe()}");
        Assert.True(violations.Length == 0, "A Folio window was activated:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Help_prints_usage_and_exits_0()
    {
        using var workspace = new TestWorkspace();
        ProcessResult result = FolioApp.Run(workspace.Args("--help"), FolioApp.Timeout);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Usage: folio", result.StdOut, StringComparison.Ordinal);
        Assert.Empty(result.StdErr);
    }

    [Fact]
    public void Version_prints_the_version_and_exits_0()
    {
        using var workspace = new TestWorkspace();
        ProcessResult result = FolioApp.Run(workspace.Args("--version"), FolioApp.Timeout);

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("Folio ", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_arguments_print_an_error_and_exit_2_without_starting_the_app()
    {
        using var workspace = new TestWorkspace();
        ProcessResult result = FolioApp.Run(workspace.Args("--no-such-option"), FolioApp.Timeout);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("Unknown option '--no-such-option'", result.StdErr, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(workspace.DataDir, "local", "Logs")), "a usage error must not start logging or the app");
    }

    [Fact]
    public void The_theme_setting_switches_between_light_and_dark_live()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "theme": "light" }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        WaitForTheme(window, "Light", light: true);

        workspace.WriteSettings("""{ "theme": "dark" }""");
        WaitForTheme(window, "Dark", light: false);

        workspace.WriteSettings("""{ "theme": "light" }""");
        WaitForTheme(window, "Light", light: true);
    }

    /// <summary>
    /// Waits until the window reports the theme (ItemStatus "theme:X") and its status bar is actually painted light
    /// or dark (mean luminance of a screen capture), so both the state and the rendering are checked.
    /// </summary>
    internal static void WaitForTheme(Window window, string theme, bool light)
    {
        Assert.True(
            Retry.WhileFalse(() => window.Properties.ItemStatus.ValueOrDefault == "theme:" + theme, FolioApp.Timeout).Result,
            $"ItemStatus was '{window.Properties.ItemStatus.ValueOrDefault}', expected theme:{theme}");

        AutomationElement statusBar = FolioApp.WaitForRegion(window, "StatusBar");
        double luminance = 0;
        bool painted = Retry.WhileFalse(
            () =>
            {
                luminance = MeanLuminance(WindowCapture.Capture(window, statusBar));
                return light ? luminance > 0.7 : luminance < 0.3;
            },
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(painted, $"Status bar luminance {luminance:0.00} does not look {(light ? "light" : "dark")}.");
    }

    internal static double MeanLuminance(Bitmap bitmap)
    {
        using (bitmap)
        {
            double sum = 0;
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 4)
                {
                    Color c = bitmap.GetPixel(x, y);
                    sum += ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / 255.0;
                    count++;
                }
            }

            return count == 0 ? 0 : sum / count;
        }
    }
}

using System.Windows;
using System.Windows.Automation;
using Folio.App.Wpf.Settings;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Loads the settings window's XAML without showing it (no window, no focus): resources resolve, every setting has a
/// named control, and the broken-file controls follow the view model (folio-72m.14).
/// </summary>
public sealed class SettingsWindowLoadTests
{
    private static readonly string[] ControlIds =
    [
        "Setting_Theme", "Setting_DefaultViewMode", "Setting_WatchMode", "Setting_HotExit", "Setting_AutosaveMode", "Setting_AutosaveDelay",
        "Setting_WordWrap", "Setting_Minimap", "Setting_LineNumbers", "Setting_FontSize", "Setting_Zoom",
        "Setting_InterfaceScale", "Setting_FollowWindowsTextSize",
        "Setting_RemoteContent", "Setting_HtmlScripts", "Setting_LargeFileThreshold",
        "Setting_AssociateMarkdown", "Setting_AssociateHtml", "Setting_AssociateLatex", "Setting_AssociateText", "Setting_AskToMakeDefault", "Setting_AssociateFolders", "Setting_MakeDefault", "Setting_DefaultCheckAgain", "Setting_FolioOnPath",
        "Setting_ExplorerPreview", "Setting_CheckForUpdatesOnStartup", "Setting_CustomCss", "Setting_HtmlRemoteContent",
        "Setting_PrintPageSize", "Setting_PrintOrientation", "Setting_PrintTheme", "Setting_PrintMargin", "Setting_PrintBackgrounds", "Setting_PrintHeaderFooter",
        "Setting_Theme_System", "Setting_Theme_Light", "Setting_Theme_Dark",
        "Setting_DefaultViewMode_Rendered", "Setting_DefaultViewMode_Split", "Setting_DefaultViewMode_Raw",
        "Setting_IssueIdSource_Off", "Setting_IssueIdSource_RepositoryFile", "Setting_IssueIdSource_Eponine",
        "Setting_PrintOrientation_Portrait", "Setting_PrintOrientation_Landscape", "Setting_PrintTheme_Light", "Setting_PrintTheme_Document",
        "Setting_OpenStylesheet",
        "Settings_OpenFile", "Settings_FilePath", "Settings_ResetFile",
        "Settings_Search", "Settings_Pages", "Settings_PagePicker", "Settings_ResetPage", "Settings_ChangedOnly", "Settings_GoToPrivacy",
        "Settings_CheckForUpdates", "Settings_ShowShortcuts",
        "Shortcuts_Search", "Shortcuts_List", "Shortcuts_Change", "Shortcuts_Remove", "Shortcuts_Reset", "Shortcuts_ResetAll", "Shortcuts_Cancel",
        "Settings_OpenFolder", "Settings_OpenFileAbout",
    ];

    // Texts and status lines the UI tests and Snap read (not controls, so no accessible name is required of them).
    private static readonly string[] TextIds =
    [
        "Setting_Zoom_Error", "Setting_AutosaveDelay_Error", "Setting_FontSize_Error", "Setting_PrintMargin_Error", "Setting_LargeFileThreshold_Error",
        "Setting_InterfaceScaleSummary", "Setting_DefaultMarkdownStatus", "Setting_DefaultHtmlStatus", "Setting_MakeDefaultHint", "Setting_DefaultAppSection",
        "Settings_DiagnosticsBanner", "Settings_DiagnosticsTitle", "Settings_BlockedNote", "Settings_Diagnostics", "Settings_SaveError", "Settings_Form",
        "Settings_PageTitle", "Settings_ResultSummary", "Settings_NoResults", "Settings_Version",
        "Shortcuts_Problems", "Shortcuts_Summary", "Shortcuts_Status", "Shortcuts_Error",
    ];

    private static Dictionary<string, DependencyObject> Index(DependencyObject root)
    {
        var found = new Dictionary<string, DependencyObject>();
        void Walk(DependencyObject node)
        {
            string id = AutomationProperties.GetAutomationId(node);
            if (id.Length > 0)
            {
                found.TryAdd(id, node);
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d)
                {
                    Walk(d);
                }
            }
        }

        Walk(root);
        return found;
    }

    private static string WriteSettingsDir(string? json, out AppPaths paths)
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        if (json is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(paths.SettingsFile)!);
            File.WriteAllText(paths.SettingsFile, json);
        }

        return dir;
    }

    [Fact]
    public void The_window_loads_and_every_setting_has_a_named_control()
    {
        string dir = WriteSettingsDir(null, out AppPaths paths);
        try
        {
            Sta.Run(() =>
            {
                using var store = new SettingsStore(paths);
                using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs());
                var window = new SettingsWindow(model);

                Dictionary<string, DependencyObject> ids = Index(window);
                foreach (string id in ControlIds)
                {
                    Assert.True(ids.ContainsKey(id), $"No element with AutomationId {id}");
                    if (id != "Settings_FilePath")
                    {
                        // A button is named by its text (or, when its content is an icon and text, by AutomationProperties.Name);
                        // a radio button by its text; every other control by an explicit AutomationProperties.Name.
                        string name = AutomationProperties.GetName(ids[id]) is { Length: > 0 } explicitName
                            ? explicitName
                            : ids[id] is System.Windows.Controls.ContentControl control ? control.Content as string ?? string.Empty : string.Empty;
                        Assert.False(string.IsNullOrWhiteSpace(name), $"{id} has no accessible name");
                    }
                }

                foreach (string id in TextIds)
                {
                    Assert.True(ids.ContainsKey(id), $"No element with AutomationId {id}");
                }

                Assert.Equal("SettingsWindow", AutomationProperties.GetAutomationId(window));
                Assert.Same(model, window.DataContext);
                // Healthy file: no reset button, no problem banner.
                Assert.Equal(Visibility.Collapsed, ((UIElement)ids["Settings_ResetFile"]).Visibility);
                Assert.Equal(Visibility.Collapsed, ((UIElement)ids["Settings_DiagnosticsBanner"]).Visibility);
                Assert.True(((UIElement)ids["Settings_Form"]).IsEnabled);
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }

    [Fact]
    public void An_unusable_file_disables_the_form_and_shows_reset_and_the_banner()
    {
        string dir = WriteSettingsDir("{ nope", out AppPaths paths);
        try
        {
            Sta.Run(() =>
            {
                using var store = new SettingsStore(paths);
                using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs());
                var window = new SettingsWindow(model);

                Dictionary<string, DependencyObject> ids = Index(window);
                Assert.Equal(Visibility.Visible, ((UIElement)ids["Settings_ResetFile"]).Visibility);
                Assert.Equal(Visibility.Visible, ((UIElement)ids["Settings_DiagnosticsBanner"]).Visibility);
                Assert.False(((UIElement)ids["Settings_Form"]).IsEnabled);
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }
}

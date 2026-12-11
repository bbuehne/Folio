using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Folio.App.Wpf.Updates;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Updates;
using Folio.ViewModels.Integration;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Integration;

/// <summary>
/// Creates "Make Folio the default" (ADR 0735) for a running primary: in an installed copy that follows its settings
/// (<see cref="ShellIntegrationPolicy"/>), with the real <c>AssocQueryString</c> and a launcher that opens Windows Settings;
/// with the test hook (<see cref="DefaultApps.TestVariable"/>, overridden data folder only), with fakes that never touch
/// Windows. Otherwise null: dev builds, ordinary tests, Snap and automation runs have no registration to make default.
/// </summary>
internal static class DefaultAppStartup
{
    public static DefaultAppViewModel? Create(SettingsStore settings, AppPaths paths, bool automationMode, IUiDispatcher dispatcher, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.IsOverridden)
        {
            string? hook = Environment.GetEnvironmentVariable(DefaultApps.TestVariable);
            if (hook is not ("other" or "folio"))
            {
                return null;
            }

            var query = new TestAssociationQuery(hook == "folio");
            var launcher = new TestDefaultAppsLauncher(Path.Combine(paths.LocalRoot, DefaultApps.TestLaunchLogFileName), query);
            log.LogInformation("Make Folio the default: test hook ({Hook}); Windows is not queried and Settings is never opened", hook);
            return new DefaultAppViewModel(settings, query, exePath: null, launcher, dispatcher, log);
        }

        string? root = VelopackStartup.InstallRoot;
        if (!ShellIntegrationPolicy.FollowsSettings(root, paths.IsOverridden, automationMode))
        {
            return null;
        }

        return new DefaultAppViewModel(
            settings, new WindowsAssociationQuery(), InstallLayout.CurrentExePath(root!), new ShellDefaultAppsLauncher(), dispatcher, log);
    }

    /// <summary>Opens Windows' Default apps page with ShellExecute; refuses anything but an <c>ms-settings:defaultapps</c> URI.</summary>
    private sealed class ShellDefaultAppsLauncher : IDefaultAppsLauncher
    {
        public string? Open(Uri settingsPage)
        {
            ArgumentNullException.ThrowIfNull(settingsPage);
            if (!settingsPage.IsAbsoluteUri || settingsPage.Scheme != "ms-settings" || !settingsPage.AbsoluteUri.StartsWith("ms-settings:defaultapps", StringComparison.Ordinal))
            {
                return "only the Default apps page of Windows Settings is opened";
            }

            try
            {
                using Process? process = Process.Start(new ProcessStartInfo(settingsPage.AbsoluteUri) { UseShellExecute = true });
                return null;
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
            {
                return e.Message;
            }
        }
    }

    /// <summary>The test hook's defaults: another app, or Folio, for every extension.</summary>
    private sealed class TestAssociationQuery(bool folio) : IAssociationQuery
    {
        public bool Folio { get; set; } = folio;

        public string? DefaultProgId(string extension) =>
            Folio
                ? FileAssociations.All.First(t => t.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase)).ProgId
                : "Test.OtherApp";

        public string? DefaultExecutable(string extension) => Folio ? null : @"C:\Test\OtherApp.exe";
    }

    /// <summary>Records the page instead of opening it; the "user" then chooses Folio.</summary>
    private sealed class TestDefaultAppsLauncher(string logFile, TestAssociationQuery query) : IDefaultAppsLauncher
    {
        public string? Open(Uri settingsPage)
        {
            ArgumentNullException.ThrowIfNull(settingsPage);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
                File.AppendAllText(logFile, settingsPage.AbsoluteUri + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return e.Message;
            }

            query.Folio = true;
            return null;
        }
    }
}

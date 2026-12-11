using System.Diagnostics;
using Folio.App.Wpf.Updates;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Integration;

/// <summary>Creates the shell integration follower of a running primary (associations and PATH), only where the policy allows it (ADR 0724, 0731).</summary>
internal static class ShellIntegrationStartup
{
    /// <summary>The started follower in an installed copy run normally; null in dev, test, Snap and automation runs.</summary>
    public static ShellIntegrationFollower? StartFollower(SettingsStore settings, AppPaths paths, bool automationMode, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string? root = VelopackStartup.InstallRoot;
        if (!ShellIntegrationPolicy.FollowsSettings(root, paths.IsOverridden, automationMode))
        {
            log.LogDebug("Shell integration: settings stored only (installed {Installed}, data dir overridden {Overridden}, automation {Automation})",
                root is not null, paths.IsOverridden, automationMode);
            return null;
        }

        var integration = new ShellIntegration(WindowsRegistryAccess.CurrentUser(), new WindowsShellChangeNotifier(), root!);
        var follower = new ShellIntegrationFollower(settings, integration, log, run: null, paths, IsPreviewHandlerRunning);
        follower.Start();
        return follower;
    }

    /// <summary>True while any Folio.PreviewHandler.exe runs (its log and WebView2 user data are open; folio-4x5.18).</summary>
    private static bool IsPreviewHandlerRunning()
    {
        Process[] running = Process.GetProcessesByName("Folio.PreviewHandler");
        foreach (Process process in running)
        {
            process.Dispose();
        }

        return running.Length > 0;
    }
}

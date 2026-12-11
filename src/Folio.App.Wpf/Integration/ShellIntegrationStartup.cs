using Folio.App.Wpf.Updates;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Integration;

/// <summary>Creates the association follower of a running primary, only where the policy allows it (ADR 0724).</summary>
internal static class ShellIntegrationStartup
{
    /// <summary>The started follower in an installed copy run normally; null in dev, test, Snap and automation runs.</summary>
    public static FileAssociationFollower? StartFollower(SettingsStore settings, AppPaths paths, bool automationMode, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string? root = VelopackStartup.InstallRoot;
        if (!ShellIntegrationPolicy.FollowsSettings(root, paths.IsOverridden, automationMode))
        {
            log.LogDebug("File associations: settings stored only (installed {Installed}, data dir overridden {Overridden}, automation {Automation})",
                root is not null, paths.IsOverridden, automationMode);
            return null;
        }

        var integration = new ShellIntegration(WindowsRegistryAccess.CurrentUser(), new WindowsShellChangeNotifier(), root!);
        var follower = new FileAssociationFollower(settings, integration, log);
        follower.Start();
        return follower;
    }
}

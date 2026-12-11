using System.IO;
using Folio.App.Wpf.Integration;
using Folio.Core.Integration;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Updates;
using Microsoft.Extensions.Logging;
using Velopack;

namespace Folio.App.Wpf.Updates;

/// <summary>
/// Velopack's startup, the first thing <see cref="Program.Main"/> does (ADR 0700). <c>VelopackApp.Run()</c> handles the
/// install, update and uninstall hooks (it runs the hook and exits the process inside <c>Run()</c>), before the command line,
/// logging, the single-instance election or any WPF or WebView2 object exists. <c>Run()</c> itself is called in <c>Main</c>
/// (vpk pack checks that it is in the entry point); this class decides whether to call it and configures the builder.
/// Dev and test builds (no install layout and no hook argument) skip Velopack entirely, so they never initialize it (it
/// would write a log under <c>%LOCALAPPDATA%\velopack</c>) and never apply anything.
/// </summary>
internal static class VelopackStartup
{
    /// <summary>The install root when this exe runs from a Velopack layout, else null. Set by <see cref="ShouldRun"/>.</summary>
    public static string? InstallRoot { get; private set; }

    /// <summary>Detects the install layout (sets <see cref="InstallRoot"/>) and says whether Velopack must run.</summary>
    public static bool ShouldRun(string[] args)
    {
        InstallRoot = InstallLayout.Detect(Environment.ProcessPath, File.Exists);
        return InstallLayout.ShouldRunVelopackStartup(args, InstallRoot);
    }

    /// <summary>
    /// Configures the builder: Folio's hooks and "never apply at startup". Hooks (no UI, Velopack's 30 s / 15 s limits):
    /// after install and after update (in the new version), the per-user integration as the settings say (ADR 0724:
    /// associations, "Open with Folio", <c>folio</c> on PATH); before uninstall, the integration removed and the cache deleted.
    /// </summary>
    public static VelopackApp Configure(VelopackApp app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        string? root = InstallRoot;
        return app
            .SetArgs(args)
            // Never apply a downloaded update at startup (ADR 0703): a second launch (a file opened from Explorer, the
            // CLI, a "folio --wait" from git) would otherwise run the updater, which kills every process running from
            // current\, including the primary that holds the user's unsaved work. Updates are applied only after the
            // primary went through the exit flow.
            .SetAutoApplyOnStartup(false)
            .OnAfterInstallFastCallback(_ => RunIntegrationHook(root, "Install", (integration, settings) => integration.Install(settings)))
            .OnAfterUpdateFastCallback(_ => RunIntegrationHook(root, "Update", (integration, settings) => integration.Updated(settings)))
            .OnBeforeUninstallFastCallback(_ => OnBeforeUninstall(root));
    }

    /// <summary>
    /// Velopack's before-uninstall hook (30 s limit, no UI, cannot cancel): deletes only the regenerable cache
    /// (ADR 0010). User data stays. Never throws.
    /// </summary>
    private static void OnBeforeUninstall(string? installRoot)
    {
        // First the registry (fast), then the cache (may retry for seconds while WebView2 processes exit).
        RunIntegrationHook(installRoot, "Uninstall", (integration, _) => integration.Uninstall());
        try
        {
            AppPaths paths = AppPaths.FromEnvironment(null);
            UninstallCleanupResult result = UninstallCleanup.DeleteCache(paths, installRoot, UninstallCleanup.DefaultBudget);
            using FolioLogging logging = FolioLogging.Create(paths);
            ILogger log = logging.LoggerFactory.CreateLogger("Folio.Uninstall");
            if (result.Deleted)
            {
                log.LogInformation("Uninstall: cache folder {Path} deleted ({Attempts} attempts); user data kept", paths.CacheDirectory, result.Attempts);
            }
            else
            {
                log.LogWarning("Uninstall: cache folder {Path} not deleted after {Attempts} attempts: {Error}", paths.CacheDirectory, result.Attempts, result.Error);
            }

            logging.FlushAsync().Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            // Nothing can be reported from a hook; the uninstall continues regardless.
        }
    }

    /// <summary>
    /// Runs one integration step against the real HKCU (installed copies only: Velopack calls hooks only there) and logs
    /// what it did. The settings file is read, never written; a missing or invalid file means the defaults (no
    /// associations). Never throws: nothing can be reported from a hook, and the install or uninstall continues regardless.
    /// </summary>
    private static void RunIntegrationHook(string? installRoot, string hook, Func<ShellIntegration, FileAssociationSettings, ShellIntegrationResult> step)
    {
        try
        {
            AppPaths paths = AppPaths.FromEnvironment(null);
            using FolioLogging logging = FolioLogging.Create(paths);
            ILogger log = logging.LoggerFactory.CreateLogger("Folio.Integration");
            if (installRoot is null)
            {
                log.LogWarning("{Hook} hook: not running from an install layout; integration skipped", hook);
            }
            else
            {
                try
                {
                    FileAssociationSettings settings;
                    using (var store = new SettingsStore(paths))
                    {
                        settings = store.Current.FileAssociations;
                    }

                    var integration = new ShellIntegration(WindowsRegistryAccess.CurrentUser(), new WindowsShellChangeNotifier(), installRoot);
                    ShellIntegrationResult result = step(integration, settings);
                    log.LogInformation(
                        "{Hook} hook: associations changed {Changed} (markdown {Markdown}, html {Html}, exe {Exe}); PATH {Path} ({Folder})",
                        hook, result.AssociationsChanged, settings.Markdown, settings.Html, integration.ExePath, result.Path, integration.CommandFolder);
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "{Hook} hook: integration failed", hook);
                }
            }

            logging.FlushAsync().Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            // Logging itself failed; the hook still ends normally.
        }
    }
}

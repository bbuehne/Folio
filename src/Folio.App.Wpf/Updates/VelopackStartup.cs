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

    /// <summary>
    /// True when Velopack's <c>OnFirstRun</c> hook fired in this process: the start Setup makes right after installing
    /// (Velopack sets and clears <c>VELOPACK_FIRSTRUN</c> inside <c>Run()</c>). The primary shows the first-run notice and Getting Started then (ADR 0731 amendment).
    /// </summary>
    public static bool IsFirstRun { get; private set; }

    /// <summary>
    /// What toasts need from the install (folio-ltg.10, ADR 0844): whether Velopack's startup ran for an install layout, whether it
    /// is the portable zip (no Start menu shortcut), and the AppUserModelID. Velopack 1.2.161 puts the manifest's
    /// <c>shortcutAumid</c> (vpk writes <c>velopack.&lt;packId&gt;</c>, here <c>velopack.FolioApp</c>, unless <c>--aumid</c> is
    /// given) on the shortcuts it makes, and <c>VelopackApp.Run()</c> sets the same id for the process
    /// (<c>SetCurrentProcessExplicitAppUserModelID</c>); this reads it back from Velopack's locator, so the toast's id is always
    /// the shortcut's. Dev and test builds (Velopack never ran) report not installed.
    /// </summary>
    public static (bool Installed, bool Portable, string? AppUserModelId) ToastIdentity()
    {
        if (InstallRoot is null || !Velopack.Locators.VelopackLocator.IsCurrentSet)
        {
            return (false, false, null);
        }

        Velopack.Locators.IVelopackLocator locator = Velopack.Locators.VelopackLocator.Current;
        return (true, locator.IsPortable, locator.AppUserModelId);
    }

    /// <summary>Detects the install layout (sets <see cref="InstallRoot"/>) and says whether Velopack must run.</summary>
    public static bool ShouldRun(string[] args)
    {
        InstallRoot = InstallLayout.Detect(Environment.ProcessPath, File.Exists);
        return InstallLayout.ShouldRunVelopackStartup(args, InstallRoot);
    }

    /// <summary>
    /// Configures the builder: Folio's hooks and "never apply at startup". Hooks (no UI, Velopack's 30 s / 15 s limits):
    /// after install and after update (in the new version), the per-user integration as the settings say (ADR 0724, 0731:
    /// associations, "Open with Folio", and <c>folio</c> on PATH only when <c>shell.folioOnPath</c> is on, with the migration
    /// that keeps the PATH entry of an older install); before uninstall, the integration removed and the cache deleted.
    /// <c>OnFirstRun</c> (a normal start, not a hook: the app keeps running) only records the first run for the first-run notice (ADR 0731 amendment).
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
            .OnAfterInstallFastCallback(_ => RunIntegrationHook(root, "Install", ApplySettings))
            .OnAfterUpdateFastCallback(_ => RunIntegrationHook(root, "Update", ApplySettings))
            .OnBeforeUninstallFastCallback(_ => OnBeforeUninstall(root))
            .OnFirstRun(_ => IsFirstRun = true);
    }

    /// <summary>
    /// Velopack's before-uninstall hook (30 s limit, no UI, cannot cancel): deletes only the regenerable cache
    /// (ADR 0010). User data stays. Never throws.
    /// </summary>
    private static void OnBeforeUninstall(string? installRoot)
    {
        // First the registry (fast), then the cache (may retry for seconds while WebView2 processes exit).
        RunIntegrationHook(installRoot, "Uninstall", (integration, _, log, _) =>
        {
            ShellIntegrationResult result = integration.Uninstall();
            log.LogInformation("Uninstall hook: associations changed {Changed}; explorer preview removed {Preview}; PATH {Path} ({Folder})", result.AssociationsChanged, result.ExplorerPreview?.Changed, result.Path, LogPrivacy.OwnPath(integration.CommandFolder));
        });
        try
        {
            AppPaths paths = AppPaths.FromEnvironment(null);
            UninstallCleanupResult result = UninstallCleanup.DeleteCache(paths, installRoot, UninstallCleanup.DefaultBudget);
            // The Explorer preview handler's LocalLow folder (logs, WebView2 user data; folio-4x5.18). Its registration is gone
            // already, so no new handler starts; one Explorer still holds may keep files open for a few seconds.
            UninstallCleanupResult preview = UninstallCleanup.DeletePreviewHandlerData(paths, installRoot, UninstallCleanup.PreviewHandlerBudget);
            using FolioLogging logging = FolioLogging.Create(paths);
            ILogger log = logging.LoggerFactory.CreateLogger("Folio.Uninstall");
            if (result.Deleted)
            {
                log.LogInformation("Uninstall: cache folder {Path} deleted ({Attempts} attempts); user data kept", LogPrivacy.OwnPath(paths.CacheDirectory), result.Attempts);
            }
            else
            {
                log.LogWarning("Uninstall: cache folder {Path} not deleted after {Attempts} attempts: {Error}", LogPrivacy.OwnPath(paths.CacheDirectory), result.Attempts, result.Error);
            }

            if (preview.Deleted)
            {
                log.LogInformation("Uninstall: preview handler folder {Path} deleted ({Attempts} attempts)", LogPrivacy.OwnPath(paths.PreviewHandlerDirectory), preview.Attempts);
            }
            else
            {
                log.LogWarning("Uninstall: preview handler folder {Path} not deleted after {Attempts} attempts: {Error}", LogPrivacy.OwnPath(paths.PreviewHandlerDirectory), preview.Attempts, preview.Error);
            }

            logging.FlushAsync().Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            // Nothing can be reported from a hook; the uninstall continues regardless.
        }
    }

    /// <summary>
    /// The install and after-update step (ADR 0724, 0731): the PATH migration of an older install (the only write to
    /// settings.json a hook makes), then associations and PATH as the settings say. A missing or unusable settings file means
    /// the defaults (nothing registered, no PATH entry), except that an existing PATH entry is never removed for want of a key.
    /// </summary>
    private static void ApplySettings(ShellIntegration integration, AppPaths paths, ILogger log, string hook)
    {
        using var store = new SettingsStore(paths);
        ShellIntegrationRun run = integration.ApplySettings(store);
        log.LogInformation(
            "{Hook} hook: PATH setting migration: {Outcome} (folio on PATH {OnPath}; {Error}); associations changed {Changed} (markdown {Markdown}, html {Html}, folders {Folders}, exe {Exe}); PATH {Path} ({Folder}); explorer preview {Preview} (changed {PreviewChanged}, registered {Registered}, left to another handler {Blocked})",
            hook, run.Migration.Outcome, run.FolioOnPath, run.Migration.Error, run.Result.AssociationsChanged, run.Associations.Markdown, run.Associations.Html, run.Associations.Folders,
            LogPrivacy.OwnPath(integration.ExePath), run.Result.Path, LogPrivacy.OwnPath(integration.CommandFolder), run.ExplorerPreview, run.Result.ExplorerPreview?.Changed,
            string.Join(' ', run.Result.ExplorerPreview?.Registered ?? []), string.Join(' ', run.Result.ExplorerPreview?.Blocked ?? []));
    }

    /// <summary>
    /// Runs one integration step against the real HKCU (installed copies only: Velopack calls hooks only there), logging
    /// under <c>Folio.Integration</c> with the hook's name. Never throws: nothing can be reported from a hook, and the install
    /// or uninstall continues regardless.
    /// </summary>
    private static void RunIntegrationHook(string? installRoot, string hook, Action<ShellIntegration, AppPaths, ILogger, string> step)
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
                    var integration = new ShellIntegration(WindowsRegistryAccess.CurrentUser(), new WindowsShellChangeNotifier(), installRoot);
                    step(integration, paths, log, hook);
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

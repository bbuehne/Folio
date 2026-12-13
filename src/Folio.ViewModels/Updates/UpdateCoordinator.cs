using Folio.Core.Updates;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Updates;

/// <summary>
/// "Check for Updates" (ADR 0702, 0703). The user always decides: a check finds an update, the user picks "Restart and
/// Update", "Install When Folio Closes" or "Not Now", and only then is anything downloaded. Restarting goes through the
/// normal exit flow (<see cref="AppViewModel.ExitAsync"/>, ADR 0101): the session and every hot-exit buffer are written,
/// and any tab hot exit cannot protect is prompted for, before the updater is told to restart Folio. If the user cancels
/// that exit, Folio keeps running and the update is installed when it next closes, without a restart.
/// </summary>
public sealed class UpdateCoordinator
{
    /// <summary>Choice id: download, exit through the exit flow, apply and start Folio again.</summary>
    public const string ChoiceRestart = "restartAndUpdate";

    /// <summary>Choice id: download now, apply after Folio exits normally, no restart.</summary>
    public const string ChoiceOnClose = "installOnClose";

    /// <summary>Choice id: do nothing.</summary>
    public const string ChoiceLater = "notNow";

    /// <summary>Choice id: open the offered version's release notes in a read-only tab (ADR 0822); the offer is left for the next check.</summary>
    public const string ChoiceNotes = "releaseNotes";

    /// <summary>Choice id: open the offered version's GitHub release page in the browser, then ask again.</summary>
    public const string ChoicePage = "releasePage";

    /// <summary>Choice id of the single button of an information message.</summary>
    public const string ChoiceOk = "ok";

    private readonly AppViewModel _app;
    private readonly IUpdateService _service;
    private readonly ILogger _log;
    private bool _busy;

    public UpdateCoordinator(AppViewModel app, IUpdateService service, ILogger? log = null)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _log = log ?? NullLogger.Instance;
    }

    /// <summary>Raised when <see cref="IsBusy"/> changes (the command's enabled state follows it).</summary>
    public event EventHandler? BusyChanged;

    /// <summary>True while a check, download or restart is in progress; a second check is ignored meanwhile.</summary>
    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (_busy != value)
            {
                _busy = value;
                BusyChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>The downloaded update that will be installed when Folio closes, or null.</summary>
    public UpdateOffer? Pending { get; private set; }

    /// <summary>The service's availability (fixed for the process).</summary>
    public UpdateAvailability Availability => _service.Availability;

    /// <summary>
    /// Checks for an update. <paramref name="userInitiated"/> true (the command) reports every outcome, including "up to
    /// date", "not available in this copy" and errors; false (the opt-in startup check) stays silent unless an update is
    /// found. Never throws for network or feed problems.
    /// </summary>
    public async Task CheckAsync(bool userInitiated, CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await CheckCoreAsync(userInitiated, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CheckCoreAsync(bool userInitiated, CancellationToken cancellationToken)
    {
        UpdateAvailability availability = _service.Availability;
        if (availability != UpdateAvailability.Allowed)
        {
            // No network call in test, automation or dev runs (ADR 0702).
            _log.LogInformation("Update check skipped: {Availability}", availability);
            if (userInitiated)
            {
                await _app.Dialogs.ShowErrorAsync("Updates are not available", UpdatePolicy.Explain(availability)!).ConfigureAwait(true);
            }

            return;
        }

        if (Pending is { } pending)
        {
            if (!userInitiated)
            {
                return;
            }

            string? answer = await _app.Dialogs.PickChoiceAsync(new ChoiceRequest(
                "Update ready",
                $"Folio {pending.Version} is downloaded and will be installed when Folio closes.",
                [new ChoiceOption(ChoiceRestart, "Restart and Update"), new ChoiceOption(ChoiceOk, "OK")])).ConfigureAwait(true);
            if (answer == ChoiceRestart)
            {
                await RestartAsync(pending, cancellationToken).ConfigureAwait(true);
            }

            return;
        }

        UpdateOffer? offer;
        try
        {
            offer = await _service.CheckAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Update check failed");
            if (userInitiated)
            {
                await _app.Dialogs.ShowErrorAsync("Could not check for updates", ex.Message).ConfigureAwait(true);
            }

            return;
        }

        if (offer is null)
        {
            _log.LogInformation("Update check: {Version} is current", _service.CurrentVersion);
            if (userInitiated)
            {
                await _app.Dialogs.PickChoiceAsync(new ChoiceRequest(
                    "Check for Updates", $"Folio {_service.CurrentVersion} is up to date.", [new ChoiceOption(ChoiceOk, "OK")])).ConfigureAwait(true);
            }

            return;
        }

        _log.LogInformation("Update available: {Version} (running {Current})", offer.Version, _service.CurrentVersion);
        string? choice = await AskAboutOfferAsync(offer).ConfigureAwait(true);
        if (choice is not (ChoiceRestart or ChoiceOnClose))
        {
            _log.LogInformation("Update {Version} declined for now", offer.Version);
            return;
        }

        try
        {
            await _service.DownloadAsync(offer, null, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Downloading update {Version} failed", offer.Version);
            await _app.Dialogs.ShowErrorAsync("The update could not be downloaded", ex.Message).ConfigureAwait(true);
            return;
        }

        if (choice == ChoiceOnClose)
        {
            _service.ApplyAfterExit(offer, restart: false);
            Pending = offer;
            _log.LogInformation("Update {Version} downloaded; it is installed when Folio closes", offer.Version);
            return;
        }

        await RestartAsync(offer, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// The "Update available" question. "Release Page" opens the release in the browser and asks again; "Release Notes" opens
    /// the notes in a read-only tab and ends the question (a modal prompt would hide the tab), so the user decides at the next
    /// check, which the tab's first line says. Both only appear when there is something to show.
    /// </summary>
    private async Task<string?> AskAboutOfferAsync(UpdateOffer offer)
    {
        ReleaseNotesViewer? viewer = _app.ReleaseNotes;
        IExternalLauncher? launcher = _app.ExternalLauncher;
        Uri? page = viewer?.PageUrl(offer.Version);
        bool canShowNotes = viewer is not null && offer.Notes.Count > 0;
        bool canShowPage = page is not null && launcher is not null;
        while (true)
        {
            List<ChoiceOption> options =
            [
                new ChoiceOption(ChoiceRestart, "Restart and Update"),
                new ChoiceOption(ChoiceOnClose, "Install When Folio Closes"),
            ];
            if (canShowNotes)
            {
                options.Add(new ChoiceOption(ChoiceNotes, "Release Notes"));
            }

            if (canShowPage)
            {
                options.Add(new ChoiceOption(ChoicePage, "Release Page"));
            }

            options.Add(new ChoiceOption(ChoiceLater, "Not Now"));
            string message =
                $"Folio {offer.Version} is available{SizeText(offer.SizeBytes)}. You have {_service.CurrentVersion}." + Environment.NewLine + Environment.NewLine +
                "Restart and Update closes Folio the same way Exit does: your open files and unsaved changes are kept for the next start " +
                "(or you are asked about the ones that cannot be kept), then Folio is updated and started again.";
            if (page is not null)
            {
                message += Environment.NewLine + Environment.NewLine + "Release page: " + page.AbsoluteUri;
            }

            string? choice = await _app.Dialogs.PickChoiceAsync(new ChoiceRequest("Update available", message, options)).ConfigureAwait(true);
            switch (choice)
            {
                case ChoicePage when canShowPage:
                    if (!launcher!.TryOpen(page!))
                    {
                        _log.LogWarning("The release page {Page} could not be opened", page);
                    }

                    continue;
                case ChoiceNotes when canShowNotes:
                    if (await viewer!.ShowOfferAsync(offer).ConfigureAwait(true))
                    {
                        _log.LogInformation("Release notes of {Version} opened; the update is left for the next check", offer.Version);
                        return ChoiceNotes;
                    }

                    await _app.Dialogs.ShowErrorAsync("Release notes unavailable", "The release notes could not be opened. The release page has them: " + page!.AbsoluteUri).ConfigureAwait(true);
                    continue;
                default:
                    return choice;
            }
        }
    }

    /// <summary>
    /// The only path to a restart. The update is first scheduled without a restart, so whatever happens next it is at most
    /// installed when this process ends normally; the restart flag is set only after the exit flow reported success
    /// (session and hot-exit buffers written, unprotected tabs saved or discarded by the user, every window closed).
    /// </summary>
    private async Task RestartAsync(UpdateOffer offer, CancellationToken cancellationToken)
    {
        _service.ApplyAfterExit(offer, restart: false);
        Pending = offer;
        // The restart flag is set inside the exit flow, once it is certain and before the first window closes: closing the
        // last window shuts the shell down, and the process can apply the update before ExitAsync's continuation would run.
        // Setting it after the await (as before) meant the updater always got restart=false (folio-uls).
        bool exited = await _app.ExitAsync(cancellationToken, onConfirmed: () =>
        {
            _service.ApplyAfterExit(offer, restart: true);
            _log.LogInformation("Exit flow confirmed; update {Version} is applied and Folio restarted after this process exits", offer.Version);
        }).ConfigureAwait(true);
        if (!exited)
        {
            _log.LogInformation("Restart for update {Version} cancelled at the exit prompt; it is installed when Folio closes", offer.Version);
        }
    }

    private static string SizeText(long bytes) =>
        bytes > 0 ? $" ({bytes / (1024.0 * 1024.0):0.#} MB)" : string.Empty;
}

using System.Globalization;
using Folio.Core.Updates;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Updates;

/// <summary>
/// A simulated updater for UI tests and screenshots of the update flow (folio-4x5.7, ADR 0826). Used instead of
/// <see cref="VelopackUpdateService"/> only when <see cref="OfferVariable"/> is set <b>and</b> the data directory is
/// overridden, like every other <c>FOLIO_TEST_*</c> hook, so a normal Folio never has it. It never contacts the network, never
/// writes a file and never starts an updater: the check offers the version named by the variable, the "download" reports
/// progress on a thread-pool timer and observes cancellation, and scheduling only logs.
/// </summary>
internal sealed class TestUpdateService : IUpdateService
{
    /// <summary>See <see cref="SimulatedUpdate.OfferVariable"/>.</summary>
    public const string OfferVariable = SimulatedUpdate.OfferVariable;

    /// <summary>See <see cref="SimulatedUpdate.HoldAtVariable"/>.</summary>
    public const string HoldAtVariable = SimulatedUpdate.HoldAtVariable;

    /// <summary>See <see cref="SimulatedUpdate.FailVariable"/>.</summary>
    public const string FailVariable = SimulatedUpdate.FailVariable;

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(40);
    private readonly string _version;
    private readonly int? _holdAt;
    private readonly bool _fail;
    private readonly ILogger _log;

    private TestUpdateService(string version, int? holdAt, bool fail, string runningVersion, ILogger log)
    {
        _version = version;
        _holdAt = holdAt;
        _fail = fail;
        _log = log;
        CurrentVersion = runningVersion;
    }

    /// <summary>The simulated updater when the hook is set and allowed, else null.</summary>
    public static TestUpdateService? FromEnvironment(bool dataDirectoryOverridden, Func<string, string?> variable, string runningVersion, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(variable);
        if (!dataDirectoryOverridden || variable(OfferVariable) is not { Length: > 0 } version)
        {
            return null;
        }

        int? holdAt = int.TryParse(variable(HoldAtVariable), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hold) ? Math.Clamp(hold, 0, 100) : null;
        bool fail = variable(FailVariable) == "1";
        log.LogWarning("Simulated updater ({Variable}={Version}, hold at {HoldAt}, fail {Fail}); no network, nothing is installed", OfferVariable, version, holdAt, fail);
        return new TestUpdateService(version, holdAt, fail, runningVersion, log);
    }

    public UpdateAvailability Availability => UpdateAvailability.Allowed;

    public string CurrentVersion { get; }

    public Task<UpdateOffer?> CheckAsync(CancellationToken cancellationToken) =>
        Task.FromResult<UpdateOffer?>(new UpdateOffer(_version, 74L * 1024 * 1024, new object()));

    public async Task DownloadAsync(UpdateOffer offer, Action<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        int stop = _holdAt ?? (_fail ? 50 : 100);
        for (int percent = 0; percent <= stop; percent++)
        {
            progress?.Invoke(percent);
            if (percent < stop)
            {
                await Task.Delay(Step, cancellationToken).ConfigureAwait(false);
            }
        }

        if (_fail)
        {
            throw new System.IO.IOException("Simulated download failure (" + FailVariable + "=1).");
        }

        if (_holdAt is not null)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }
    }

    public void ApplyAfterExit(UpdateOffer offer, bool restart) =>
        _log.LogInformation("Simulated updater: {Version} would be applied after exit (restart {Restart}); nothing is done", offer.Version, restart);
}

namespace Folio.Core.Updates;

/// <summary>
/// The test hook that replaces the real updater with a simulated one (folio-4x5.7, ADR 0826). Honoured by the shell only with
/// an overridden data directory, like every <c>FOLIO_TEST_*</c> hook; the UI tests and Folio.Snap set these variables.
/// </summary>
public static class SimulatedUpdate
{
    /// <summary>The version the simulated feed offers, for example <c>9.9.9</c>.</summary>
    public const string OfferVariable = "FOLIO_TEST_UPDATE_OFFER";

    /// <summary>Optional: the percent (0 to 100) at which the simulated download stops and waits until it is cancelled.</summary>
    public const string HoldAtVariable = "FOLIO_TEST_UPDATE_HOLD_AT";

    /// <summary>Optional: <c>1</c> makes the simulated download fail (at the hold point, or at 50%).</summary>
    public const string FailVariable = "FOLIO_TEST_UPDATE_FAIL";
}

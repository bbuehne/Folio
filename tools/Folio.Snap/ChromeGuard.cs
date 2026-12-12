using Folio.Core.Ipc;

namespace Folio.Snap;

/// <summary>
/// Takes a capture, rejects it when it has no WPF chrome, retries once, and fails after a second blank one (folio-b21). The
/// capture, the inspection and the file handling are passed in so the rule can be tested without a Folio process.
/// </summary>
internal static class ChromeGuard
{
    /// <param name="label">Names the shot and theme in messages.</param>
    /// <param name="capture">Takes one capture (a PNG on disk).</param>
    /// <param name="inspect">Judges a capture.</param>
    /// <param name="reject">Moves a rejected capture out of the way (nothing may be saved from it) and returns where it is now;
    /// the second argument is the attempt number, 1 or 2.</param>
    /// <param name="beforeRetry">Runs once between the two attempts (the caller waits for the shell to finish drawing).</param>
    /// <param name="log">Progress lines.</param>
    /// <param name="what">Names what a blank capture lacks, for messages: the main window's WPF chrome, or (owned windows and dialogs) content.</param>
    /// <exception cref="SnapException">Both captures had no chrome.</exception>
    public static async Task<AutomationCaptured> TakeAsync(
        string label,
        Func<Task<AutomationCaptured>> capture,
        Func<AutomationCaptured, ChromeVerdict> inspect,
        Func<AutomationCaptured, int, string> reject,
        Func<Task> beforeRetry,
        Action<string> log,
        string what = "WPF chrome")
    {
        string? firstRejected = null;
        for (int attempt = 1; ; attempt++)
        {
            AutomationCaptured captured = await capture().ConfigureAwait(false);
            ChromeVerdict verdict = inspect(captured);
            if (!verdict.IsBlank)
            {
                if (firstRejected is not null)
                {
                    log($"Folio.Snap: {label}: the retry captured the chrome; the blank first capture is kept at {firstRejected}");
                }

                return captured;
            }

            string kept = reject(captured, attempt);
            log($"Folio.Snap: {label}: capture {attempt} has no {what} ({verdict.Description}); kept at {kept}");
            if (attempt >= 2)
            {
                throw new SnapException(
                    $"{label}: both captures show no {what} (blank or uniform image; see folio-b21, folio-77u): {verdict.Description}. " +
                    $"Nothing was saved. The rejected images are {firstRejected} and {kept}. " +
                    "Check that the monitor Folio was placed on (FOLIO_TEST_MONITOR) is on and not asleep, then run again.");
            }

            firstRejected = kept;
            await beforeRetry().ConfigureAwait(false);
        }
    }
}

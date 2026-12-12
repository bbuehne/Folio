namespace Folio.Core.Clipboard;

/// <summary>
/// One try at the clipboard (folio-9om, ADR 0812): an HRESULT and, when it succeeded, the value read (null meaning "the
/// clipboard holds nothing of that kind", which is a success).
/// </summary>
/// <typeparam name="T">What is read.</typeparam>
/// <param name="HResult">S_OK (or any success code) when the clipboard was read; the failure code otherwise.</param>
/// <param name="Value">What was read; always default for a failure.</param>
public readonly record struct ClipboardAttempt<T>(int HResult, T? Value)
{
    /// <summary>The clipboard was read; <paramref name="value"/> may be null (nothing of that kind on it).</summary>
    public static ClipboardAttempt<T> Success(T? value) => new(0, value);

    /// <summary>The clipboard could not be read.</summary>
    public static ClipboardAttempt<T> Failure(int hresult) =>
        hresult < 0 ? new(hresult, default) : throw new ArgumentOutOfRangeException(nameof(hresult), hresult, "A failure needs a failure HRESULT.");

    /// <summary>True when the attempt read the clipboard.</summary>
    public bool Succeeded => HResult >= 0;
}

/// <summary>How a clipboard read under <see cref="ClipboardRetry"/> ended.</summary>
public enum ClipboardReadStatus
{
    /// <summary>The clipboard was read (the value may still be null: nothing of that kind on it).</summary>
    Read = 0,

    /// <summary>Another program kept the clipboard open for the whole budget.</summary>
    Busy,

    /// <summary>A failure that waiting does not cure; it was not retried.</summary>
    Failed,
}

/// <summary>The outcome of <see cref="ClipboardRetry.RunAsync{T}"/>.</summary>
/// <typeparam name="T">What is read.</typeparam>
/// <param name="Status">How it ended.</param>
/// <param name="Value">What was read; default unless <see cref="ClipboardReadStatus.Read"/>.</param>
/// <param name="HResult">The last attempt's HRESULT (0 when read).</param>
/// <param name="Attempts">How many attempts were made.</param>
/// <param name="Elapsed">Time from the first attempt to the end, on the policy's clock.</param>
public sealed record ClipboardReadResult<T>(ClipboardReadStatus Status, T? Value, int HResult, int Attempts, TimeSpan Elapsed);

/// <summary>The retry budget of <see cref="ClipboardRetry"/>.</summary>
/// <param name="Budget">Total time after the first attempt during which a busy clipboard is tried again.</param>
/// <param name="FirstDelay">The wait after the first busy attempt; it doubles after each further one.</param>
/// <param name="MaxDelay">The longest single wait.</param>
public sealed record ClipboardRetryOptions(TimeSpan Budget, TimeSpan FirstDelay, TimeSpan MaxDelay)
{
    /// <summary>
    /// 400 ms in all, waits of 10, 20, 40, 80, 100, 100... ms (about eight attempts): longer than Windows clipboard history
    /// keeps the clipboard open after a change (tens of milliseconds) and short enough that a paste that fails says so at once.
    /// The waits are asynchronous, so the UI thread is not frozen by them.
    /// </summary>
    public static ClipboardRetryOptions Default { get; } = new(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(100));
}

/// <summary>
/// Bounded retry for reading the Windows clipboard (folio-9om, ADR 0812). Another program, most often the Windows clipboard
/// history service right after every change, can hold the clipboard open for a moment; <c>OpenClipboard</c> then fails with
/// ERROR_ACCESS_DENIED (OLE reports CLIPBRD_E_CANT_OPEN). Those two codes are tried again with growing waits until the budget
/// is spent; any other failure is returned at once. Pure: the attempt, the clock and the wait are injected.
/// </summary>
public static class ClipboardRetry
{
    /// <summary>CLIPBRD_E_CANT_OPEN: OLE could not open the clipboard.</summary>
    public const int ClipboardCantOpen = unchecked((int)0x800401D0);

    /// <summary>HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED): what <c>OpenClipboard</c> sets when another window has it open.</summary>
    public const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>True for the failures that mean "another program has the clipboard open right now".</summary>
    public static bool IsTransient(int hresult) => hresult is ClipboardCantOpen or AccessDenied;

    /// <summary>
    /// Runs <paramref name="attempt"/> until it succeeds, fails with a non-transient code, or the budget is spent. The last
    /// wait is cut so that the final attempt happens no later than the budget; a busy result is returned after it.
    /// Exceptions thrown by <paramref name="attempt"/> are not caught.
    /// </summary>
    /// <param name="attempt">One try at the clipboard. Called on the caller's context.</param>
    /// <param name="options">The budget; <see cref="ClipboardRetryOptions.Default"/> when null.</param>
    /// <param name="time">The clock; <see cref="TimeProvider.System"/> when null.</param>
    /// <param name="delay">The wait between attempts; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> when null.</param>
    /// <param name="cancellationToken">Stops waiting; throws <see cref="OperationCanceledException"/>.</param>
    public static async Task<ClipboardReadResult<T>> RunAsync<T>(
        Func<ClipboardAttempt<T>> attempt,
        ClipboardRetryOptions? options = null,
        TimeProvider? time = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        options ??= ClipboardRetryOptions.Default;
        time ??= TimeProvider.System;
        delay ??= Task.Delay;
        if (options.Budget < TimeSpan.Zero || options.FirstDelay <= TimeSpan.Zero || options.MaxDelay < options.FirstDelay)
        {
            throw new ArgumentException("The budget must not be negative and the delays must be positive, the first no longer than the longest.", nameof(options));
        }

        long start = time.GetTimestamp();
        TimeSpan wait = options.FirstDelay;
        for (int attempts = 1; ; attempts++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ClipboardAttempt<T> result = attempt();
            if (result.Succeeded)
            {
                return new ClipboardReadResult<T>(ClipboardReadStatus.Read, result.Value, 0, attempts, time.GetElapsedTime(start));
            }

            if (!IsTransient(result.HResult))
            {
                return new ClipboardReadResult<T>(ClipboardReadStatus.Failed, default, result.HResult, attempts, time.GetElapsedTime(start));
            }

            TimeSpan remaining = options.Budget - time.GetElapsedTime(start);
            if (remaining <= TimeSpan.Zero)
            {
                return new ClipboardReadResult<T>(ClipboardReadStatus.Busy, default, result.HResult, attempts, time.GetElapsedTime(start));
            }

            await delay(wait < remaining ? wait : remaining, cancellationToken).ConfigureAwait(true);
            wait = wait * 2 < options.MaxDelay ? wait * 2 : options.MaxDelay;
        }
    }
}

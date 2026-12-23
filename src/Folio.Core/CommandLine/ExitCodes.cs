namespace Folio.Core.CommandLine;

/// <summary>
/// Process exit codes of a Folio launch (SPEC 5.9, ADR 0040). They are part of the CLI contract:
/// scripts and <c>git</c> (which treats any non-zero editor exit as "abort") depend on them.
/// </summary>
public static class ExitCodes
{
    /// <summary>The launch did what was asked: the request was acknowledged, or with
    /// <c>--wait</c> the primary reported that the opened documents were closed.</summary>
    public const int Success = 0;

    /// <summary>Unexpected internal failure (an unhandled exception). Not returned by Core code on purpose.</summary>
    public const int InternalError = 1;

    /// <summary>The command line was invalid (unknown option, missing or bad value).</summary>
    public const int UsageError = 2;

    /// <summary>No primary instance could be reached or created before the deadline, or the
    /// connection was lost (or the primary reported it is shutting down) before the primary
    /// acknowledged the request. Nothing was opened; launching again starts a new primary.</summary>
    public const int InstanceUnavailable = 3;

    /// <summary>The primary answered with an error: unsupported protocol version, an invalid
    /// request, or the shell failed to accept it.</summary>
    public const int RequestRejected = 4;

    /// <summary><c>--wait</c> only: the request was acknowledged but the primary exited, crashed or
    /// shut down before reporting that the documents were closed. The client never hangs on a dead
    /// primary; it returns this code instead.</summary>
    public const int WaitAborted = 5;

    /// <summary><c>--wait</c> only: the waiting launch was told to stop waiting (Ctrl+C or Ctrl+Break in its console,
    /// ADR 0150). The documents stay open in Folio; only the wait ends, and the caller (git) sees a failure.</summary>
    public const int WaitCancelled = 6;

    /// <summary><c>--ask-open</c> only: Folio does not take the request now (too soon after another one, a question is open, or the
    /// quiet time after a No; ADR 0881).</summary>
    public const int Busy = 7;
}

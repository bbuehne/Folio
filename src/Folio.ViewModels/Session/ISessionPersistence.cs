using Folio.Core.Session;

namespace Folio.ViewModels.Session;

/// <summary>
/// What <see cref="SessionCoordinator"/> needs from the session store (ADR 0080, 0100). Production code uses
/// <see cref="SessionStorePersistence"/> over Core's <see cref="SessionStore"/>; tests use a fake that records the
/// snapshots it receives.
/// </summary>
public interface ISessionPersistence
{
    /// <summary>The <c>hotExit</c> setting as the store currently applies it.</summary>
    bool HotExitEnabled { get; }

    /// <summary>Records the current state and schedules a background write. Never blocks on disk.</summary>
    void Update(SessionSnapshot snapshot);

    /// <summary>Writes <paramref name="finalSnapshot"/> as the session to restore next time and stops accepting updates.</summary>
    Task<SessionFlushResult> ExitAsync(SessionSnapshot finalSnapshot, CancellationToken cancellationToken);

    /// <summary>
    /// Writes <paramref name="snapshot"/> now and blocks for at most <paramref name="timeout"/>: Windows is ending the session and
    /// the process may be gone right after (ADR 0856). Keeps accepting updates. Null when it was not written in time or failed.
    /// </summary>
    SessionFlushResult? WriteNow(SessionSnapshot snapshot, TimeSpan timeout);

    /// <summary>The restored tabs now exist in memory; buffers the next session does not reference may be deleted.</summary>
    void CompleteRestore();

    /// <summary>
    /// Accepts updates again after <see cref="ExitAsync"/> (the user cancelled the exit prompt, or the final session
    /// must be rewritten after the prompt). Does nothing when <see cref="ExitAsync"/> has not run.
    /// </summary>
    void Resume();
}

using Folio.Core.Recent;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Removes recent-list entries whose file or folder is gone (ADR 0182). It runs on the thread pool, started after the
/// first window had its chance to paint, so a dead network share can never delay startup: the existence checks have a
/// timeout each and an unknown answer keeps the entry (<see cref="RecentStore.PruneAsync"/>).
/// </summary>
internal static class RecentPruner
{
    /// <summary>
    /// Starts pruning on the thread pool and returns its task. The task never faults: cancellation, a disposed store
    /// (shutdown) and unexpected errors end it with 0 removed (the last is logged). Result: entries removed.
    /// </summary>
    public static Task<int> StartAsync(RecentStore store, ILogger log, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                try
                {
                    int removed = await store.PruneAsync(cancellationToken).ConfigureAwait(false);
                    log.LogInformation("Recent list pruned: {Removed} missing entries removed", removed);
                    return removed;
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                {
                    return 0;
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "Pruning the recent list failed; it is left as it was");
                    return 0;
                }
            },
            CancellationToken.None);
}

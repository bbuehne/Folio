namespace Folio.App.Wpf;

/// <summary>
/// The UI thread runs at <see cref="ThreadPriority.AboveNormal"/> (ADR 0135, folio-6oh). On a machine with few cores,
/// a WebView2 page load readies a dozen or more renderer threads at normal priority; a normal-priority UI thread of a
/// window that is not in the foreground (no foreground boost) then waits its turn behind all of them, measured at
/// 340 ms in the Ready state on 2 cores. WebView2's own browser threads already run above normal (seen at priority
/// 11-12 in the stall samples). The UI thread mostly waits for messages, so it takes little CPU from them.
/// </summary>
internal static class UiThreadPriority
{
    /// <summary>The priority the UI thread gets.</summary>
    public const ThreadPriority Priority = ThreadPriority.AboveNormal;

    /// <summary>Raises the calling thread (the UI thread, before its dispatcher runs) to <see cref="Priority"/>.</summary>
    public static void ApplyToCurrentThread() => Thread.CurrentThread.Priority = Priority;
}

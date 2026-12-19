using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The isolated HTML view's side of printing a scripted page as shown (folio-o6j, ADR 0849), implemented by the WPF view. The host
/// reads a fixed probe in an isolated world and sets the emulated colour scheme; nothing is passed into the page and the page gets
/// no channel to the host.
/// </summary>
public interface IHtmlViewPrinting
{
    /// <summary>The view, for the shell's printer.</summary>
    IPrintablePage Page { get; }

    /// <summary>True while the view has a page and is on screen (timers and animation frames run). Any thread.</summary>
    bool IsShowingPage { get; }

    /// <summary>The newest revision whose load completed. Any thread.</summary>
    long LoadedRevision { get; }

    /// <summary>The view's requests the host is still answering (folder files, remote fetches). Any thread.</summary>
    int RequestsInFlight { get; }

    /// <summary>
    /// The JSON of <see cref="UserContentScripts.ReadPrintReadiness"/>'s answer, untrusted; null when there is no page or a load is
    /// on its way. Any thread.
    /// </summary>
    Task<string?> ReadPrintReadinessJsonAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Lays the page out with <c>prefers-color-scheme: light</c> (<paramref name="light"/> true) or removes that again (false).
    /// True when the view did it. Any thread.
    /// </summary>
    Task<bool> SetPrintColorSchemeAsync(bool light, CancellationToken cancellationToken);
}

/// <summary>The result of <see cref="HtmlPreviewSession.PrepareLivePrintAsync"/>.</summary>
/// <param name="Page">The view to print, or null when it cannot be printed (see <see cref="Reason"/>).</param>
/// <param name="StillChanging">The page had not settled at the cap: it is printed as it is, and a PDF says so.</param>
/// <param name="Reason">Why the view is not printed, completing "the rendered view was not used because ..."; null when it is.</param>
/// <param name="Release">Undoes what the preparation set on the view (the colour scheme). Call once after printing; never throws.</param>
public sealed record LivePrint(IPrintablePage? Page, bool StillChanging, string? Reason, Func<Task> Release);

/// <summary>Printing the page as the view shows it (folio-o6j, ADR 0849).</summary>
public sealed partial class HtmlPreviewSession
{
    /// <summary>How long one probe may take before it counts as no answer (a page in a busy loop answers nothing).</summary>
    public static readonly TimeSpan PrintProbeTimeout = TimeSpan.FromSeconds(2);

    private static readonly Func<Task> NothingToRelease = static () => Task.CompletedTask;

    private IHtmlViewPrinting? _printing;

    /// <summary>The view that prints itself, or null to detach (UI thread).</summary>
    public void AttachPrintView(IHtmlViewPrinting? view) => _printing = view;

    /// <summary>
    /// Gets the view ready to be printed as shown (UI thread): the view must be on screen in Split or Rendered and show the
    /// current text (unsaved typing still inside the edit delay is loaded now). With <paramref name="preferLight"/> the view is laid
    /// out light first. Then it waits until the page settles (<see cref="PrintSettle"/>), at most <see cref="PrintSettle.Limit"/>.
    /// Returns the view to print, or why not (nothing is left set on the view then). Never throws except for cancellation.
    /// </summary>
    public async Task<LivePrint> PrepareLivePrintAsync(bool preferLight, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Unavailable("is closed");
        }

        if (_tab.ViewMode == TabViewMode.Raw)
        {
            return Unavailable("is not shown (the tab shows the Raw view)");
        }

        if (_printing is not { } view || !view.IsShowingPage)
        {
            return Unavailable("is not shown");
        }

        if (State.DocumentUri is null)
        {
            return Unavailable("has nothing to show");
        }

        bool stale;
        lock (_contentGate)
        {
            stale = !string.Equals(_served.Text, _tab.Document.Text, StringComparison.Ordinal);
        }

        if (stale)
        {
            // Typing inside the edit delay: load it now rather than print an older text.
            _editTimer?.Dispose();
            _editTimer = null;
            Recompute(reload: false, why: "print");
        }

        if (State.LiveReloadPaused)
        {
            return Unavailable("shows an earlier text (live reload is paused above the preview size limit)");
        }

        bool emulated = preferLight && await SetSchemeAsync(view, light: true, cancellationToken).ConfigureAwait(true);
        Func<Task> release = emulated ? () => SetSchemeAsync(view, light: false, CancellationToken.None) : NothingToRelease;
        try
        {
            TimeProvider clock = _options.TimeProvider;
            var settle = new PrintSettle(clock.GetUtcNow());
            bool answered = false;
            while (true)
            {
                bool loaded = !_disposed && view.IsShowingPage && view.LoadedRevision >= State.Revision;
                PrintReadiness? readiness = loaded ? await ProbeAsync(view, cancellationToken).ConfigureAwait(true) : null;
                answered |= readiness is not null;
                switch (settle.Observe(clock.GetUtcNow(), loaded, readiness, view.RequestsInFlight))
                {
                    case PrintSettleState.Settled:
                        _log.LogInformation("HTML view of {Title}: printed as shown (settled)", _tab.Title);
                        return new LivePrint(view.Page, false, null, release);
                    case PrintSettleState.StillChanging when answered:
                        _log.LogInformation("HTML view of {Title}: printed as shown, still changing after {Limit}", _tab.Title, PrintSettle.Limit);
                        return new LivePrint(view.Page, true, null, release);
                    case PrintSettleState.StillChanging:
                        await release().ConfigureAwait(true);
                        return Unavailable("did not answer (the page may be busy)");
                    case PrintSettleState.NotLoaded:
                        await release().ConfigureAwait(true);
                        return Unavailable($"did not finish loading the current text within {PrintSettle.Limit.TotalSeconds:0} seconds");
                }

                await _options.PrintDelay(PrintSettle.SampleInterval, cancellationToken).ConfigureAwait(true);
            }
        }
        catch
        {
            await release().ConfigureAwait(true);
            throw;
        }
    }

    private LivePrint Unavailable(string reason)
    {
        _log.LogInformation("HTML view of {Title}: not printed as shown: the view {Reason}", _tab.Title, reason);
        return new LivePrint(null, false, reason, NothingToRelease);
    }

    private async Task<PrintReadiness?> ProbeAsync(IHtmlViewPrinting view, CancellationToken cancellationToken)
    {
        try
        {
            string? json = await view.ReadPrintReadinessJsonAsync(cancellationToken).WaitAsync(PrintProbeTimeout, cancellationToken).ConfigureAwait(true);
            return PrintReadiness.Parse(json);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    private async Task<bool> SetSchemeAsync(IHtmlViewPrinting view, bool light, CancellationToken cancellationToken)
    {
        try
        {
            return await view.SetPrintColorSchemeAsync(light, cancellationToken).WaitAsync(PrintProbeTimeout, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("HTML view of {Title}: the colour scheme for printing was not {Action} in time", _tab.Title, light ? "set" : "removed");
            return false;
        }
        catch (OperationCanceledException) when (!light)
        {
            return false;
        }
    }
}

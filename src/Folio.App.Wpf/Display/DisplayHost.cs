using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Automation;
using Folio.App.Wpf.Services;
using Folio.Core.Documents;
using Folio.Core.Ipc;
using Folio.ViewModels;
using Folio.ViewModels.Documents;
using Microsoft.Extensions.Logging;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.App.Wpf.Display;

/// <summary>
/// The shell's <see cref="IDisplayHandler"/> (folio-8mi, ADR 0711 to 0714): what <c>folio mcp</c> asks the running Folio to
/// show. It exists before the single-instance election (the pipe server needs its <see cref="Endpoint"/>); commands wait
/// until <see cref="Attach"/> hands it the shell's objects, then run on the UI thread.
/// <para>Display only: nothing here edits, saves or discards a document. A file is probed (read only) before it is
/// opened, so a file Folio would refuse never brings up a modal error dialog. No window is activated (ADR 0714): a new
/// window is shown without activation, a minimized one is restored without it, and while a command works in a window
/// that is not the foreground window it carries WS_EX_NOACTIVATE (<see cref="ShellActivation.Quiet"/>).</para>
/// </summary>
internal sealed class DisplayHost : IDisplayHandler
{
    private readonly ILogger _log;
    private readonly TaskCompletionSource<Shell> _shell = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DisplayHost(ILogger log)
    {
        _log = log;
        Endpoint = new DisplayEndpoint(this);
    }

    /// <summary>Pass as <see cref="InstanceServerOptions.Display"/>.</summary>
    public DisplayEndpoint Endpoint { get; }

    /// <summary>The per-session answers for <c>displayScreenshot</c> (ADR 0715 amendment); the shell asks the person through
    /// <see cref="AppViewModel.AttachScreenshotConsent"/>. In memory only: a restarted Folio asks every session again.</summary>
    public ScreenshotConsent Consent { get; } = new();

    /// <summary>
    /// Called once by the shell on the UI thread when its objects exist. Commands wait for <paramref name="ready"/> (the
    /// previous session restored, PrimaryShell): a command that ran during restore could open its file in a window of its
    /// own and then meet the restored tab of the same file, whose window the open path would activate (folio-cat).
    /// </summary>
    public void Attach(AppViewModel app, WindowManager windows, Dispatcher dispatcher, Task? ready = null) =>
        _shell.TrySetResult(new Shell(app, windows, dispatcher, ready ?? Task.CompletedTask));

    public async Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        string path = command.Path;
        FormatInfo format = await ProbeAsync(path, cancellationToken).ConfigureAwait(false);
        ViewMode? mode = command.ViewMode is { } requested ? ToViewMode(requested) : null;
        if (mode is { } wanted && !format.AvailableViewModes.Contains(wanted))
        {
            throw new DisplayException(
                DisplayProtocol.ErrorCodes.Unsupported,
                $"The {DisplayWire.ToWire(command.ViewMode!.Value)} view is not available for {format.DisplayName} files. Available: {Names(format.AvailableViewModes)}.");
        }

        return await OnUiThreadAsync(
            async shell =>
            {
                bool alreadyOpen = true;
                (WindowViewModel Window, DocumentTabViewModel Tab)? found = Find(shell.App, path);
                WindowViewModel target = found?.Window ?? shell.App.MostRecentWindow ?? shell.Windows.NewWindowQuietly(shell.App);
                MainWindow view = shell.Windows.FindView(target) ?? throw new DisplayException("The window has no view.");
                using IDisposable quiet = ShellActivation.Quiet(view);
                ShellActivation.RestoreWithoutActivation(view);

                DocumentTabViewModel tab;
                if (found is { } existing)
                {
                    tab = existing.Tab;
                    target.ActiveTab = tab;
                }
                else
                {
                    alreadyOpen = false;
                    // bringForward: false. If another request opens the same file while this one loads (a second launch, the
                    // person's Open dialog), the tab is selected where it is and no window is activated (folio-cat).
                    OpenDocumentResult result = await target.OpenDocumentAsync(path, bringForward: false, cancellationToken).ConfigureAwait(true);
                    if (result.Tab is null)
                    {
                        // The file changed between the probe and the load; the shell has already said why in its own way.
                        throw new DisplayException(DisplayProtocol.ErrorCodes.Unsupported, $"Folio could not open '{path}' ({result.Status}).");
                    }

                    tab = result.Tab;
                    alreadyOpen = result.Status == OpenStatus.Activated;
                    if (Find(shell.App, path) is { } placed && placed.Window != target)
                    {
                        // Another request opened it first, in another window: work there.
                        target = placed.Window;
                        view = shell.Windows.FindView(target) ?? view;
                    }
                }

                if (mode is { } newMode && tab.AvailableViewModes.Contains(newMode))
                {
                    tab.ViewMode = newMode;
                }

                if (command.Line is { } line)
                {
                    if (mode is null)
                    {
                        // No view asked for: a line reveal needs the editor, so Rendered becomes Split (ADR 0733). An asked-for
                        // view wins, even when it hides the editor.
                        tab.ShowEditorForReveal();
                    }

                    tab.RequestReveal(line);
                }

                RenderWaitOutcome wait = await WaitRenderedAsync(view, target, tab, command.Timeout, cancellationToken).ConfigureAwait(true);
                _log.LogInformation(
                    "Display: open {Title} (already open {AlreadyOpen}, view {View}, render {Render})", tab.Title, alreadyOpen, tab.ViewMode, wait);
                return new DisplayOpened(Describe(shell.App, target, tab), alreadyOpen, wait);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            shell =>
            {
                var tabs = new List<DisplayTab>();
                foreach (WindowViewModel window in shell.App.Windows)
                {
                    tabs.AddRange(window.Tabs.Select(tab => Describe(shell.App, window, tab)));
                }

                return Task.FromResult<IReadOnlyList<DisplayTab>>(tabs);
            },
            cancellationToken);

    public Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                (WindowViewModel window, DocumentTabViewModel tab) = Find(shell.App, path) ?? throw NotOpen(path);
                MainWindow view = shell.Windows.FindView(window) ?? throw new DisplayException("The window has no view.");
                RenderWaitOutcome wait = await WaitRenderedAsync(view, window, tab, timeout, cancellationToken).ConfigureAwait(true);
                RenderReport report = await tab.RenderReportAsync(cancellationToken).ConfigureAwait(true);
                if (wait == RenderWaitOutcome.NotWaited && window.ActiveTab != tab && (report.Note is null || tab.ExternalChange.HasNewerVersionOnDisk))
                {
                    const string NotSelected = "The tab is not the selected tab of its window, so its preview may be out of date. Use open to select it first.";
                    report = report with { Note = report.Note is null ? NotSelected : report.Note + " " + NotSelected };
                }

                return new DisplayRenderReport(Describe(shell.App, window, tab), wait, report);
            },
            cancellationToken);

    public Task CloseAsync(string path, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                (WindowViewModel window, DocumentTabViewModel tab) = Find(shell.App, path) ?? throw NotOpen(path);
                // Checked and closed in one UI-thread turn: a clean tab closes without any prompt (CloseGuard asks only for
                // dirty tabs), so nothing can be discarded and no dialog can appear.
                if (tab.IsDirty)
                {
                    throw new DisplayException(
                        DisplayProtocol.ErrorCodes.UnsavedChanges,
                        $"'{tab.Title}' has unsaved changes, so it was left open. Nothing was saved or discarded.");
                }

                Task<bool> closing = window.CloseTabAsync(tab, cancellationToken);
                if (!closing.IsCompleted)
                {
                    // Not expected for a clean tab; say so rather than pretend it closed.
                    _log.LogWarning("Display: closing {Title} did not complete at once", tab.Title);
                }

                if (!await closing.ConfigureAwait(true))
                {
                    throw new DisplayException(DisplayProtocol.ErrorCodes.UnsavedChanges, $"'{tab.Title}' was left open.");
                }

                _log.LogInformation("Display: closed {Title}", tab.Title);
                return true;
            },
            cancellationToken);

    public Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                (WindowViewModel window, DocumentTabViewModel tab) = Find(shell.App, path) ?? throw NotOpen(path);
                MainWindow? view = shell.Windows.FindView(window);
                using IDisposable quiet = view is null ? NoScope.Instance : ShellActivation.Quiet(view);
                window.ActiveTab = tab;
                tab.ShowEditorForReveal(); // reveal takes no view mode; the line must be visible (ADR 0733)
                tab.RequestReveal(line);
                if (view is not null)
                {
                    // Long enough for the editor to apply the reveal (it may focus its page) while the window is quiet.
                    await WaitRenderedAsync(view, window, tab, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(true);
                }

                return Describe(shell.App, window, tab);
            },
            cancellationToken);

    /// <summary>
    /// The MCP <c>screenshot</c> tool (ADR 0715 amendment, owner answer q55). Checks first that the tab can be captured as it is
    /// (so the person is not asked for nothing), then asks through <see cref="Consent"/> and waits; captures only after "Allow",
    /// checking the tab again since the answer may take a minute. Captures the tab's own web surfaces with <c>CapturePreviewAsync</c>,
    /// never the screen. Never restores, resizes, focuses or activates a window: a minimized or hidden window is an error.
    /// </summary>
    public async Task<DisplayScreenshot> ScreenshotAsync(DisplayScreenshotCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await OnUiThreadAsync(shell => Task.FromResult(ResolveForScreenshot(shell, command)), cancellationToken).ConfigureAwait(false);

        ScreenshotConsentAnswer answer = await Consent.RequestAsync(command.Session, command.Client, cancellationToken).ConfigureAwait(false);
        if (answer != ScreenshotConsentAnswer.Allowed)
        {
            _log.LogInformation("Display: screenshot refused ({Answer})", answer);
            throw new DisplayException(DisplayProtocol.ErrorCodes.Refused, answer switch
            {
                ScreenshotConsentAnswer.Denied => "The user denied screenshots for this session. Folio does not ask again until the session reconnects.",
                ScreenshotConsentAnswer.NotAnswered =>
                    $"The user did not answer the screenshot question in Folio within {(int)ScreenshotConsent.AnswerTimeout.TotalSeconds} seconds. A later screenshot asks again.",
                _ => "Too many sessions are waiting for the user's answer about screenshots. Try again later.",
            });
        }

        return await OnUiThreadAsync(
            async shell =>
            {
                ScreenshotTarget target = ResolveForScreenshot(shell, command);
                var parts = new List<ScreenshotPart>();
                double scaleX = VisualTreeHelper.GetDpi(target.View).DpiScaleX;
                double scaleY = VisualTreeHelper.GetDpi(target.View).DpiScaleY;
                foreach ((FrameworkElement element, Func<Task<byte[]?>> capture) in Surfaces(target.Editor))
                {
                    if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1)
                    {
                        continue;
                    }

                    if (await capture().ConfigureAwait(true) is not { Length: > 0 } png)
                    {
                        continue;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    Rect bounds = element.TransformToAncestor(target.View).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
                    parts.Add(new ScreenshotPart(TabScreenshot.Decode(png), (int)Math.Round(bounds.X * scaleX), (int)Math.Round(bounds.Y * scaleY)));
                }

                if (parts.Count == 0)
                {
                    throw new DisplayException(DisplayProtocol.ErrorCodes.NotVisible, $"'{target.Tab.Title}' shows no page that can be captured yet. Try again once it has rendered.");
                }

                EncodedScreenshot encoded;
                try
                {
                    encoded = TabScreenshot.Encode(TabScreenshot.Compose(parts));
                }
                catch (InvalidOperationException ex)
                {
                    throw new DisplayException(ex.Message);
                }

                _log.LogInformation(
                    "Display: screenshot of {Title} ({Width}x{Height}, captured {CapturedWidth}x{CapturedHeight}, {Bytes} bytes)",
                    target.Tab.Title, encoded.Width, encoded.Height, encoded.CapturedWidth, encoded.CapturedHeight, encoded.Png.Length);
                return new DisplayScreenshot(
                    Describe(shell.App, target.Window, target.Tab), encoded.Png, encoded.Width, encoded.Height, encoded.CapturedWidth, encoded.CapturedHeight);
            },
            cancellationToken).ConfigureAwait(false);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    /// <summary>The tab a screenshot is for, checked to be capturable as it is shown now (UI thread). Changes nothing.</summary>
    private static ScreenshotTarget ResolveForScreenshot(Shell shell, DisplayScreenshotCommand command)
    {
        WindowViewModel window;
        DocumentTabViewModel tab;
        if (command.Path is { } path)
        {
            (window, tab) = Find(shell.App, path) ?? throw NotOpen(path);
            if (window.ActiveTab != tab)
            {
                throw new DisplayException(
                    DisplayProtocol.ErrorCodes.NotVisible,
                    $"'{tab.Title}' is not the selected tab of its window, so it is not shown. Use open to select it first.");
            }
        }
        else
        {
            if (command.WindowNumber is { } number)
            {
                window = number <= shell.App.Windows.Count
                    ? shell.App.Windows[number - 1]
                    : throw new DisplayException(DisplayProtocol.ErrorCodes.NotOpen, $"There is no Folio window {number}. list_tabs shows the windows.");
            }
            else
            {
                window = shell.App.MostRecentWindow ?? throw new DisplayException(DisplayProtocol.ErrorCodes.NotOpen, "No Folio window is open.");
            }

            tab = window.ActiveTab ?? throw new DisplayException(DisplayProtocol.ErrorCodes.NotOpen, "The window has no open tab.");
        }

        MainWindow view = shell.Windows.FindView(window)
            ?? throw new DisplayException(DisplayProtocol.ErrorCodes.NotVisible, "The tab's window is not shown.");
        if (view.WindowState == WindowState.Minimized)
        {
            throw new DisplayException(
                DisplayProtocol.ErrorCodes.NotVisible,
                "The tab's window is minimized. Folio does not restore a window for a screenshot; ask the user to restore it.");
        }

        if (!view.IsVisible)
        {
            throw new DisplayException(DisplayProtocol.ErrorCodes.NotVisible, "The tab's window is hidden, so its page is not shown.");
        }

        if (command.ViewMode is { } expected && ToDisplay(tab.ViewMode) != expected)
        {
            throw new DisplayException(
                DisplayProtocol.ErrorCodes.NotVisible,
                $"'{tab.Title}' shows the {DisplayWire.ToWire(ToDisplay(tab.ViewMode))} view, not {DisplayWire.ToWire(expected)}. Folio does not switch views for a screenshot; use open with view first.");
        }

        WebHost.TabEditor editor = shell.Windows.Editors?.Find(tab)
            ?? throw new DisplayException(DisplayProtocol.ErrorCodes.NotVisible, $"'{tab.Title}' has no page loaded yet. Try again once it has rendered.");
        return new ScreenshotTarget(window, tab, view, editor);
    }

    /// <summary>The tab's own web surfaces, in the order they are laid out: the editor page (source, rendered Markdown, or both) and
    /// the isolated HTML view or the PDF view. Nothing outside the tab's content.</summary>
    private static IEnumerable<(FrameworkElement Element, Func<Task<byte[]?>> Capture)> Surfaces(WebHost.TabEditor editor)
    {
        yield return (editor.View, editor.View.CapturePngAsync);
        if (editor.HtmlView is { } html)
        {
            yield return (html.PageElement, html.CapturePngAsync);
        }

        if (editor.PdfView is { } pdf)
        {
            yield return (pdf.PageElement, pdf.CapturePngAsync);
        }
    }

    /// <summary>Read-only checks before anything is shown, off the UI thread: the shell would answer these with a modal dialog.</summary>
    private static async Task<FormatInfo> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        if (Directory.Exists(path))
        {
            throw new DisplayException(DisplayProtocol.ErrorCodes.NotFound, $"'{path}' is a folder. Only files can be shown.");
        }

        if (!File.Exists(path))
        {
            throw new DisplayException(DisplayProtocol.ErrorCodes.NotFound, $"The file '{path}' does not exist.");
        }

        if (!FormatInfo.IsKnownExtension(Path.GetFileName(path)))
        {
            throw new DisplayException(
                DisplayProtocol.ErrorCodes.Unsupported,
                $"Folio does not show '{Path.GetExtension(path)}' files. It shows Markdown, HTML, CSV/TSV, LaTeX, logs, notebooks, images, plain text and common code files.");
        }

        DocumentLoadResult probe;
        try
        {
            probe = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DisplayException(DisplayProtocol.ErrorCodes.Unsupported, $"The file '{path}' cannot be read: {ex.Message}");
        }

        return probe.Status switch
        {
            DocumentLoadStatus.Loaded => FormatInfo.Of(probe.Document!, path),
            DocumentLoadStatus.Binary => throw new DisplayException(DisplayProtocol.ErrorCodes.Unsupported, $"'{path}' looks like a binary file, which Folio does not open."),
            DocumentLoadStatus.TooLarge => throw new DisplayException(DisplayProtocol.ErrorCodes.Unsupported, $"'{path}' is too large for Folio to open."),
            _ => throw new DisplayException(DisplayProtocol.ErrorCodes.Unsupported, $"Folio cannot open '{path}' ({probe.Status})."),
        };
    }

    /// <summary>
    /// Waits for render-complete of the tab's window, the way the automation channel does (ARCHITECTURE 10.1): WPF has
    /// rendered, then every visible web surface reports render-complete for its newest render. Only when the tab is the
    /// selected tab of its window (a hidden page does not render) and the timeout is above zero.
    /// </summary>
    private static async Task<RenderWaitOutcome> WaitRenderedAsync(
        MainWindow view, WindowViewModel window, DocumentTabViewModel tab, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (timeout <= TimeSpan.Zero || window.ActiveTab != tab)
        {
            return RenderWaitOutcome.NotWaited;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await RenderWait.ShellRenderedAsync(view, limit.Token).ConfigureAwait(true);
            foreach (IAutomationSurface surface in AutomationSurfaces.VisibleIn(view))
            {
                await surface.WaitForRenderCompleteAsync(limit.Token).ConfigureAwait(true);
            }

            await RenderWait.ShellRenderedAsync(view, limit.Token).ConfigureAwait(true);
            return RenderWaitOutcome.Complete;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return RenderWaitOutcome.TimedOut;
        }
    }

    private static (WindowViewModel Window, DocumentTabViewModel Tab)? Find(AppViewModel app, string path)
    {
        foreach (WindowViewModel window in app.Windows)
        {
            if (window.Tabs.FirstOrDefault(t => t.FilePath is { } p && SamePath(p, path)) is { } tab)
            {
                return (window, tab);
            }
        }

        return null;
    }

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static DisplayTab Describe(AppViewModel app, WindowViewModel window, DocumentTabViewModel tab) => new(
        tab.FilePath,
        tab.Title,
        window.Id.ToString("N"),
        app.Windows.IndexOf(window) + 1,
        window.ActiveTab == tab,
        ToDisplay(tab.ViewMode),
        [.. tab.AvailableViewModes.Select(ToDisplay)],
        tab.Format.Kind switch
        {
            FormatKind.Markdown => "markdown",
            FormatKind.Html => "html",
            FormatKind.DelimitedText => "csv",
            FormatKind.Log => "log",
            FormatKind.Notebook => "notebook",
            FormatKind.Image => "image",
            FormatKind.Svg => "svg",
            FormatKind.LaTeX => "latex",
            _ => "text",
        },
        tab.IsDirty,
        tab.IsReadOnly,
        tab.IsOnHold);

    private static DisplayViewMode ToDisplay(ViewMode mode) => mode switch
    {
        ViewMode.Rendered => DisplayViewMode.Rendered,
        ViewMode.Split => DisplayViewMode.Split,
        _ => DisplayViewMode.Raw,
    };

    private static ViewMode ToViewMode(DisplayViewMode mode) => mode switch
    {
        DisplayViewMode.Rendered => ViewMode.Rendered,
        DisplayViewMode.Split => ViewMode.Split,
        _ => ViewMode.Raw,
    };

    private static string Names(IEnumerable<ViewMode> modes) => string.Join(", ", modes.Select(m => DisplayWire.ToWire(ToDisplay(m))));

    private static DisplayException NotOpen(string path) =>
        new(DisplayProtocol.ErrorCodes.NotOpen, $"'{path}' is not open in Folio. Use open to show it first.");

    private async Task<T> OnUiThreadAsync<T>(Func<Shell, Task<T>> action, CancellationToken cancellationToken)
    {
        Shell shell = await _shell.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        await shell.Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await shell.Dispatcher.InvokeAsync(() => action(shell), DispatcherPriority.Normal, cancellationToken)
            .Task.Unwrap().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class NoScope : IDisposable
    {
        public static readonly NoScope Instance = new();

        public void Dispose()
        {
        }
    }

    private sealed record Shell(AppViewModel App, WindowManager Windows, Dispatcher Dispatcher, Task Ready);

    private sealed record ScreenshotTarget(WindowViewModel Window, DocumentTabViewModel Tab, MainWindow View, WebHost.TabEditor Editor);
}

using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Folio.App.Wpf.Dialogs;
using Folio.App.Wpf.Services;
using Folio.Core.Documents;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.App.Wpf.Automation;

/// <summary>
/// The shell's <see cref="IAutomationHandler"/> (ADR 0110-0112), created only for <c>--automation</c> launches. It
/// exists before the single-instance election (the pipe server needs its <see cref="Endpoint"/>); commands wait
/// until <see cref="Attach"/> hands it the shell's objects, then run on the UI thread.
/// </summary>
internal sealed class AutomationHost : IAutomationHandler
{
    /// <summary>Capture retries: frames are compared pairwise until two match (stable) or this many tries pass.</summary>
    private const int MaxStabilityAttempts = 20;

    private readonly AppPaths _paths;
    private readonly ILogger _log;
    private readonly TaskCompletionSource<Shell> _shell = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _firstWindowOpened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes once the first <c>open-window</c> command opened its window. A simulated first run waits for it (ADR 0731
    /// amendment): Folio.Snap opens the shot's window over the pipe after start-up, and Getting Started joins that window, as it
    /// joins the command line's window on a real first run.
    /// </summary>
    public Task FirstWindowOpened => _firstWindowOpened.Task;

    /// <exception cref="InvalidOperationException"><paramref name="paths"/> is not an overridden data directory.</exception>
    public AutomationHost(AppPaths paths, ILogger log)
    {
        _paths = paths;
        _log = log;
        Endpoint = AutomationEndpoint.Create(paths, this);
    }

    /// <summary>Pass as <see cref="InstanceServerOptions.Automation"/>.</summary>
    public AutomationEndpoint Endpoint { get; }

    /// <summary>Called once by the shell on the UI thread when its objects exist.</summary>
    public void Attach(AppViewModel app, WindowManager windows, ThemeService theme, Dispatcher dispatcher)
    {
        _shell.TrySetResult(new Shell(app, windows, theme, dispatcher));
        _log.LogWarning("Automation channel enabled (--automation, data directory {DataDir})", LogPrivacy.OwnPath(_paths.OverrideRoot));
    }

    public async Task<AutomationWindowOpened> OpenWindowAsync(AutomationOpenWindow command, CancellationToken cancellationToken)
    {
        foreach (string path in command.Paths)
        {
            // A folder opens as the window's workspace (folio-y2u.1); nothing to probe.
            if (Directory.Exists(path))
            {
                continue;
            }

            // Files the shell would refuse with a modal error dialog (missing, binary, too large) would block the UI
            // thread until someone clicks; refuse them up front with a clear error instead. Read-only probe.
            if (!File.Exists(path))
            {
                throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, $"The file '{path}' does not exist.");
            }

            DocumentLoadResult probe;
            try
            {
                probe = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, $"The file '{path}' cannot be read: {ex.Message}");
            }

            if (probe.Status != DocumentLoadStatus.Loaded)
            {
                throw new AutomationException(
                    IpcProtocol.ErrorCodes.InvalidRequest, $"Folio refuses to open '{path}' ({probe.Status}); it would show an error dialog.");
            }
        }

        return await OnUiThreadAsync(
            async shell =>
            {
                AppViewModel app = shell.App;
                var before = new HashSet<WindowViewModel>(app.Windows);
                WindowViewModel window;
                if (command.Paths.Count == 0)
                {
                    window = app.NewWindow();
                }
                else
                {
                    IReadOnlyList<OpenDocumentResult> results = await app.OpenPathsAsync(command.Paths, newWindow: true, cancellationToken)
                        .ConfigureAwait(true);
                    window = app.Windows.FirstOrDefault(w => !before.Contains(w))
                        ?? throw new AutomationException("Opening the files did not create a new window.");
                    string[] problems = [.. results.Select((r, i) => (r, i)).Where(x => x.r.Status is not (OpenStatus.Opened or OpenStatus.Folder))
                        .Select(x => $"{command.Paths[x.i]}: {x.r.Status}")];
                    if (problems.Length > 0)
                    {
                        await window.CloseAsync(cancellationToken).ConfigureAwait(true);
                        throw new AutomationException("Not every file opened in the new window: " + string.Join("; ", problems));
                    }
                }

                if (command.ViewMode is { } requested)
                {
                    var mode = (ViewMode)(int)requested;
                    if (window.ActiveTab is { } active && !active.AvailableViewModes.Contains(mode))
                    {
                        await window.CloseAsync(cancellationToken).ConfigureAwait(true);
                        throw new AutomationException(
                            IpcProtocol.ErrorCodes.InvalidRequest, $"View mode {requested} is not available for '{active.Title}'.");
                    }

                    foreach (DocumentTabViewModel tab in window.Tabs.Where(t => t.AvailableViewModes.Contains(mode)))
                    {
                        tab.ViewMode = mode;
                    }
                }

                MainWindow view = shell.Windows.FindView(window)
                    ?? throw new AutomationException("The new window has no view.");
                ShellActivation.Restore(view);
                view.Width = command.Width;
                view.Height = command.Height;

                AutomationViewMode? activeMode = window.ActiveTab is { } tabNow ? (AutomationViewMode)(int)tabNow.ViewMode : null;
                _log.LogInformation(
                    "Automation: opened window {WindowId} ({Count} tabs, {Width}x{Height})",
                    window.Id.ToString("N"), window.Tabs.Count, command.Width, command.Height);
                _firstWindowOpened.TrySetResult();
                return new AutomationWindowOpened(window.Id.ToString("N"), window.Tabs.Count, activeMode);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task SetThemeAsync(AutomationTheme theme, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            shell =>
            {
                shell.Theme.SetAutomationOverride(theme == AutomationTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light);
                return Task.FromResult(true);
            },
            cancellationToken);

    public Task<AutomationRendered> WaitRenderedAsync(string windowId, TimeSpan timeout, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                MainWindow view = FindView(shell, windowId);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(timeout);
                try
                {
                    // The workspace tree lists folders in the background: wait until it shows what is on disk.
                    if (view.Model.Window.Workspace is { } workspace)
                    {
                        await workspace.WhenIdleAsync(limit.Token).ConfigureAwait(true);
                    }

                    await RenderWait.ShellRenderedAsync(view, limit.Token).ConfigureAwait(true);
                    IReadOnlyList<IAutomationSurface> surfaces = AutomationSurfaces.VisibleIn(view);
                    foreach (IAutomationSurface surface in surfaces)
                    {
                        await surface.WaitForRenderCompleteAsync(limit.Token).ConfigureAwait(true);
                    }

                    // Whatever the surfaces changed (e.g. layout after content arrived) reaches the screen first.
                    await RenderWait.ShellRenderedAsync(view, limit.Token).ConfigureAwait(true);
                    return new AutomationRendered(windowId, surfaces.Count);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new AutomationException(
                        IpcProtocol.ErrorCodes.Timeout, $"Window {windowId} did not finish rendering within {timeout.TotalMilliseconds:0} ms.");
                }
            },
            cancellationToken);

    public Task<AutomationCaptured> CaptureAsync(string windowId, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                MainWindow view = FindView(shell, windowId);
                if (view.WindowState == WindowState.Minimized)
                {
                    // Without activation (ADR 0114): automation always runs in no-activate mode.
                    ShellActivation.Restore(view);
                    await RenderWait.ShellRenderedAsync(view, cancellationToken).ConfigureAwait(true);
                }

                // Surfaces render their own pixels once (each is a fresh render of the page); the window around them is
                // captured until two consecutive frames match, because PrintWindow returns the last composed frame.
                var surfaceImages = new List<(IAutomationSurface Surface, BitmapSource Image)>();
                foreach (IAutomationSurface surface in AutomationSurfaces.VisibleIn(view))
                {
                    if (await surface.CaptureAsync(cancellationToken).ConfigureAwait(true) is { } image)
                    {
                        surfaceImages.Add((surface, image));
                    }
                }

                BitmapSource previous = CaptureComposed(view, surfaceImages);
                bool stable = false;
                for (int attempt = 0; attempt < MaxStabilityAttempts && !stable; attempt++)
                {
                    await RenderWait.FramesAsync(2, cancellationToken).ConfigureAwait(true);
                    BitmapSource current = CaptureComposed(view, surfaceImages);
                    stable = WindowCapture.SamePixels(previous, current);
                    previous = current;
                }

                string path = Path.Combine(_paths.AutomationCapturesDirectory, Guid.NewGuid().ToString("N") + ".png");
                WindowCapture.SavePng(previous, path);
                _log.LogInformation(
                    "Automation: captured window {WindowId} to {Path} ({Width}x{Height}, stable {Stable})",
                    windowId, LogPrivacy.OwnPath(path), previous.PixelWidth, previous.PixelHeight, stable);
                return new AutomationCaptured(path, previous.PixelWidth, previous.PixelHeight, stable);
            },
            cancellationToken);

    public Task<AutomationCaptured> CaptureDialogAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async _ =>
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(timeout);
                try
                {
                    ShellDialog dialog = await WaitForDialogAsync(limit.Token).ConfigureAwait(true);
                    await RenderWait.ShellRenderedAsync(dialog, limit.Token).ConfigureAwait(true);
                    BitmapSource previous = CaptureComposed(dialog, []);
                    bool stable = false;
                    for (int attempt = 0; attempt < MaxStabilityAttempts && !stable; attempt++)
                    {
                        await RenderWait.FramesAsync(2, limit.Token).ConfigureAwait(true);
                        BitmapSource current = CaptureComposed(dialog, []);
                        stable = WindowCapture.SamePixels(previous, current);
                        previous = current;
                    }

                    string path = Path.Combine(_paths.AutomationCapturesDirectory, Guid.NewGuid().ToString("N") + ".png");
                    WindowCapture.SavePng(previous, path);
                    _log.LogInformation(
                        "Automation: captured dialog '{Title}' to {Path} ({Width}x{Height}, stable {Stable})",
                        dialog.Title, LogPrivacy.OwnPath(path), previous.PixelWidth, previous.PixelHeight, stable);
                    return new AutomationCaptured(path, previous.PixelWidth, previous.PixelHeight, stable);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new AutomationException(IpcProtocol.ErrorCodes.Timeout, $"No dialog was open within {timeout.TotalMilliseconds:0} ms.");
                }
            },
            cancellationToken);

    public Task DismissDialogAsync(CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            _ =>
            {
                ShellDialog dialog = ShellDialog.Current
                    ?? throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, "No dialog is open.");
                _log.LogInformation("Automation: dismissing dialog '{Title}'", dialog.Title);
                dialog.Dismiss();
                return Task.FromResult(true);
            },
            cancellationToken);

    public Task RunCommandAsync(string windowId, string commandId, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                WindowViewModel window = FindWindow(shell, windowId);
                if (!ReferenceEquals(shell.App.MostRecentWindow, window))
                {
                    // Commands act on the most recently used window (ICommandRegistry has no window argument): refuse rather than
                    // run against another window than the shot's.
                    throw new AutomationException(
                        IpcProtocol.ErrorCodes.InvalidRequest, $"Window {windowId} is not the most recently used window, so the command '{commandId}' would act on another window.");
                }

                if (!shell.App.Commands.TryGet(commandId, out FolioCommand? command) || command is null)
                {
                    throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, $"There is no command '{commandId}'.");
                }

                if (!command.IsEnabled)
                {
                    throw new AutomationException(
                        IpcProtocol.ErrorCodes.InvalidRequest, $"The command '{commandId}' ({command.DisplayName}) is disabled right now.");
                }

                _log.LogInformation("Automation: running command {CommandId} for window {WindowId}", commandId, windowId);
                await shell.App.Commands.ExecuteAsync(commandId, null, cancellationToken).ConfigureAwait(true);
                return true;
            },
            cancellationToken);

    public Task ShowToolTipAsync(string windowId, string automationId, string? name, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                MainWindow view = FindView(shell, windowId);
                AutomationPopups.Show(view, automationId, name);
                _log.LogInformation("Automation: opened the tooltip of {AutomationId} {Name} in {WindowId}", automationId, name, windowId);
                // The popup is a window of its own: let it be created, laid out and drawn before a capture.
                await RenderWait.FramesAsync(3, cancellationToken).ConfigureAwait(true);
                return true;
            },
            cancellationToken);

    public Task<AutomationCaptured> CaptureOwnedWindowAsync(string windowId, string automationId, TimeSpan timeout, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                MainWindow view = FindView(shell, windowId);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(timeout);
                try
                {
                    // Polls a condition (the window exists and is loaded), no fixed sleep.
                    Window? owned;
                    while ((owned = view.OwnedWindows.Cast<Window>()
                        .FirstOrDefault(w => w.IsLoaded && AutomationProperties.GetAutomationId(w) == automationId)) is null)
                    {
                        await Task.Delay(50, limit.Token).ConfigureAwait(true);
                    }

                    await RenderWait.ShellRenderedAsync(owned, limit.Token).ConfigureAwait(true);
                    BitmapSource previous = CaptureComposed(owned, []);
                    bool stable = false;
                    for (int attempt = 0; attempt < MaxStabilityAttempts && !stable; attempt++)
                    {
                        await RenderWait.FramesAsync(2, limit.Token).ConfigureAwait(true);
                        BitmapSource current = CaptureComposed(owned, []);
                        stable = WindowCapture.SamePixels(previous, current);
                        previous = current;
                    }

                    string path = Path.Combine(_paths.AutomationCapturesDirectory, Guid.NewGuid().ToString("N") + ".png");
                    WindowCapture.SavePng(previous, path);
                    _log.LogInformation(
                        "Automation: captured owned window {AutomationId} of {WindowId} to {Path} ({Width}x{Height}, stable {Stable})",
                        automationId, windowId, LogPrivacy.OwnPath(path), previous.PixelWidth, previous.PixelHeight, stable);
                    return new AutomationCaptured(path, previous.PixelWidth, previous.PixelHeight, stable);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new AutomationException(
                        IpcProtocol.ErrorCodes.Timeout, $"Window {windowId} owns no loaded window with AutomationId '{automationId}' within {timeout.TotalMilliseconds:0} ms.");
                }
            },
            cancellationToken);

    /// <summary>The dialog that is open now, or the next one to finish loading.</summary>
    private static async Task<ShellDialog> WaitForDialogAsync(CancellationToken cancellationToken)
    {
        if (ShellDialog.Current is { } open)
        {
            return open;
        }

        var opened = new TaskCompletionSource<ShellDialog>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<ShellDialog> handler = (_, dialog) => opened.TrySetResult(dialog);
        ShellDialog.DialogLoaded += handler;
        try
        {
            return await opened.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            ShellDialog.DialogLoaded -= handler;
        }
    }

    public Task CloseWindowAsync(string windowId, CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            async shell =>
            {
                WindowViewModel window = FindWindow(shell, windowId);
                if (!await window.CloseAsync(cancellationToken).ConfigureAwait(true))
                {
                    throw new AutomationException($"Window {windowId} refused to close.");
                }

                return true;
            },
            cancellationToken);

    public Task QuitAsync(CancellationToken cancellationToken) =>
        OnUiThreadAsync(
            shell =>
            {
                _log.LogInformation("Automation: quit requested");
                // Posted, not awaited: the reply must go out before the shutdown stops the pipe server.
                shell.Dispatcher.BeginInvoke(async () =>
                {
                    try
                    {
                        await shell.App.ExitAsync().ConfigureAwait(true);
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "Automation quit failed");
                    }
                });
                return Task.FromResult(true);
            },
            cancellationToken);

    private static BitmapSource CaptureComposed(Window view, List<(IAutomationSurface Surface, BitmapSource Image)> surfaces)
    {
        BitmapSource frame = WindowCapture.CaptureFrame(view, out Int32Rect frameOnScreen);
        var overlays = new List<CaptureOverlay>(surfaces.Count);
        foreach ((IAutomationSurface surface, BitmapSource image) in surfaces)
        {
            // PointToScreen returns device pixels in a per-monitor-aware process.
            Point origin = surface.Element.PointToScreen(new Point(0, 0));
            overlays.Add(new CaptureOverlay(
                image, (int)Math.Round(origin.X) - frameOnScreen.X, (int)Math.Round(origin.Y) - frameOnScreen.Y));
        }

        // PrintWindow leaves out the popups the window owns (tab tooltip, menus): paint them over the image last (folio-r16).
        overlays.AddRange(AutomationPopups.Overlays(view, frameOnScreen));
        return overlays.Count == 0 ? frame : WindowCapture.Compose(frame, overlays);
    }

    private static WindowViewModel FindWindow(Shell shell, string windowId) =>
        shell.App.Windows.FirstOrDefault(w => w.Id.ToString("N") == windowId)
        ?? throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, $"There is no window {windowId}.");

    private static MainWindow FindView(Shell shell, string windowId) =>
        shell.Windows.FindView(FindWindow(shell, windowId))
        ?? throw new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, $"Window {windowId} has no view.");

    private async Task<T> OnUiThreadAsync<T>(Func<Shell, Task<T>> action, CancellationToken cancellationToken)
    {
        Shell shell = await _shell.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await shell.Dispatcher.InvokeAsync(() => action(shell), DispatcherPriority.Normal, cancellationToken)
            .Task.Unwrap().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record Shell(AppViewModel App, WindowManager Windows, ThemeService Theme, Dispatcher Dispatcher);
}

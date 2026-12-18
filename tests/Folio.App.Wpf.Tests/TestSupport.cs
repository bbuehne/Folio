using System.IO;
using System.Runtime.ExceptionServices;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Tests;

/// <summary>Runs WPF code on a fresh STA thread (WPF objects require one) and rethrows its failure on the test thread.</summary>
/// <remarks>
/// The wait is bounded (folio-04g, ADR 0843): an action still running after <see cref="TestTimeouts.StaThreadTest"/> fails
/// the test with the thread's native stack instead of holding the test host. The thread is a background thread so that a
/// stuck one cannot keep the test host from exiting.
/// </remarks>
internal static class Sta
{
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        uint nativeThreadId = 0;
        var thread = new Thread(() =>
        {
            Volatile.Write(ref nativeThreadId, StuckThread.CurrentNativeId());
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                ShutDownDispatcher(ref failure);
            }
        })
        {
            IsBackground = true,
            Name = "Folio test STA thread",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TestTimeouts.StaThreadTest))
        {
            throw new TimeoutException(
                $"The STA test body did not finish within {TestTimeouts.StaThreadTest.TotalMinutes:0} min (folio-04g). " +
                $"Its native stack: {StuckThread.NativeStackOf(Volatile.Read(ref nativeThreadId))}");
        }

        failure?.Throw();
    }

    /// <summary>
    /// Shuts down the dispatcher the action created on this thread (if it created one) before the thread ends (folio-iwe).
    /// WPF's weak-event table (and other ShutDownListeners) of a thread whose dispatcher never shut down stays registered for
    /// AppDomain.ProcessExit, and at exit it tries <c>Dispatcher.Invoke</c> onto the dead thread with a 300 ms timeout: about
    /// 310 ms each, measured. With enough of them still alive at exit (it depends on what the GC has collected) the test host
    /// took over 11 s to exit and xUnit forced it with "Foreground threads were left running" (CI run 50224985713).
    /// Shutting down here raises ShutdownFinished on the right thread, so each listener cleans up now and stops listening.
    /// </summary>
    private static void ShutDownDispatcher(ref ExceptionDispatchInfo? failure)
    {
        try
        {
            System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
        }
        catch (Exception ex)
        {
            failure ??= ExceptionDispatchInfo.Capture(ex);
        }
    }
}

internal sealed class NoDialogs : IDialogService
{
    public Task<UnsavedChangesChoice> PromptUnsavedChangesAsync(IReadOnlyList<UnsavedDocument> documents) => Task.FromResult(UnsavedChangesChoice.Cancel);

    public Task<IReadOnlyList<string>> PickOpenFilesAsync(OpenFileRequest request) => Task.FromResult<IReadOnlyList<string>>([]);

    public Task<string?> PickSaveFileAsync(SaveFileRequest request) => Task.FromResult<string?>(null);

    public Task<bool> ConfirmAsync(ConfirmRequest request) => Task.FromResult(false);

    public Task<string?> PickChoiceAsync(ChoiceRequest request) => Task.FromResult<string?>(null);

    public Task ShowErrorAsync(string title, string message) => Task.CompletedTask;
}

internal sealed class InlineDispatcher : IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

internal sealed class NullClipboard : IClipboard
{
    public Task SetTextAsync(string text) => Task.CompletedTask;

    public Task SetRichTextAsync(ClipboardRichText content) => Task.CompletedTask;

    public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);

    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
}

internal sealed class FixedTheme : IThemeService
{
    public ThemeVariant Current => ThemeVariant.Light;

    public event EventHandler<ThemeVariant>? Changed
    {
        add { }
        remove { }
    }
}

internal sealed class NoWindows : IWindowManager
{
    public void ShowWindow(WindowViewModel window)
    {
    }

    public void CloseWindow(WindowViewModel window)
    {
    }

    public void ActivateWindow(WindowViewModel window)
    {
    }

    public void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to)
    {
    }
}

/// <summary>An <see cref="AppViewModel"/> on fakes with a temporary data directory (never real app data).</summary>
internal sealed class TestAppViewModel : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
    private readonly RecentStore _recent;

    public TestAppViewModel()
    {
        AppPaths paths = AppPaths.Resolve(_dir, _ => null, _ => _dir);
        _recent = new RecentStore(paths);
        App = new AppViewModel(new NoDialogs(), new InlineDispatcher(), new NullClipboard(), new FixedTheme(), new NoWindows(), _recent);
    }

    public AppViewModel App { get; }

    public void Dispose()
    {
        App.Dispose();
        _recent.Dispose();
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}

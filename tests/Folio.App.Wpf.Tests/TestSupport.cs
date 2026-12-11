using System.IO;
using System.Runtime.ExceptionServices;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Tests;

/// <summary>Runs WPF code on a fresh STA thread (WPF objects require one) and rethrows its failure on the test thread.</summary>
internal static class Sta
{
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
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

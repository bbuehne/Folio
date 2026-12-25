using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Tests;

/// <summary>Scripted dialog answers and a record of everything the view models asked.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public Queue<UnsavedChangesChoice> UnsavedAnswers { get; } = new();

    public Queue<string?> SaveAsAnswers { get; } = new();

    public Queue<IReadOnlyList<string>> OpenAnswers { get; } = new();

    public Queue<bool> ConfirmAnswers { get; } = new();

    /// <summary>Runs while the Save As dialog is "open" (before it answers): something that happens meanwhile.</summary>
    public Action? OnSaveAs { get; set; }

    public List<IReadOnlyList<UnsavedDocument>> UnsavedPrompts { get; } = [];

    public List<SaveFileRequest> SaveRequests { get; } = [];

    public List<OpenFileRequest> OpenRequests { get; } = [];

    public List<ConfirmRequest> Confirms { get; } = [];

    public List<(string Title, string Message)> Errors { get; } = [];

    /// <summary>Ids to answer <see cref="PickChoiceAsync"/> with; a null entry cancels the picker.</summary>
    public Queue<string?> ChoiceAnswers { get; } = new();

    public List<ChoiceRequest> Choices { get; } = [];

    public Task<string?> PickChoiceAsync(ChoiceRequest request)
    {
        Choices.Add(request);
        return Task.FromResult(ChoiceAnswers.Count > 0 ? ChoiceAnswers.Dequeue() : throw new InvalidOperationException("Unexpected choice dialog: " + request.Title));
    }

    public Task<UnsavedChangesChoice> PromptUnsavedChangesAsync(IReadOnlyList<UnsavedDocument> documents)
    {
        UnsavedPrompts.Add(documents);
        return Task.FromResult(UnsavedAnswers.Count > 0 ? UnsavedAnswers.Dequeue() : throw new InvalidOperationException("Unexpected unsaved-changes prompt."));
    }

    public Task<IReadOnlyList<string>> PickOpenFilesAsync(OpenFileRequest request)
    {
        OpenRequests.Add(request);
        return Task.FromResult(OpenAnswers.Count > 0 ? OpenAnswers.Dequeue() : []);
    }

    public Task<string?> PickSaveFileAsync(SaveFileRequest request)
    {
        SaveRequests.Add(request);
        OnSaveAs?.Invoke();
        return Task.FromResult(SaveAsAnswers.Count > 0 ? SaveAsAnswers.Dequeue() : throw new InvalidOperationException("Unexpected Save As dialog."));
    }

    public Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        Confirms.Add(request);
        return Task.FromResult(ConfirmAnswers.Count > 0 ? ConfirmAnswers.Dequeue() : throw new InvalidOperationException("Unexpected confirmation: " + request.Message));
    }

    public Task ShowErrorAsync(string title, string message)
    {
        Errors.Add((title, message));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Runs posted work inline, or queues it when <see cref="Deferred"/> is set so tests can check marshalling. The queue is locked:
/// code under test posts from pool threads (background searches, planners) while the test thread pumps (folio-hee, folio-5k2).
/// Actions run outside the lock, on the pumping thread, as on a real UI thread.
/// </summary>
internal sealed class FakeDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _queue = new();
    private readonly Lock _gate = new();

    public bool Deferred { get; set; }

    public int Pending
    {
        get
        {
            lock (_gate)
            {
                return _queue.Count;
            }
        }
    }

    public bool CheckAccess() => !Deferred;

    public void Post(Action action)
    {
        if (Deferred)
        {
            lock (_gate)
            {
                _queue.Enqueue(action);
            }
        }
        else
        {
            action();
        }
    }

    public Task InvokeAsync(Action action)
    {
        Post(action);
        return Task.CompletedTask;
    }

    public void Pump()
    {
        while (true)
        {
            Action next;
            lock (_gate)
            {
                if (!_queue.TryDequeue(out Action? queued))
                {
                    return;
                }

                next = queued;
            }

            next();
        }
    }
}

internal sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    /// <summary>What <see cref="GetImageAsync"/> returns; null means the clipboard holds no image.</summary>
    public ClipboardImage? Image { get; set; }

    /// <summary>How many times the image was read.</summary>
    public int ImageReads { get; private set; }

    /// <summary>When set, <see cref="SetTextAsync"/> throws it (a clipboard held by another program).</summary>
    public IOException? TextWriteFailure { get; set; }

    /// <summary>When set, <see cref="GetTextAsync"/> throws it (the clipboard could not be read).</summary>
    public IOException? TextReadFailure { get; set; }

    /// <summary>Puts <paramref name="text"/> on the clipboard as another program would.</summary>
    public void Hold(string? text) => Text = text;

    public Task SetTextAsync(string text)
    {
        if (TextWriteFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        Text = text;
        return Task.CompletedTask;
    }

    public Task<string?> GetTextAsync() => TextReadFailure is { } failure ? Task.FromException<string?>(failure) : Task.FromResult(Text);

    /// <summary>The last rich text placed (Copy as Rich Text); the plain text is also in <see cref="Text"/>.</summary>
    public ClipboardRichText? RichText { get; private set; }

    /// <summary>When set, <see cref="SetRichTextAsync"/> throws it (a clipboard held by another program).</summary>
    public IOException? RichTextFailure { get; set; }

    public Task SetRichTextAsync(ClipboardRichText content)
    {
        if (RichTextFailure is { } failure)
        {
            throw failure;
        }

        RichText = content;
        Text = content.Text;
        return Task.CompletedTask;
    }

    /// <summary>When set, <see cref="GetImageAsync"/> throws it (the clipboard could not be read, folio-9om).</summary>
    public ClipboardUnavailableException? ImageFailure { get; set; }

    public Task<ClipboardImage?> GetImageAsync()
    {
        ImageReads++;
        return ImageFailure is { } failure ? Task.FromException<ClipboardImage?>(failure) : Task.FromResult(Image);
    }
}

internal sealed class FakeTheme : IThemeService
{
    public ThemeVariant Current { get; private set; } = ThemeVariant.Light;

    public event EventHandler<ThemeVariant>? Changed;

    public void Set(ThemeVariant theme)
    {
        Current = theme;
        Changed?.Invoke(this, theme);
    }
}

internal sealed class FakeWindowManager : IWindowManager
{
    public List<WindowViewModel> Shown { get; } = [];

    public List<WindowViewModel> Closed { get; } = [];

    public List<WindowViewModel> Activated { get; } = [];

    public List<(DocumentTabViewModel Tab, WindowViewModel From, WindowViewModel To)> Moves { get; } = [];

    public void ShowWindow(WindowViewModel window) => Shown.Add(window);

    public void CloseWindow(WindowViewModel window) => Closed.Add(window);

    public void ActivateWindow(WindowViewModel window) => Activated.Add(window);

    public void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to) => Moves.Add((tab, from, to));
}

/// <summary>A throwaway folder; fixtures are copied into it and never touched in place (ADR 0006).</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "folio-vm-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>A path in the folder; <c>\</c> in <paramref name="name"/> separates folders on every platform.</summary>
    public string File(string name) => System.IO.Path.Combine(Path, name.Replace('\\', System.IO.Path.DirectorySeparatorChar));

    public string Write(string name, byte[] bytes)
    {
        string path = File(name);
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }

    public string Write(string name, string text) => Write(name, new System.Text.UTF8Encoding(false).GetBytes(text));

    /// <summary>Writes the file into a new folder of its own in this one.</summary>
    public string WriteInFolder(string folder, string name, string text)
    {
        Directory.CreateDirectory(File(folder));
        return Write(System.IO.Path.Combine(folder, name), text);
    }

    /// <summary>Copies a fixture from <c>fixtures/&lt;folder&gt;/&lt;name&gt;</c> into this folder and returns the copy's path.</summary>
    public string CopyFixture(string folder, string name)
    {
        string source = System.IO.Path.Combine(RepoRoot(), "fixtures", folder, name);
        string target = File(name);
        System.IO.File.Copy(source, target);
        return target;
    }

    public void Dispose()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
            {
                System.IO.File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a leftover temp folder must not fail a test.
        }
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "fixtures", "encoding", "MANIFEST.json")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root above " + AppContext.BaseDirectory);
    }
}

internal static class TestToken
{
    /// <summary>The xUnit cancellation token (analyzer xUnit1051 asks tests to pass it).</summary>
    public static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;
}

/// <summary>A complete app view model wired to fakes and a temp data directory.</summary>
internal sealed class TestApp : IDisposable
{
    /// <param name="dispatcher">Used by the app instead of <see cref="Dispatcher"/>: a real thread, for tests where work is reported from other threads.</param>
    public TestApp(Folio.ViewModels.Commands.ShortcutPlatform shortcuts = Folio.ViewModels.Commands.ShortcutPlatform.Windows, IUiDispatcher? dispatcher = null)
    {
        Temp = new TempDir();
        string dataDir = Temp.File("appdata");
        AppPaths paths = AppPaths.Resolve(dataDir, _ => null, _ => dataDir);
        Recent = new RecentStore(paths, new RecentStoreOptions { PruneTimeout = TimeSpan.FromSeconds(5) });
        App = new AppViewModel(Dialogs, dispatcher ?? Dispatcher, Clipboard, Theme, WindowManager, Recent, shortcuts);
    }

    public TempDir Temp { get; }

    public FakeDialogs Dialogs { get; } = new();

    public FakeDispatcher Dispatcher { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeTheme Theme { get; } = new();

    public FakeWindowManager WindowManager { get; } = new();

    public RecentStore Recent { get; }

    public AppViewModel App { get; }

    public void Dispose()
    {
        App.Dispose();
        Recent.Dispose();
        Temp.Dispose();
    }
}

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.History;
using Folio.Core.OpenRequests;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Connections;

/// <summary>
/// "A program asks to open a file" (ADR 0881): takes connectors' requests, checks the file, asks the person once for each project folder in a
/// bar of the most recently active window, and opens the file. Nothing here activates, restores or focuses a window. A request that is not for
/// a file that opens this way shows a short notice instead of a question. The caller learns none of this.
/// </summary>
public sealed class OpenRequestPromptViewModel : ObservableObject, IOpenRequestHost, IDisposable
{
    /// <summary>How long a question waits; passing it counts as No.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromMinutes(2);

    /// <summary>How long the two opening buttons stay off after the question appears, so that a key or click meant for something else does
    /// not answer it (as in ADR 0857).</summary>
    public static readonly TimeSpan ButtonDelay = TimeSpan.FromMilliseconds(700);

    private enum Answer
    {
        No,
        OnlyThisFile,
        ThisFolder,
    }

    private readonly AppViewModel _app;
    private readonly SettingsStore _store;
    private readonly IUiDispatcher _dispatcher;
    private readonly ITaskbarAttention? _attention;
    private readonly Func<bool> _isFolioForeground;
    private readonly TimeProvider _time;
    private readonly OpenRequestGate _gate;
    private readonly ProjectFileCheck _check;
    private volatile bool _hasWindow;
    private volatile bool _disposed;
    private TaskCompletionSource<Answer>? _question;
    private string _client = string.Empty;
    private bool _canOpen;

    internal OpenRequestPromptViewModel(
        AppViewModel app, SettingsStore store, IUiDispatcher dispatcher, IProjectDisk disk, ITaskbarAttention? attention, Func<bool> isFolioForeground, TimeProvider time)
    {
        _app = app;
        _store = store;
        _dispatcher = dispatcher;
        _attention = attention;
        _isFolioForeground = isFolioForeground;
        _time = time;
        _gate = new OpenRequestGate(time);
        _check = new ProjectFileCheck(disk, name => HistoryExclusions.IsExcluded(name, _store.Current.History.Exclude));
        NoCommand = new RelayCommand(() => _question?.TrySetResult(Answer.No), () => HasQuestion);
        OpenFileCommand = new RelayCommand(() => _question?.TrySetResult(Answer.OnlyThisFile), () => HasQuestion && _canOpen);
        AllowFolderCommand = new RelayCommand(() => _question?.TrySetResult(Answer.ThisFolder), () => HasQuestion && _canOpen);
        CloseNoticeCommand = new RelayCommand(() => ShowNotice(null), () => HasNotice);
        _hasWindow = app.MostRecentWindow is not null;
        app.PropertyChanged += OnAppChanged;
        store.Changed += OnSettingsChanged;
    }

    /// <summary>True while a question waits for the person.</summary>
    public bool HasQuestion => _question is not null;

    /// <summary>True while a notice is shown.</summary>
    public bool HasNotice => Notice.Length > 0;

    /// <summary>Whether the bar shows at all.</summary>
    public bool IsShown => HasQuestion || HasNotice;

    /// <summary>The question, or the notice's text.</summary>
    public string Heading => HasQuestion ? "A program asks to open a file" : Notice;

    /// <summary>The name the program gives itself, in words that do not vouch for it.</summary>
    public string ClientText => HasQuestion ? $"It calls itself \"{_client}\"." : string.Empty;

    /// <summary>The project folder after links were followed.</summary>
    public string Folder { get; private set; } = string.Empty;

    /// <summary>The file inside <see cref="Folder"/>, with <c>/</c> between names.</summary>
    public string File { get; private set; } = string.Empty;

    /// <summary>What happened to a request that ended without a question; empty for none.</summary>
    public string Notice { get; private set; } = string.Empty;

    /// <summary>The bar's accessible name and live-region announcement.</summary>
    public string AnnouncementText => HasQuestion
        ? $"A program that calls itself {_client} asks to open the file {File} in the folder {Folder}. No, Open only this file, or Allow for this folder."
        : Notice;

    /// <summary>Opens nothing, and no question comes for <see cref="OpenRequestGate.QuietTime"/>.</summary>
    public IRelayCommand NoCommand { get; }

    /// <summary>Opens this file; the next request asks again.</summary>
    public IRelayCommand OpenFileCommand { get; }

    /// <summary>Opens this file, and later ones of the folder without asking.</summary>
    public IRelayCommand AllowFolderCommand { get; }

    /// <summary>Closes the notice.</summary>
    public IRelayCommand CloseNoticeCommand { get; }

    /// <summary>The request being handled, or the last one; for tests.</summary>
    internal Task Handling { get; private set; } = Task.CompletedTask;

    public OpenFileRefusal? Admit(ProjectFileRequest request)
    {
        if (!_store.Current.Connections.OpenRequests)
        {
            return OpenFileRefusal.Off;
        }

        if (_disposed || !_hasWindow)
        {
            return OpenFileRefusal.NotRunning;
        }

        return _gate.TryTake() ? null : OpenFileRefusal.Busy;
    }

    public void Handle(ProjectFileRequest request) => Handling = HandleAsync(request);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _app.PropertyChanged -= OnAppChanged;
        _store.Changed -= OnSettingsChanged;
        _question?.TrySetResult(Answer.No);
    }

    private async Task HandleAsync(ProjectFileRequest request)
    {
        bool saidNo = false;
        try
        {
            ProjectFile? file = await Task.Run(() => _check.Check(request)).ConfigureAwait(false);
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _dispatcher.Post(async () =>
            {
                try
                {
                    done.SetResult(await HandleOnUiThreadAsync(request, file).ConfigureAwait(true));
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            });
            saidNo = !await done.Task.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
        {
            // The file or the window went away meanwhile. Nothing opened; the person sees that.
            _dispatcher.Post(() => ShowNotice(NotOpenedText(request)));
        }
        finally
        {
            _gate.Finish(saidNo);
        }
    }

    // False when the person said No.
    private async Task<bool> HandleOnUiThreadAsync(ProjectFileRequest request, ProjectFile? file)
    {
        if (_disposed)
        {
            return true;
        }

        ShowNotice(null);
        bool asked = false;
        bool remembered = true;
        if (file is not null && !IsAllowed(file.Folder))
        {
            Answer answer = await AskAsync(request, file).ConfigureAwait(true);
            if (answer == Answer.No || _disposed)
            {
                return false;
            }

            asked = true;

            // Time has passed: the name may lead to another file now, which the person was not asked about.
            ProjectFile? now = await Task.Run(() => _check.Check(request)).ConfigureAwait(true);
            if (now != file)
            {
                file = null;
            }
            else if (answer == Answer.ThisFolder)
            {
                remembered = Allow(file.Folder);
            }
        }

        if (file is null || _app.MostRecentWindow is not { } window)
        {
            ShowNotice(NotOpenedText(request));
            return true;
        }

        // While the person works in Folio, a tab must not take the place of the one they type in, unless they just said so.
        bool select = asked || !_isFolioForeground();
        if (await window.OpenForConnectorAsync(file.Path, request.Line, select).ConfigureAwait(true) is null)
        {
            ShowNotice(NotOpenedText(request));
        }
        else if (!remembered)
        {
            ShowNotice("The file is open, but Folio could not remember the folder. It will ask again.");
        }
        else if (!select)
        {
            ShowNotice($"\"{request.Client}\" opened {request.RelativePath} in a tab.");
        }
        else if (!asked)
        {
            _attention?.Flash();
        }

        return true;
    }

    private async Task<Answer> AskAsync(ProjectFileRequest request, ProjectFile file)
    {
        var question = new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
        _question = question;
        _client = request.Client;
        Folder = file.Folder;
        File = file.Path[(file.Folder.Length + 1)..].Replace('\\', '/');
        _canOpen = false;

        // Before the question is reported: whoever hears of it may count on the times running.
        using ITimer buttons = _time.CreateTimer(_ => _dispatcher.Post(() => EnableButtons(question)), null, ButtonDelay, Timeout.InfiniteTimeSpan);
        using ITimer limit = _time.CreateTimer(_ => question.TrySetResult(Answer.No), null, AnswerTimeout, Timeout.InfiniteTimeSpan);
        RaiseAll();
        _attention?.Flash();
        try
        {
            return await question.Task.ConfigureAwait(true);
        }
        finally
        {
            _question = null;
            _canOpen = false;
            Folder = File = _client = string.Empty;
            _attention?.Stop();
            RaiseAll();
        }
    }

    private void EnableButtons(TaskCompletionSource<Answer> question)
    {
        if (ReferenceEquals(_question, question))
        {
            _canOpen = true;
            OpenFileCommand.NotifyCanExecuteChanged();
            AllowFolderCommand.NotifyCanExecuteChanged();
        }
    }

    private bool IsAllowed(string folder) => _store.Current.Connections.OpenRequestFolders.Contains(folder, OpenRequestFolders.Comparer);

    // False when the list is full or the settings could not be written.
    private bool Allow(string folder) =>
        IsAllowed(folder)
        || (_store.Current.Connections.OpenRequestFolders.Count < OpenRequestFolders.MaxCount
            && _store.Update(s => s with
            {
                Connections = s.Connections with { OpenRequestFolders = StringListSetting.From([.. s.Connections.OpenRequestFolders, folder]) },
            }).Success);

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.MostRecentWindow))
        {
            _hasWindow = _app.MostRecentWindow is not null;
        }
    }

    // Switching the feature off also takes back an open question.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (!e.NewSettings.Connections.OpenRequests)
        {
            _question?.TrySetResult(Answer.No);
        }
    }

    private static string NotOpenedText(ProjectFileRequest request) => $"\"{request.Client}\" asked for a file that Folio does not open this way.";

    private void ShowNotice(string? text)
    {
        Notice = text ?? string.Empty;
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(string.Empty);
        NoCommand.NotifyCanExecuteChanged();
        OpenFileCommand.NotifyCanExecuteChanged();
        AllowFolderCommand.NotifyCanExecuteChanged();
        CloseNoticeCommand.NotifyCanExecuteChanged();
    }
}

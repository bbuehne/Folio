using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Issues.Eponine;
using Folio.Core.Settings;
using Folio.ViewModels.Issues;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>
/// Settings, Files, Issues: connecting an Eponine server and choosing the list for documents without a project (ADR 0882). Folio shows a
/// code, the person approves it on the server's own page, and the key comes to Folio without anyone seeing it. UI thread only.
/// </summary>
public sealed class EponineSettingsViewModel : ObservableObject, IDisposable
{
    private static readonly SettingsChoice<string> NoList = new(string.Empty, "None");

    private readonly EponineIssues _issues;
    private readonly SettingsStore _store;
    private readonly IUiDispatcher _dispatcher;
    private readonly IExternalLauncher? _launcher;
    private readonly TimeProvider _time;
    private readonly Action<string> _choose;
    private readonly CancellationTokenSource _closed = new();
    private readonly AsyncRelayCommand _connect;
    private readonly RelayCommand _openPage;
    private readonly RelayCommand _cancel;
    private readonly AsyncRelayCommand _disconnect;
    private CancellationTokenSource? _waiting;
    private EponineConnection? _connection;
    private EponineCode? _code;
    private IReadOnlyList<EponineListName>? _names;
    private string _address = string.Empty;
    private string _message = string.Empty;
    private bool _isChosen;
    private bool _isBusy = true;
    private bool _disposed;

    /// <param name="choose">Writes the setting <c>issues.otherDocuments</c>.</param>
    internal EponineSettingsViewModel(EponineIssues issues, SettingsStore store, IUiDispatcher dispatcher, IExternalLauncher? launcher, TimeProvider time, Action<string> choose)
    {
        _issues = issues;
        _store = store;
        _dispatcher = dispatcher;
        _launcher = launcher;
        _time = time;
        _choose = choose;
        _connect = new AsyncRelayCommand(ConnectAsync, () => IsDisconnected && !_isBusy);
        _openPage = new RelayCommand(OpenPage, () => IsWaiting && _launcher is not null);
        _cancel = new RelayCommand(() => _waiting?.Cancel(), () => IsWaiting);
        _disconnect = new AsyncRelayCommand(DisconnectAsync, () => IsConnected && !_isBusy);
        _isChosen = IsSourceChosen;
        _issues.ConnectionChanged += OnConnectionChanged;
        Loaded = LoadAsync();
    }

    /// <summary>Completes when the kept connection and, when this source is chosen, the names of the lists were read (for tests).</summary>
    internal Task Loaded { get; private set; }

    /// <summary>Asks for a code and waits until it is approved, refused or too old.</summary>
    public IAsyncRelayCommand ConnectCommand => _connect;

    /// <summary>Opens the server's page for the code in the browser.</summary>
    public IRelayCommand OpenPageCommand => _openPage;

    /// <summary>Stops waiting for the approval.</summary>
    public IRelayCommand CancelCommand => _cancel;

    /// <summary>Deletes the key and the copies of the lists on this computer.</summary>
    public IAsyncRelayCommand DisconnectCommand => _disconnect;

    /// <summary>The server's address as it is typed.</summary>
    public string Address
    {
        get => _address;
        set => SetProperty(ref _address, value ?? string.Empty);
    }

    /// <summary>The controls are only there while Eponine is the chosen source.</summary>
    public bool IsDisconnected => _isChosen && _connection is null && _code is null;

    public bool IsWaiting => _isChosen && _code is not null;

    public bool IsConnected => _isChosen && _connection is not null;

    /// <summary>What the person types on the server's page.</summary>
    public string UserCode => _code?.UserCode ?? string.Empty;

    /// <summary>What is going on, or what to do next.</summary>
    public string StatusText
    {
        get
        {
            if (!_isChosen)
            {
                return string.Empty;
            }

            if (_code is { } code)
            {
                return $"Open {code.Page.Authority}{code.Page.AbsolutePath}, type this code and approve Folio. Keep this window open. The code works for {code.ExpiresIn.TotalMinutes:0} minutes.";
            }

            if (_connection is not { } connection)
            {
                return _message.Length > 0 || _isBusy ? _message : "Not connected.";
            }

            string state = _issues.Problem switch
            {
                EponineProblem.KeyRefused => " It no longer accepts Folio's key. Disconnect, then connect again.",
                EponineProblem.Unreachable => " It does not answer at the moment. Folio uses the copies on this computer.",
                EponineProblem.BadAnswer => " Folio cannot use its last answer and will ask again.",
                _ when _names is { Count: 0 } => " It has no issue lists yet.",
                _ => string.Empty,
            };
            return $"Connected to {connection}.{state}{(_message.Length > 0 ? " " + _message : string.Empty)}";
        }
    }

    /// <summary>The choices for <see cref="OtherDocuments"/>.</summary>
    public IReadOnlyList<SettingsChoice<string>> Lists
    {
        get
        {
            var lists = new List<SettingsChoice<string>> { NoList };
            lists.AddRange((_names ?? []).Select(n => new SettingsChoice<string>(n.Project, n.Name)));
            if (lists.All(l => l.Value != Chosen))
            {
                lists.Add(new SettingsChoice<string>(Chosen, _names is null ? "The chosen list" : "A list that is no longer there"));
            }

            return lists;
        }
    }

    /// <summary>The project whose list explains documents without one of their own; empty for none.</summary>
    public string OtherDocuments
    {
        get => Chosen;
        set
        {
            // A box whose items are replaced writes null for a moment.
            if (value is not null && value != Chosen && !_disposed)
            {
                _choose(value);
            }
        }
    }

    private string Chosen => _store.Current.Issues.OtherDocuments;

    private bool IsSourceChosen => _store.Current.Issues.Source == IssueIdSource.Eponine;

    /// <summary>The settings changed.</summary>
    internal void Sync()
    {
        if (_disposed)
        {
            return;
        }

        if (_isChosen != IsSourceChosen)
        {
            _isChosen = !_isChosen;
            _message = string.Empty;
            if (_isChosen)
            {
                Loaded = LoadAsync();
            }
            else
            {
                _waiting?.Cancel();
                _names = null;
            }
        }

        Notify();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _issues.ConnectionChanged -= OnConnectionChanged;
            _closed.Cancel();
        }
    }

    private void OnConnectionChanged() => _dispatcher.Post(() =>
    {
        if (!_disposed)
        {
            Notify();
        }
    });

    private async Task LoadAsync()
    {
        _connection = await Task.Run(() => _issues.Connection).ConfigureAwait(true);
        _isBusy = false;
        if (_disposed)
        {
            return;
        }

        Notify();
        await LoadNamesAsync().ConfigureAwait(true);
    }

    private async Task LoadNamesAsync()
    {
        if (!IsConnected)
        {
            return;
        }

        try
        {
            IReadOnlyList<EponineListName> names = await _issues.GetNamesAsync(_closed.Token).ConfigureAwait(true);
            _names = _isChosen ? names : null;
        }
        catch (EponineException)
        {
            // Said by StatusText, from the last problem.
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_disposed)
        {
            Notify();
        }
    }

    private async Task ConnectAsync()
    {
        if (!EponineAddress.TryParse(Address, out Uri? server, out string problem))
        {
            Say(problem);
            return;
        }

        Say("Asking the server for a code.");
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        _waiting = waiting;
        try
        {
            _code = await _issues.Client.StartAsync(server, waiting.Token).ConfigureAwait(true);
            Notify();
            EponineConnection? connection = await WaitAsync(server, _code, waiting.Token).ConfigureAwait(true);
            waiting.Token.ThrowIfCancellationRequested();
            if (connection is null)
            {
                return;
            }

            await Task.Run(() => _issues.Connect(connection), CancellationToken.None).ConfigureAwait(true);
            _connection = connection;
            _message = string.Empty;
        }
        catch (EponineException ex)
        {
            _message = ex.Message;
        }
        catch (IOException)
        {
            _message = "The key could not be kept on this computer, so Folio is not connected.";
        }
        catch (OperationCanceledException)
        {
            _message = string.Empty;
        }
        finally
        {
            _code = null;
            _waiting = null;
            if (!_disposed)
            {
                Notify();
            }
        }

        await LoadNamesAsync().ConfigureAwait(true);
    }

    private async Task<EponineConnection?> WaitAsync(Uri server, EponineCode code, CancellationToken cancellationToken)
    {
        DateTimeOffset end = _time.GetUtcNow() + code.ExpiresIn;
        while (_time.GetUtcNow() < end)
        {
            await Task.Delay(code.Interval, _time, cancellationToken).ConfigureAwait(true);
            try
            {
                (EponineApproval approval, EponineConnection? connection) = await _issues.Client.CheckAsync(server, code, cancellationToken).ConfigureAwait(true);
                switch (approval)
                {
                    case EponineApproval.Approved:
                        return connection;
                    case EponineApproval.Denied:
                        _message = "The request was refused on the server's page.";
                        return null;
                    case EponineApproval.Expired:
                        _message = "The code is no longer valid. Connect again for a new one.";
                        return null;
                }
            }
            catch (EponineException ex) when (ex.Problem == EponineProblem.Unreachable)
            {
                // Perhaps for a moment only: the code is still good.
            }
        }

        _message = "The code is no longer valid. Connect again for a new one.";
        return null;
    }

    private void OpenPage()
    {
        if (_code is { } code && _launcher?.TryOpen(code.Page) != true)
        {
            Say("The browser could not be opened.");
        }
    }

    private async Task DisconnectAsync()
    {
        Uri? server = _connection?.Server;
        try
        {
            await Task.Run(_issues.Disconnect).ConfigureAwait(true);
            _connection = null;
            _names = null;
            Say($"Disconnected. The key and the copies are deleted from this computer. To end the key itself, delete it on {server?.Authority}.");
        }
        catch (IOException)
        {
            Say("The key could not be deleted. Try again.");
        }
    }

    private void Say(string message)
    {
        _message = message;
        if (!_disposed)
        {
            Notify();
        }
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(IsDisconnected));
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(UserCode));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(Lists));
        OnPropertyChanged(nameof(OtherDocuments));
        _connect.NotifyCanExecuteChanged();
        _openPage.NotifyCanExecuteChanged();
        _cancel.NotifyCanExecuteChanged();
        _disconnect.NotifyCanExecuteChanged();
    }
}

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Inbox;

/// <summary>
/// The Inbox's answer history (ADR 0844, owner answer q7): what the person answered in the last
/// <see cref="InboxHistoryStore.RetentionDays"/> days, newest first, kept in Folio's data folder by
/// <see cref="InboxHistoryStore"/>. An answer is recorded when it was handed to the session's bridge. Clear asks first
/// (<see cref="ClearCommand"/>, then <see cref="ConfirmClearCommand"/> or <see cref="CancelClearCommand"/>). UI thread only.
/// Without a store (tests, Folio.Snap) the list holds this run's answers only and <see cref="IsStored"/> is false.
/// </summary>
public sealed class InboxHistoryViewModel : ObservableObject
{
    private readonly IUiDispatcher _dispatcher;
    private readonly InboxHistoryStore? _store;
    private readonly TimeProvider _time;
    private readonly ObservableCollection<InboxHistoryEntryViewModel> _entries = [];
    private readonly AsyncRelayCommand _confirmClear;
    private readonly RelayCommand _clear;
    private readonly RelayCommand _cancelClear;
    private string _statusText = string.Empty;
    private bool _isClearPending;
    private Task _idle = Task.CompletedTask;

    internal InboxHistoryViewModel(IUiDispatcher dispatcher, InboxHistoryStore? store, TimeProvider time)
    {
        _dispatcher = dispatcher;
        _store = store;
        _time = time;
        Entries = new ReadOnlyObservableCollection<InboxHistoryEntryViewModel>(_entries);
        _clear = new RelayCommand(() => IsClearPending = true, () => _entries.Count > 0 && !IsClearPending);
        _confirmClear = new AsyncRelayCommand(ClearAsync, () => IsClearPending);
        _cancelClear = new RelayCommand(() => IsClearPending = false, () => IsClearPending);
    }

    /// <summary>The answers, newest first.</summary>
    public ReadOnlyObservableCollection<InboxHistoryEntryViewModel> Entries { get; }

    /// <summary>True when there is no answer to show.</summary>
    public bool IsEmpty => _entries.Count == 0;

    /// <summary>True when answers are kept in Folio's data folder (the running app).</summary>
    public bool IsStored => _store is not null;

    /// <summary>"Kept 30 days on this computer." or, without a store, "Not kept after Folio closes."</summary>
    public string RetentionText => IsStored
        ? $"Your answers are kept {InboxHistoryStore.RetentionDays} days on this computer, in Folio's data folder."
        : "Your answers are not kept after Folio closes.";

    /// <summary>The outcome of the last load, save or clear that needs saying ("Answer history could not be saved."), or empty.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>True between Clear and its confirmation.</summary>
    public bool IsClearPending
    {
        get => _isClearPending;
        private set
        {
            if (SetProperty(ref _isClearPending, value))
            {
                if (value)
                {
                    StatusText = string.Empty;
                }

                NotifyCommands();
            }
        }
    }

    /// <summary>Asks to remove every kept answer (the panel then shows Confirm and Cancel).</summary>
    public IRelayCommand ClearCommand => _clear;

    /// <summary>Removes every kept answer, here and in the data folder.</summary>
    public IAsyncRelayCommand ConfirmClearCommand => _confirmClear;

    /// <summary>Keeps the history.</summary>
    public IRelayCommand CancelClearCommand => _cancelClear;

    /// <summary>Completes when the last load, save or clear has finished (tests).</summary>
    internal Task Idle => _idle;

    /// <summary>Reads the kept answers (once, at startup). Expired ones are dropped by the store.</summary>
    public Task LoadAsync()
    {
        Task task = LoadCoreAsync();
        _idle = Task.WhenAll(_idle, task);
        return task;
    }

    internal void Record(InboxHistoryEntry entry)
    {
        _entries.Insert(0, new InboxHistoryEntryViewModel(entry));
        while (_entries.Count > InboxHistoryStore.MaxEntries)
        {
            _entries.RemoveAt(_entries.Count - 1);
        }

        Changed();
        if (_store is { } store)
        {
            _idle = Task.WhenAll(_idle, SaveAsync(store, entry));
        }
    }

    internal DateTimeOffset Now => _time.GetUtcNow();

    private async Task LoadCoreAsync()
    {
        if (_store is not { } store)
        {
            return;
        }

        try
        {
            IReadOnlyList<InboxHistoryEntry> kept = await store.LoadAsync().ConfigureAwait(false);
            await _dispatcher.InvokeAsync(() =>
            {
                // Answers recorded while the file was read are newer than everything in it.
                foreach (InboxHistoryEntry entry in kept)
                {
                    _entries.Insert(_entries.Count, new InboxHistoryEntryViewModel(entry));
                }

                SortNewestFirst();
                Changed();
            }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dispatcher.Post(() => StatusText = "Earlier answers could not be read.");
        }
    }

    private async Task SaveAsync(InboxHistoryStore store, InboxHistoryEntry entry)
    {
        try
        {
            await store.AppendAsync(entry).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dispatcher.Post(() => StatusText = "Answer history could not be saved; the answer itself was sent.");
        }
    }

    private async Task ClearAsync()
    {
        if (_store is { } store)
        {
            try
            {
                await store.ClearAsync().ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                IsClearPending = false;
                StatusText = "Answer history could not be cleared; nothing was removed.";
                return;
            }
        }

        _entries.Clear();
        IsClearPending = false;
        StatusText = "Answer history cleared.";
        Changed();
    }

    private void SortNewestFirst()
    {
        InboxHistoryEntryViewModel[] sorted = [.. _entries.OrderByDescending(e => e.Entry.AnsweredAt)];
        _entries.Clear();
        foreach (InboxHistoryEntryViewModel entry in sorted.Take(InboxHistoryStore.MaxEntries))
        {
            _entries.Add(entry);
        }
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsEmpty));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        _clear.NotifyCanExecuteChanged();
        _confirmClear.NotifyCanExecuteChanged();
        _cancelClear.NotifyCanExecuteChanged();
    }
}

/// <summary>One kept answer, for display. All text is as the session or the person wrote it.</summary>
public sealed class InboxHistoryEntryViewModel
{
    internal InboxHistoryEntryViewModel(InboxHistoryEntry entry)
    {
        Entry = entry;
    }

    internal InboxHistoryEntry Entry { get; }

    /// <summary>The item's title.</summary>
    public string Title => Entry.Title;

    /// <summary>"Work (C:\src\folio)".</summary>
    public string SessionText => Entry.Cwd.Length > 0 ? $"{Entry.SessionName} ({Entry.Cwd})" : Entry.SessionName;

    /// <summary>The answer: chosen options, then the typed text.</summary>
    public string AnswerText
    {
        get
        {
            List<string> parts = [.. Entry.Choices];
            if (Entry.Text is { } text)
            {
                parts.Add(text);
            }

            return string.Join(Environment.NewLine, parts);
        }
    }

    /// <summary>When it was answered, in local time ("18 Dec 2026 14:05").</summary>
    public string WhenText => Entry.AnsweredAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>One line for screen readers.</summary>
    public string AccessibleName => $"{Title}. Answered {WhenText}: {AnswerText}";
}

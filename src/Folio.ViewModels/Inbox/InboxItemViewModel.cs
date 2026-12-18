using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;

namespace Folio.ViewModels.Inbox;

/// <summary>Where an item's answer is.</summary>
public enum InboxAnswerState
{
    /// <summary>Not answered yet.</summary>
    None,

    /// <summary>Being handed to the session's bridge.</summary>
    Sending,

    /// <summary>Handed to the bridge; waiting for the session to confirm.</summary>
    Sent,

    /// <summary>The session confirmed it received the answer.</summary>
    Delivered,

    /// <summary>The answer did not reach the session (<see cref="InboxItemViewModel.FailureReason"/>); it can be sent again
    /// while the session is connected.</summary>
    Failed,
}

/// <summary>
/// One question, task or note from a session (ADR 0840). Its texts are the session's, shown as given and never interpreted.
/// The person answers by typing into <see cref="DraftText"/> and/or marking <see cref="Options"/>, then
/// <see cref="SendAnswerCommand"/>; that command is the only way an answer is made, and it goes to this item's session only.
/// UI thread only.
/// </summary>
public sealed class InboxItemViewModel : ObservableObject
{
    private readonly InboxSessionViewModel _session;
    private readonly ObservableCollection<InboxOptionViewModel> _options = [];
    private InboxItemKind _kind;
    private string _title;
    private string? _body;
    private string? _recommend;
    private string? _because;
    private InboxPriority _priority;
    private bool _multiSelect;
    private string _draftText = string.Empty;
    private InboxAnswerState _state;
    private string? _failureReason;
    private bool _isSessionEnded;

    internal InboxItemViewModel(InboxSessionViewModel session, SessionItemAdd add, long sequence)
    {
        _session = session;
        Id = add.Id;
        Sequence = sequence;
        _kind = add.Kind;
        _title = add.Title;
        _body = add.Body;
        _recommend = add.Recommend;
        _because = add.Because;
        _priority = add.Priority;
        _multiSelect = add.MultiSelect;
        SetOptions(add.Options);
        Options = new ReadOnlyObservableCollection<InboxOptionViewModel>(_options);
        SendAnswerCommand = new AsyncRelayCommand(SendAnswerAsync, () => CanAnswer);
    }

    /// <summary>The item's id within its session.</summary>
    public string Id { get; }

    /// <summary>Question, task or note.</summary>
    public InboxItemKind Kind
    {
        get => _kind;
        private set => SetProperty(ref _kind, value);
    }

    /// <summary>One line, as the session wrote it.</summary>
    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    /// <summary>More detail (Markdown source, as the session wrote it; the panel renders it sanitized), or null.</summary>
    public string? Body
    {
        get => _body;
        private set => SetProperty(ref _body, value);
    }

    /// <summary>What the session would choose, or null.</summary>
    public string? Recommend
    {
        get => _recommend;
        private set => SetProperty(ref _recommend, value);
    }

    /// <summary>Why it would choose that, or null.</summary>
    public string? Because
    {
        get => _because;
        private set => SetProperty(ref _because, value);
    }

    /// <summary>How urgent the item is.</summary>
    public InboxPriority Priority
    {
        get => _priority;
        private set => SetProperty(ref _priority, value);
    }

    /// <summary>True when several options may be chosen together.</summary>
    public bool MultiSelect
    {
        get => _multiSelect;
        private set => SetProperty(ref _multiSelect, value);
    }

    /// <summary>The suggested answers, as the session wrote them.</summary>
    public ReadOnlyObservableCollection<InboxOptionViewModel> Options { get; }

    /// <summary>What the person types as the answer (bound to the item's text box, and nothing else may write it).</summary>
    public string DraftText
    {
        get => _draftText;
        set
        {
            if (SetProperty(ref _draftText, value ?? string.Empty))
            {
                AnswerInputChanged();
            }
        }
    }

    /// <summary>Where the answer is.</summary>
    public InboxAnswerState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsWaitingForPerson));
                AnswerInputChanged();
            }
        }
    }

    /// <summary>Why the answer did not arrive (the session's reason or Folio's), or null.</summary>
    public string? FailureReason
    {
        get => _failureReason;
        private set
        {
            if (SetProperty(ref _failureReason, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    /// <summary>The item's session is not connected: it stays visible but cannot be answered.</summary>
    public bool IsSessionEnded
    {
        get => _isSessionEnded;
        private set
        {
            if (SetProperty(ref _isSessionEnded, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsWaitingForPerson));
                AnswerInputChanged();
            }
        }
    }

    /// <summary>True while the item waits for the person: not answered (or the answer failed) and the session is connected.</summary>
    public bool IsWaitingForPerson => !IsSessionEnded && State is InboxAnswerState.None or InboxAnswerState.Failed;

    /// <summary>True when <see cref="SendAnswerCommand"/> can run: the session is connected, no answer is on its way or delivered,
    /// and the person typed something or chose an option.</summary>
    public bool CanAnswer =>
        !IsSessionEnded
        && State is InboxAnswerState.None or InboxAnswerState.Failed
        && (!string.IsNullOrWhiteSpace(DraftText) || _options.Any(o => o.IsChosen))
        && DraftText.Length <= SessionBridgeProtocol.MaxBodyLength;

    /// <summary>A short line about the answer for the panel.</summary>
    public string StatusText => State switch
    {
        InboxAnswerState.Sending => "Sending…",
        InboxAnswerState.Sent => IsSessionEnded ? "Sent; the session ended before confirming" : "Sent, waiting for the session",
        InboxAnswerState.Delivered => "Delivered",
        InboxAnswerState.Failed => "Not delivered: " + FailureReason,
        _ => IsSessionEnded ? "Session ended; this can no longer be answered here" : string.Empty,
    };

    /// <summary>Sends the person's answer (<see cref="DraftText"/> and the chosen <see cref="Options"/>) to this item's session.</summary>
    public IAsyncRelayCommand SendAnswerCommand { get; }

    internal long Sequence { get; }

    internal void Update(SessionItemUpdate update)
    {
        Kind = update.Kind ?? Kind;
        Title = update.Title ?? Title;
        Body = update.Body ?? Body;
        Recommend = update.Recommend ?? Recommend;
        Because = update.Because ?? Because;
        Priority = update.Priority ?? Priority;
        if (update.MultiSelect is { } multi && multi != MultiSelect)
        {
            MultiSelect = multi;
            ClearChoices();
        }

        if (update.Options is { } options)
        {
            // The labels the person may have chosen are gone: a choice never carries over to different options.
            SetOptions(options);
        }

        AnswerInputChanged();
    }

    internal bool MarkDelivered()
    {
        if (State is not (InboxAnswerState.Sent or InboxAnswerState.Sending))
        {
            return false;
        }

        FailureReason = null;
        State = InboxAnswerState.Delivered;
        return true;
    }

    internal bool MarkFailed(string reason)
    {
        if (State is not (InboxAnswerState.Sent or InboxAnswerState.Sending))
        {
            return false;
        }

        FailureReason = reason;
        State = InboxAnswerState.Failed;
        return true;
    }

    internal void OnSessionEnded()
    {
        if (State is InboxAnswerState.Sending)
        {
            FailureReason = "the session ended before the answer was sent";
            State = InboxAnswerState.Failed;
        }

        IsSessionEnded = true;
    }

    internal void OnOptionChosen(InboxOptionViewModel chosen)
    {
        if (!MultiSelect && chosen.IsChosen)
        {
            foreach (InboxOptionViewModel other in _options)
            {
                if (other != chosen)
                {
                    other.Unchoose();
                }
            }
        }

        AnswerInputChanged();
    }

    // The answer is built here and only here: the typed text and the labels of this item's own options the person marked.
    private async Task SendAnswerAsync()
    {
        if (!CanAnswer || _session.Peer is not { } peer)
        {
            return;
        }

        string? text = string.IsNullOrWhiteSpace(DraftText) ? null : DraftText;
        string[] choices = [.. _options.Where(o => o.IsChosen).Select(o => o.Label)];
        var answer = new SessionAnswer(_session.SessionId, Id, text, choices);
        FailureReason = null;
        State = InboxAnswerState.Sending;
        try
        {
            await peer.SendAnswerAsync(answer, CancellationToken.None);
            if (State is InboxAnswerState.Sending)
            {
                State = InboxAnswerState.Sent;
            }

            // Handed to the session's bridge: keep what the person answered (ADR 0844). A send that failed is not kept.
            _session.AnswerSent(this, answer);
        }
        catch (ArgumentException)
        {
            // The codec refused the text (a control character pasted in, for example); nothing was sent.
            FailureReason = "the answer holds characters that cannot be sent";
            State = InboxAnswerState.Failed;
        }
        catch (IpcException)
        {
            FailureReason = "the session's connection to Folio is gone";
            State = InboxAnswerState.Failed;
        }
        catch (OperationCanceledException)
        {
            FailureReason = "the session did not take the answer in time";
            State = InboxAnswerState.Failed;
        }
    }

    private void SetOptions(IReadOnlyList<string> labels)
    {
        _options.Clear();
        foreach (string label in labels)
        {
            _options.Add(new InboxOptionViewModel(this, label));
        }
    }

    private void ClearChoices()
    {
        foreach (InboxOptionViewModel option in _options)
        {
            option.Unchoose();
        }
    }

    private void AnswerInputChanged()
    {
        OnPropertyChanged(nameof(CanAnswer));
        SendAnswerCommand?.NotifyCanExecuteChanged();
        _session.ItemChanged();
    }
}

/// <summary>One suggested answer of an item; the person marks it with <see cref="IsChosen"/>.</summary>
public sealed class InboxOptionViewModel : ObservableObject
{
    private readonly InboxItemViewModel _item;
    private bool _isChosen;

    internal InboxOptionViewModel(InboxItemViewModel item, string label)
    {
        _item = item;
        Label = label;
    }

    /// <summary>The option, as the session wrote it.</summary>
    public string Label { get; }

    /// <summary>The person chose this option (bound to its toggle). In a single-choice item, choosing one clears the others.</summary>
    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (SetProperty(ref _isChosen, value))
            {
                _item.OnOptionChosen(this);
            }
        }
    }

    internal void Unchoose() => SetProperty(ref _isChosen, false, nameof(IsChosen));
}

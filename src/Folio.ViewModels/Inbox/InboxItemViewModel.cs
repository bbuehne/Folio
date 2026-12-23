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
/// <para>An item the session went ahead on (<see cref="IsAssumed"/>, protocol 2, folio-ltg.14) is not sent by Send: Send asks
/// first (<see cref="IsConfirmingCorrection"/>), and only <see cref="SendAsCorrectionCommand"/>, the person's "Send as a
/// correction", sends it, marked as a correction (<see cref="SessionAnswer.AsCorrection"/>); <see cref="NotYetCommand"/> goes
/// back to the draft. Nothing else sets the flag: no public member takes or sets it.</para>
/// UI thread only.
/// </summary>
public sealed class InboxItemViewModel : ObservableObject
{
    /// <summary>The question the confirm step asks (shown and announced when it appears).</summary>
    private const string CorrectionPromptText =
        "Claude already went ahead on its own guess. Send your answer as a correction? Claude will be told to reconcile what it did.";

    private readonly InboxSessionViewModel _session;
    private readonly ObservableCollection<InboxOptionViewModel> _options = [];
    private readonly ObservableCollection<InboxItemPartViewModel> _parts = [];
    private bool _hasMoreParts;
    private InboxItemKind _kind;
    private string _title;
    private string? _body;
    private string? _recommend;
    private string? _because;
    private InboxPriority _priority;
    private bool _multiSelect;
    private InboxItemStatus _status;
    private string? _assumption;
    private bool _isConfirmingCorrection;
    private bool _sentAsCorrection;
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
        _status = add.Status;
        _assumption = add.Status is InboxItemStatus.Assumed ? add.Assumption : null;
        SetOptions(add.Options);
        Options = new ReadOnlyObservableCollection<InboxOptionViewModel>(_options);
        Parts = new ReadOnlyObservableCollection<InboxItemPartViewModel>(_parts);
        RefreshParts();
        SendAnswerCommand = new AsyncRelayCommand(SendOrAskAsync, () => CanAnswer);
        SendAsCorrectionCommand = new AsyncRelayCommand(SendAsCorrectionAsync, () => CanSendAsCorrection);
        NotYetCommand = new RelayCommand(NotYet, () => IsConfirmingCorrection);
    }

    /// <summary>The item's id within its session.</summary>
    public string Id { get; }

    /// <summary>The web addresses and snippets in the item's texts (ADR 0844 decision 2, amended): at most
    /// <see cref="InboxTextParts.MaxParts"/>, in the order written, each once. They are Copy buttons and links the person may click;
    /// they change nothing about the answer.</summary>
    public ReadOnlyObservableCollection<InboxItemPartViewModel> Parts { get; }

    /// <summary>True when the texts hold more addresses or snippets than <see cref="Parts"/> lists.</summary>
    public bool HasMoreParts
    {
        get => _hasMoreParts;
        private set => SetProperty(ref _hasMoreParts, value);
    }

    /// <summary>Said below the parts when <see cref="HasMoreParts"/>.</summary>
    public string MorePartsText => "More addresses or text in this item are not listed here. Select the text above to copy them.";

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

    /// <summary>Open, or assumed: the session went ahead on a guess without waiting for the answer.</summary>
    public InboxItemStatus Status
    {
        get => _status;
        private set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(IsAssumed));
                OnPropertyChanged(nameof(AssumptionText));
            }
        }
    }

    /// <summary>True when the session went ahead on a guess: an answer to this item is sent only as a confirmed correction.</summary>
    public bool IsAssumed => Status is InboxItemStatus.Assumed;

    /// <summary>What the session went ahead with, as it wrote it (display text only), or null.</summary>
    public string? Assumption
    {
        get => _assumption;
        private set
        {
            if (SetProperty(ref _assumption, value))
            {
                OnPropertyChanged(nameof(AssumptionText));
            }
        }
    }

    /// <summary>"Claude went ahead assuming: ..." for an assumed item (or that it went ahead on a guess, when it did not say
    /// which); empty for an open one.</summary>
    public string AssumptionText =>
        !IsAssumed ? string.Empty
        : Assumption is { } assumption ? "Claude went ahead assuming: " + assumption
        : "Claude went ahead on a guess without saying what it assumed.";

    /// <summary>True while Send waits for the person's "Send as a correction" or "Not yet" (the item is assumed).</summary>
    public bool IsConfirmingCorrection
    {
        get => _isConfirmingCorrection;
        private set
        {
            if (SetProperty(ref _isConfirmingCorrection, value))
            {
                OnPropertyChanged(nameof(CanSendAsCorrection));
                SendAsCorrectionCommand?.NotifyCanExecuteChanged();
                NotYetCommand?.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>The confirm step's question (also its accessible name and what is announced when it appears).</summary>
    public string CorrectionPrompt => CorrectionPromptText;

    /// <summary>True when <see cref="SendAsCorrectionCommand"/> can run: the confirm step is shown, the item is still assumed, and
    /// the answer could be sent.</summary>
    public bool CanSendAsCorrection => IsConfirmingCorrection && IsAssumed && CanAnswer;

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
        InboxAnswerState.Sent when IsSessionEnded => "Sent; the session ended before confirming",
        InboxAnswerState.Sent => _sentAsCorrection ? "Sent as a correction, waiting for the session" : "Sent, waiting for the session",
        InboxAnswerState.Delivered => _sentAsCorrection ? "Delivered as a correction" : "Delivered",
        InboxAnswerState.Failed => "Not delivered: " + FailureReason,
        _ => IsSessionEnded ? "Session ended; this can no longer be answered here" : string.Empty,
    };

    /// <summary>Sends the person's answer (<see cref="DraftText"/> and the chosen <see cref="Options"/>) to this item's session. For
    /// an assumed item it sends nothing: it shows the confirm step (<see cref="IsConfirmingCorrection"/>).</summary>
    public IAsyncRelayCommand SendAnswerCommand { get; }

    /// <summary>The person's "Send as a correction" in the confirm step: sends the answer marked as a correction. The only way the
    /// flag is set.</summary>
    public IAsyncRelayCommand SendAsCorrectionCommand { get; }

    /// <summary>The person's "Not yet" in the confirm step: nothing is sent; the draft and choices stay.</summary>
    public IRelayCommand NotYetCommand { get; }

    internal long Sequence { get; }

    internal InboxViewModel? Inbox => _session.Owner;

    internal void Update(SessionItemUpdate update)
    {
        if (update.Status is { } status)
        {
            Status = status;
            if (status is InboxItemStatus.Open)
            {
                // No longer a guess the session acts on: a plain answer is right again, so the confirm step goes away.
                Assumption = null;
                IsConfirmingCorrection = false;
            }
        }

        if (update.Assumption is { } assumption && IsAssumed)
        {
            Assumption = assumption;
        }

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

        RefreshParts();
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

        IsConfirmingCorrection = false;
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

    // Send: an open item's answer goes at once; an assumed item's waits for the person's confirmation (the item may have turned
    // assumed while the person typed: the draft stays and the confirm step appears instead). Pressing Send again while the confirm
    // step is shown changes nothing.
    private Task SendOrAskAsync()
    {
        if (!CanAnswer)
        {
            return Task.CompletedTask;
        }

        if (IsAssumed)
        {
            IsConfirmingCorrection = true;
            return Task.CompletedTask;
        }

        return SendAnswerAsync(asCorrection: false);
    }

    // "Send as a correction": the person's confirmation, the only caller that marks the answer as a correction.
    private async Task SendAsCorrectionAsync()
    {
        if (!CanSendAsCorrection)
        {
            return;
        }

        IsConfirmingCorrection = false;
        await SendAnswerAsync(asCorrection: true);
    }

    // "Not yet": back to the draft, which (with the choices) stays as it was.
    private void NotYet() => IsConfirmingCorrection = false;

    // The answer is built here and only here: the typed text and the labels of this item's own options the person marked, and the
    // correction flag only when the person confirmed it (SendAsCorrectionAsync).
    private async Task SendAnswerAsync(bool asCorrection)
    {
        if (!CanAnswer || _session.Peer is not { } peer)
        {
            return;
        }

        string? text = string.IsNullOrWhiteSpace(DraftText) ? null : DraftText;
        string[] choices = [.. _options.Where(o => o.IsChosen).Select(o => o.Label)];
        var answer = new SessionAnswer(_session.SessionId, Id, text, choices, asCorrection);
        _sentAsCorrection = asCorrection;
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
        catch (SessionMessageTooLongException)
        {
            // Within the character limit, but too long once written for the session.
            FailureReason = "the answer is too long, shorten it and send it again";
            State = InboxAnswerState.Failed;
        }
        catch (ArgumentException)
        {
            // The codec refused the text (a control character pasted in, for example), or the connection's protocol cannot carry a
            // correction; nothing was sent.
            FailureReason = asCorrection && IsTextSendable(answer)
                ? "this session cannot take an answer sent as a correction"
                : "the answer holds characters that cannot be sent";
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

    // True when the codec would carry the answer's text and choices (so a refusal was about the correction flag, not the text).
    private static bool IsTextSendable(SessionAnswer answer)
    {
        try
        {
            SessionBridgeCodec.Serialize(answer with { AsCorrection = false });
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // The addresses and snippets of the current texts. A part that is still there keeps its row (and the keyboard focus in it); only
    // rows that appear, go or move change.
    private void RefreshParts()
    {
        InboxTextPartsResult found = InboxTextParts.Find([_title, _body, _recommend, _because, .. _options.Select(o => o.Label)]);
        for (int i = 0; i < found.Parts.Count; i++)
        {
            InboxTextPart part = found.Parts[i];
            if (i < _parts.Count && _parts[i].Kind == part.Kind && _parts[i].Text == part.Text)
            {
                continue;
            }

            int existing = -1;
            for (int k = i + 1; k < _parts.Count && existing < 0; k++)
            {
                existing = _parts[k].Kind == part.Kind && _parts[k].Text == part.Text ? k : -1;
            }

            if (existing >= 0)
            {
                _parts.Move(existing, i);
            }
            else
            {
                _parts.Insert(i, part.Kind == InboxTextPartKind.Address ? new InboxAddressViewModel(this, part) : new InboxSnippetViewModel(this, part));
            }
        }

        while (_parts.Count > found.Parts.Count)
        {
            _parts.RemoveAt(_parts.Count - 1);
        }

        HasMoreParts = found.HasMore;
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
        OnPropertyChanged(nameof(CanSendAsCorrection));
        SendAnswerCommand?.NotifyCanExecuteChanged();
        SendAsCorrectionCommand?.NotifyCanExecuteChanged();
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

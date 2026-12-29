using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using CoreGraphics;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Foundation;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>One question, task or note of a session, what its text holds to open or copy, the answers to choose from and the box for one.</summary>
internal sealed class InboxCard : PanelCard
{
    private readonly InboxSessionViewModel _session;
    private readonly UILabel _kind = SmallText(bold: true);
    private readonly UILabel _from = SmallText();
    private readonly CommentText _title;
    private readonly CommentText _body;
    private readonly CommentText _recommend;
    private readonly CommentText _because;
    private readonly UIStackView _finds = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8 };
    private readonly UILabel _more = SmallText();
    private readonly UILabel _hint = SmallText();
    private readonly UIStackView _choices = new() { Axis = UILayoutConstraintAxis.Vertical };
    private readonly CommentText _assumed;
    private readonly UILabel _status = SmallText(bold: true);
    private readonly CommentButton _send;
    private readonly UILabel _ask = SmallText(bold: true);
    private readonly CommentButton _correct;
    private readonly CommentButton _notYet;
    private readonly CommentButtonRow _confirm;
    private readonly List<(InboxItemPartViewModel Part, InboxFind View)> _found = [];
    private CommentButton[] _options = [];
    private bool _asked;

    public InboxCard(InboxItemViewModel item, InboxSessionViewModel session, ICommentKeys keys)
        : base(keys)
    {
        Item = item;
        _session = session;
        _title = new CommentText(keys) { Font = UIFont.BoldSystemFontOfSize(14)! };
        _body = new CommentText(keys);
        _recommend = new CommentText(keys);
        _because = new CommentText(keys);
        _assumed = new CommentText(keys) { Font = UIFont.BoldSystemFontOfSize(14)! };
        Box = new CommentBox(keys, "Command+Return sends the answer. Only what you type or choose is sent, and only to this session.", text => item.DraftText = text, () => Run(item.SendAnswerCommand));
        _send = new CommentButton("Send", "Send to this session (Command+Return)", keys, () => Run(item.SendAnswerCommand));
        _correct = new CommentButton("Send as a correction", null, keys, () => Run(item.SendAsCorrectionCommand));
        _notYet = new CommentButton("Not yet", null, keys, () =>
        {
            Run(item.NotYetCommand);
            Box.BecomeFirstResponder();
        });
        _confirm = new CommentButtonRow(_correct, _notYet);
        foreach (UIView part in new UIView[] { _kind, _from, _title, _body, _recommend, _because, _finds, _more, _hint, _choices, _assumed, Box, _status, new CommentButtonRow(_send), _ask, _confirm })
        {
            Parts.AddArrangedSubview(part);
        }

        item.PropertyChanged += OnChanged;
        session.PropertyChanged += OnChanged;
        ((INotifyCollectionChanged)item.Options).CollectionChanged += OnOptionsChanged;
        ((INotifyCollectionChanged)item.Parts).CollectionChanged += OnPartsChanged;
        DrawOptions();
        DrawParts();
        Draw();
    }

    public InboxItemViewModel Item { get; }

    public CommentBox Box { get; }

    public override IEnumerable<UIView> Stops => [this, .. _found.SelectMany(f => f.View.Stops), .. _options, .. Box.IsLocked ? Array.Empty<UIView>() : [Box], _send, _correct, _notYet];

    /// <summary>To the answer.</summary>
    public override void Open()
    {
        if (!Box.IsLocked) Box.BecomeFirstResponder();
    }

    public void End()
    {
        Item.PropertyChanged -= OnChanged;
        _session.PropertyChanged -= OnChanged;
        ((INotifyCollectionChanged)Item.Options).CollectionChanged -= OnOptionsChanged;
        ((INotifyCollectionChanged)Item.Parts).CollectionChanged -= OnPartsChanged;
        foreach ((_, InboxFind view) in _found) view.End();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Draw();

    private void OnOptionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        DrawOptions();
        Draw();
    }

    private void OnPartsChanged(object? sender, NotifyCollectionChangedEventArgs e) => DrawParts();

    private void Draw()
    {
        string priority = Item.Priority switch { InboxPriority.High => ", high priority", InboxPriority.Low => ", low priority", _ => string.Empty };
        AccessibilityLabel = $"{Item.Kind}{priority} from {_session.Name}: {Item.Title}";
        _kind.Text = Item.Kind + priority;
        _from.Text = "From " + _session.Name;
        _title.Show(Item.Title);
        Say(_body, Item.Body);
        Say(_recommend, Item.Recommend is { } pick ? "The session recommends: " + pick : null);
        Say(_because, Item.Because is { } why ? "Because: " + why : null);
        Say(_more, Item.HasMoreParts ? Item.MorePartsText : string.Empty);
        Say(_hint, Item.Options.Count == 0 ? string.Empty : Item.MultiSelect ? "Choose any, and add text if you like." : "Choose one, or type an answer.");
        Say(_assumed, Item.IsAssumed ? Item.AssumptionText : null);

        bool open = Item.IsWaitingForPerson;
        for (int i = 0; i < _options.Length && i < Item.Options.Count; i++)
        {
            _options[i].IsChosen = Item.Options[i].IsChosen;
            if (_options[i].Enabled != open) _options[i].Enabled = open;
        }

        Box.IsLocked = !open;
        Box.AccessibilityLabel = "Your answer to " + Item.Title;
        Box.Show(Item.DraftText);
        SayNews(_status, Item.StatusText);
        _send.Follow(Item.SendAnswerCommand);
        _send.AccessibilityLabel = "Send answer to " + Item.Title;

        Say(_ask, Item.IsConfirmingCorrection ? Item.CorrectionPrompt : string.Empty);
        SetHidden(_confirm, !Item.IsConfirmingCorrection);
        _correct.Follow(Item.SendAsCorrectionCommand);
        _correct.AccessibilityLabel = "Send as a correction to " + Item.Title;
        _notYet.AccessibilityLabel = "Not yet: keep editing the answer to " + Item.Title;
        if (Item.IsConfirmingCorrection && !_asked) CommentsPanel.Announce(Item.CorrectionPrompt);
        _asked = Item.IsConfirmingCorrection;

        // Sent, or its session ended: the box and the buttons take nothing any more, so the card gets the keyboard.
        if (Box.IsFirstResponder && Box.IsLocked || new[] { _send, _correct, _notYet }.Concat(_options).Any(b => b.IsFirstResponder && (!b.Enabled || b.Superview is { Hidden: true }))) BecomeFirstResponder();
    }

    private void DrawOptions()
    {
        // The labels are others now: a Space meant for the old one must not choose a new one.
        bool hadKeyboard = _options.Any(o => o.IsFirstResponder);
        foreach (UIView old in _choices.ArrangedSubviews) old.RemoveFromSuperview();
        _options = [.. Item.Options.Select(option => new CommentButton(option.Label, null, Keys, () => option.IsChosen = !option.IsChosen))];
        if (_options.Length > 0) _choices.AddArrangedSubview(new CommentButtonRow(_options));
        SetHidden(_choices, _options.Length == 0);
        if (hadKeyboard) BecomeFirstResponder();
    }

    /// <summary>A part that is still there keeps its view, and the keyboard in it.</summary>
    private void DrawParts()
    {
        bool hadKeyboard = _found.Any(f => f.View.Stops.Any(s => s.IsFirstResponder));
        foreach ((InboxItemPartViewModel part, InboxFind view) in _found.Where(f => !Item.Parts.Contains(f.Part)).ToArray())
        {
            view.End();
            view.RemoveFromSuperview();
            _found.RemoveAll(f => ReferenceEquals(f.Part, part));
        }

        (InboxItemPartViewModel Part, InboxFind View)[] now = [.. Item.Parts.Select(p => (p, _found.FirstOrDefault(f => ReferenceEquals(f.Part, p)).View ?? new InboxFind(p, Keys)))];
        _found.Clear();
        _found.AddRange(now);
        for (int i = 0; i < now.Length; i++)
        {
            UIView[] shown = _finds.ArrangedSubviews;
            if (i >= shown.Length || !ReferenceEquals(shown[i], now[i].View)) _finds.InsertArrangedSubview(now[i].View, (nuint)i);
        }

        SetHidden(_finds, now.Length == 0);
        if (hadKeyboard && !now.Any(f => f.View.Stops.Any(s => s.IsFirstResponder))) BecomeFirstResponder();
    }

    private static void Say(CommentText view, string? text)
    {
        view.Show(text ?? string.Empty);
        SetHidden(view, string.IsNullOrEmpty(text));
    }
}

/// <summary>A web address or a piece of text to paste that an item holds. It is shown whole, exactly as it opens or is copied.</summary>
internal sealed class InboxFind : UIStackView
{
    private static readonly UIColor Paper = ProblemRow.Themed(UIColor.FromRGB(0xf0, 0xf0, 0xf0), UIColor.FromRGB(0x2c, 0x2c, 0x2c));

    private readonly InboxItemPartViewModel _part;
    private readonly UILabel _status = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.Label, Lines = 0, LineBreakMode = UILineBreakMode.WordWrap };
    private readonly CommentButton[] _buttons;

    public InboxFind(InboxItemPartViewModel part, ICommentKeys keys)
        : base(CGRect.Empty)
    {
        _part = part;
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 4;
        var text = new CommentText(keys, part.Text) { Font = UIFont.GetMonospacedSystemFont(13, UIFontWeight.Regular)!, BackgroundColor = Paper, TextContainerInset = new UIEdgeInsets(4, 6, 4, 6) };
        text.Layer.CornerRadius = 4;
        var copy = new CommentButton("Copy", null, keys, () => PanelCard.Run(part.CopyCommand)) { AccessibilityLabel = part.CopyName };
        _buttons = part is InboxAddressViewModel address
            ? [new CommentButton("Open in Browser", null, keys, () => PanelCard.Run(address.OpenCommand)) { AccessibilityLabel = address.OpenName }, copy]
            : [copy];
        foreach (UIView view in new UIView[] { text, new CommentButtonRow(_buttons), _status }) AddArrangedSubview(view);
        part.PropertyChanged += OnChanged;
        Draw();
    }

    public IEnumerable<UIView> Stops => _buttons;

    public void End() => _part.PropertyChanged -= OnChanged;

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        CommentsPanel.Announce(_part.StatusText ?? string.Empty);
    }

    private void Draw()
    {
        _status.Text = _part.StatusText;
        bool none = string.IsNullOrEmpty(_part.StatusText);
        if (_status.Hidden != none) _status.Hidden = none;
    }
}

/// <summary>Which session it is, where it works, what it does now and its last report.</summary>
internal sealed class InboxSessionHeader : CommentFrame
{
    private readonly InboxSessionViewModel _session;
    private readonly CommentText _name;
    private readonly CommentText _folder;
    private readonly UILabel _ended = SmallText(bold: true);
    private readonly UILabel _state = SmallText();
    private readonly CommentText _report;
    private readonly CommentButton _showReport;
    private readonly CommentButton _dismiss;
    private readonly CommentButtonRow _buttons;
    private bool _reportShown;

    public InboxSessionHeader(InboxSessionViewModel session, ICommentKeys keys)
        : base(keys)
    {
        _session = session;
        BackgroundColor = UIColor.Clear;
        _name = new CommentText(keys) { Font = UIFont.BoldSystemFontOfSize(15)! };
        _folder = new CommentText(keys) { Font = UIFont.SystemFontOfSize(13)! };
        _report = new CommentText(keys);
        _showReport = new CommentButton(string.Empty, null, keys, () =>
        {
            _reportShown = !_reportShown;
            Draw();
        });
        _dismiss = new CommentButton("Dismiss", "Take the ended session out of the list", keys, () => PanelCard.Run(session.DismissCommand));
        _buttons = new CommentButtonRow(_showReport, _dismiss);
        foreach (UIView part in new UIView[] { _name, _folder, _ended, _state, _buttons, _report }) Parts.AddArrangedSubview(part);
        session.PropertyChanged += OnChanged;
        Draw();
    }

    public override IEnumerable<UIView> Stops => [_showReport, _dismiss];

    public void End() => _session.PropertyChanged -= OnChanged;

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Draw();

    private void Draw()
    {
        AccessibilityLabel = "Session " + _session.Name;
        _name.Show(_session.Name);
        _folder.Show("Folder: " + _session.Cwd);
        Say(_ended, _session.IsEnded ? _session.EndedText : string.Empty);
        _state.Text = _session.HasStatus ? $"{_session.StateText}, {_session.StatusAsOfText}" : _session.StateText;
        _state.AccessibilityLabel = _session.StatusAccessibleText;
        _showReport.SetTitle((_reportShown ? "Hide last report" : "Show last report"));
        SetHidden(_showReport, !_session.HasReport);
        SetHidden(_dismiss, !_session.IsEnded);
        _dismiss.AccessibilityLabel = "Dismiss ended session " + _session.Name;
        SetHidden(_buttons, !_session.HasReport && !_session.IsEnded);
        _buttons.SetNeedsLayout();
        _report.Show(_session.Report ?? string.Empty);
        SetHidden(_report, !_reportShown || !_session.HasReport);
    }
}

/// <summary>The answers given in the last 30 days, behind a button.</summary>
internal sealed class InboxHistory : CommentFrame
{
    private const int Page = 25;

    private readonly InboxHistoryViewModel _model;
    private readonly CommentButton _show;
    private readonly UILabel _kept = SmallText();
    private readonly UILabel _status = SmallText(bold: true);
    private readonly UIStackView _entries = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 12 };
    private readonly UILabel _ask = SmallText(bold: true);
    private readonly CommentButton _more;
    private readonly CommentButton _clear;
    private readonly CommentButton _confirm;
    private readonly CommentButton _cancel;
    private readonly CommentButtonRow _buttons;
    private int _limit;

    public InboxHistory(InboxHistoryViewModel model, ICommentKeys keys)
        : base(keys)
    {
        _model = model;
        BackgroundColor = UIColor.Clear;
        AccessibilityLabel = "Answered";
        _show = new CommentButton(string.Empty, null, keys, () => Limit(_limit == 0 ? Page : 0));
        _more = new CommentButton("Show older answers", null, keys, () => Limit(_limit + Page));
        _clear = new CommentButton("Clear history...", null, keys, () =>
        {
            PanelCard.Run(model.ClearCommand);
            _cancel!.BecomeFirstResponder(); // where a second Return removes nothing
        });
        _confirm = new CommentButton("Clear", null, keys, () =>
        {
            PanelCard.Run(model.ConfirmClearCommand);
            _show.BecomeFirstResponder();
        }) { AccessibilityLabel = "Clear answer history" };
        _cancel = new CommentButton("Cancel", null, keys, () =>
        {
            PanelCard.Run(model.CancelClearCommand);
            _show.BecomeFirstResponder();
        }) { AccessibilityLabel = "Keep answer history" };
        _buttons = new CommentButtonRow(_more, _clear, _cancel, _confirm);
        foreach (UIView part in new UIView[] { new CommentButtonRow(_show), _kept, _status, _entries, _ask, _buttons }) Parts.AddArrangedSubview(part);
        model.PropertyChanged += OnChanged;
        Draw();
    }

    public override IEnumerable<UIView> Stops => [_show, _more, _clear, _cancel, _confirm];

    public void End() => _model.PropertyChanged -= OnChanged;

    private void Limit(int limit)
    {
        _limit = limit;
        DrawEntries();
        Draw();
        if (_more is { IsFirstResponder: true, Hidden: true }) _show.BecomeFirstResponder();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InboxHistoryViewModel.IsEmpty)) DrawEntries(); // said with every change of the list
        Draw();
    }

    private void Draw()
    {
        bool shown = _limit > 0, asks = _model.IsClearPending;
        _show.SetTitle(shown ? "Hide answered" : "Show answered");
        Say(_kept, !shown ? string.Empty : _model.IsEmpty ? "Nothing answered yet. " + _model.RetentionText : _model.RetentionText);
        SayNews(_status, _model.StatusText);
        SetHidden(_entries, !shown || _model.IsEmpty);
        Say(_ask, shown && asks ? "Remove every kept answer? This cannot be undone." : string.Empty);
        SetHidden(_more, asks || _model.Entries.Count <= _limit);
        SetHidden(_clear, asks || _model.IsEmpty);
        SetHidden(_cancel, !asks);
        SetHidden(_confirm, !asks);
        SetHidden(_buttons, !shown || _model.IsEmpty);
        _buttons.SetNeedsLayout();
    }

    private void DrawEntries()
    {
        foreach (UIView old in _entries.ArrangedSubviews) old.RemoveFromSuperview();
        foreach (InboxHistoryEntryViewModel entry in _model.Entries.Take(_limit))
        {
            UILabel title = SmallText(bold: true), session = SmallText(), when = SmallText();
            title.Text = entry.Title;
            session.Text = entry.SessionText;
            when.Text = entry.WhenText;
            _entries.AddArrangedSubview(new CommentAnswer([title, session, when, new CommentText(Keys, entry.AnswerText)]) { AccessibilityLabel = entry.AccessibleName });
        }
    }
}
